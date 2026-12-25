import http from 'node:http';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '..');
const updatesDir = process.env.DEADBOLT_UPDATES_DIR
  ? path.resolve(process.env.DEADBOLT_UPDATES_DIR)
  : path.join(repoRoot, 'local-updates');
const port = Number.parseInt(process.env.DEADBOLT_UPDATE_PORT || '8787', 10);
const host = process.env.DEADBOLT_UPDATE_HOST || '0.0.0.0';

fs.mkdirSync(updatesDir, { recursive: true });

const MIME = {
  '.json': 'application/json; charset=utf-8',
  '.apk': 'application/vnd.android.package-archive',
  '.msi': 'application/x-msi',
  '.zip': 'application/zip',
  '.txt': 'text/plain; charset=utf-8',
};

function getLanIps() {
  const ips = [];
  for (const ifaces of Object.values(os.networkInterfaces())) {
    if (!ifaces) continue;
    for (const info of ifaces) {
      if (info.family === 'IPv4' && !info.internal) ips.push(info.address);
    }
  }
  return ips;
}

function listFiles() {
  return fs
    .readdirSync(updatesDir)
    .filter((f) => fs.statSync(path.join(updatesDir, f)).isFile())
    .map((f) => {
      const st = fs.statSync(path.join(updatesDir, f));
      return { name: f, sizeBytes: st.size, modifiedAt: st.mtime.toISOString() };
    });
}

function sendJson(res, status, obj) {
  const body = JSON.stringify(obj, null, 2);
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Content-Length': Buffer.byteLength(body),
    'Cache-Control': 'no-store',
    'Access-Control-Allow-Origin': '*',
  });
  res.end(body);
}

const server = http.createServer((req, res) => {
  const reqUrl = new URL(req.url || '/', `http://${req.headers.host || `127.0.0.1:${port}`}`);
  const pathname = decodeURIComponent(reqUrl.pathname);

  if (req.method === 'OPTIONS') {
    res.writeHead(204, {
      'Access-Control-Allow-Origin': '*',
      'Access-Control-Allow-Methods': 'GET, HEAD, OPTIONS',
      'Access-Control-Allow-Headers': '*',
    });
    res.end();
    return;
  }

  if (pathname === '/health' || pathname === '/') {
    sendJson(res, 200, {
      ok: true,
      server: 'deadbolt-local-updates',
      updatesDir,
      host: `http://${req.headers.host || `127.0.0.1:${port}`}`,
      files: listFiles(),
    });
    return;
  }

  if (pathname === '/manifest.json') {
    const manifestPath = path.join(updatesDir, 'manifest.json');
    if (!fs.existsSync(manifestPath)) {
      sendJson(res, 404, {
        ok: false,
        error: 'manifest.json not found in local-updates/. Run: node scripts/ota/publish-local.mjs',
      });
      return;
    }
    try {
      const raw = JSON.parse(fs.readFileSync(manifestPath, 'utf8'));
      // Dynamically rewrite local artifact URLs to match the host the client reached us on
      // (so Android using http://192.168.x.x:8787 gets downloadable LAN URLs, while Windows gets 127.0.0.1).
      const origin = `http://${req.headers.host || `127.0.0.1:${port}`}`;
      if (Array.isArray(raw.artifacts)) {
        raw.artifacts = raw.artifacts.map((art) => {
          if (art && typeof art.url === 'string' && art.url.startsWith('local://')) {
            const fname = path.basename(art.url.slice('local://'.length));
            return { ...art, url: `${origin}/files/${fname}` };
          }
          return art;
        });
      }
      // Note: Do NOT mutate signed fields when manifest was signed with an explicit base URL.
      // Only rewrite when unsigned local:// placeholders are used; otherwise serve raw bytes verbatim.
      const originalRaw = fs.readFileSync(manifestPath, 'utf8');
      const usesPlaceholders = originalRaw.includes('"local://');
      if (usesPlaceholders) {
        sendJson(res, 200, raw);
      } else {
        res.writeHead(200, {
          'Content-Type': 'application/json; charset=utf-8',
          'Content-Length': Buffer.byteLength(originalRaw),
          'Cache-Control': 'no-store',
          'Access-Control-Allow-Origin': '*',
        });
        res.end(originalRaw);
      }
    } catch (err) {
      sendJson(res, 500, { ok: false, error: String(err) });
    }
    return;
  }

  if (pathname.startsWith('/files/')) {
    const fileName = path.basename(pathname.slice('/files/'.length));
    const filePath = path.join(updatesDir, fileName);
    if (!fs.existsSync(filePath) || !fs.statSync(filePath).isFile()) {
      sendJson(res, 404, { ok: false, error: `File not found: ${fileName}` });
      return;
    }
    const st = fs.statSync(filePath);
    const ext = path.extname(fileName).toLowerCase();
    res.writeHead(200, {
      'Content-Type': MIME[ext] || 'application/octet-stream',
      'Content-Length': st.size,
      'Content-Disposition': `attachment; filename="${fileName}"`,
      'Cache-Control': 'no-store',
      'Access-Control-Allow-Origin': '*',
    });
    if (req.method === 'HEAD') {
      res.end();
      return;
    }
    fs.createReadStream(filePath).pipe(res);
    return;
  }

  sendJson(res, 404, { ok: false, error: 'Not found' });
});

server.listen(port, host, () => {
  console.log(`[DeadBolt Local Update Server] Serving ${updatesDir}`);
  console.log(`  Windows URL : http://127.0.0.1:${port}/manifest.json`);
  for (const ip of getLanIps()) {
    console.log(`  Android URL : http://${ip}:${port}/manifest.json`);
  }
  console.log(`  Health check: http://127.0.0.1:${port}/health`);
});
