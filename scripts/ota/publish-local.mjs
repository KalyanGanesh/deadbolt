import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { sha256File, signManifest, verifyManifest } from '../../ota/verify-manifest.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '../..');
const updatesDir = path.join(repoRoot, 'local-updates');
const version = process.argv[2] || process.env.DEADBOLT_VERSION || '0.5.0';
const port = Number.parseInt(process.env.DEADBOLT_UPDATE_PORT || '8787', 10);

function detectBaseUrl() {
  if (process.env.DEADBOLT_LOCAL_BASE_URL) {
    return process.env.DEADBOLT_LOCAL_BASE_URL.replace(/\/+$/, '');
  }
  for (const ifaces of Object.values(os.networkInterfaces())) {
    if (!ifaces) continue;
    for (const info of ifaces) {
      if (info.family === 'IPv4' && !info.internal) {
        return `http://${info.address}:${port}`;
      }
    }
  }
  return `http://127.0.0.1:${port}`;
}

const baseUrl = detectBaseUrl();
const prodPrivPath = path.join(repoRoot, '.local-keys/ota-prod-private.pem');
const devPrivPath = path.join(repoRoot, '.local-keys/ota-ed25519-dev-private.pem');
const privKeyPath = fs.existsSync(prodPrivPath) ? prodPrivPath : devPrivPath;
const pubKeyPath = path.join(repoRoot, 'ota/public-keys/ota-release.pub.pem');

fs.mkdirSync(updatesDir, { recursive: true });

const artifacts = [];

// 1. Windows UI Hot-Patch Zip (from windows-ui/app/dist)
const uiDistDir = path.join(repoRoot, 'windows-ui/app/dist');
if (fs.existsSync(path.join(uiDistDir, 'index.html'))) {
  const uiZipName = `deadbolt-ui-${version}.zip`;
  const uiZipPath = path.join(updatesDir, uiZipName);
  if (fs.existsSync(uiZipPath)) fs.unlinkSync(uiZipPath);
  if (process.platform === 'win32') {
    execFileSync('powershell.exe', [
      '-NoProfile',
      '-Command',
      `Compress-Archive -Path "${uiDistDir}\\*" -DestinationPath "${uiZipPath}" -Force`,
    ], { stdio: 'inherit' });
  } else {
    execFileSync('zip', ['-r', uiZipPath, '.'], { cwd: uiDistDir, stdio: 'inherit' });
  }
  artifacts.push({
    kind: 'windows_ui_patch',
    version,
    url: `${baseUrl}/files/${uiZipName}`,
    sha256: sha256File(uiZipPath),
    sizeBytes: fs.statSync(uiZipPath).size,
    minCoreVersion: '0.1.0',
    mandatory: false,
  });
  console.log(`[OK] Packaged ${uiZipName} (${fs.statSync(uiZipPath).size} bytes)`);
}

// 2. Android APK (prefer release, fallback to debug)
const relApk = path.join(repoRoot, 'android-app/app/build/outputs/apk/release/app-release.apk');
const dbgApk = path.join(repoRoot, 'android-app/app/build/outputs/apk/debug/app-debug.apk');
const srcApk = fs.existsSync(relApk) ? relApk : fs.existsSync(dbgApk) ? dbgApk : null;
if (srcApk) {
  const apkName = `deadbolt-${version}.apk`;
  const destApk = path.join(updatesDir, apkName);
  fs.copyFileSync(srcApk, destApk);
  artifacts.push({
    kind: 'android_apk',
    version,
    url: `${baseUrl}/files/${apkName}`,
    sha256: sha256File(destApk),
    sizeBytes: fs.statSync(destApk).size,
    minCoreVersion: null,
    mandatory: false,
  });
  console.log(`[OK] Copied ${apkName} (${fs.statSync(destApk).size} bytes)`);
}

// 3. Windows MSI (if already built into local-updates/ or dist-msi/)
const candidateMsi = [
  path.join(updatesDir, `DeadBolt-${version}-x64.msi`),
  path.join(repoRoot, `dist-msi/DeadBolt-${version}-x64.msi`),
].find((p) => fs.existsSync(p));
if (candidateMsi) {
  const msiName = `DeadBolt-${version}-x64.msi`;
  const destMsi = path.join(updatesDir, msiName);
  if (candidateMsi !== destMsi) fs.copyFileSync(candidateMsi, destMsi);
  artifacts.push({
    kind: 'windows_msi',
    version,
    url: `${baseUrl}/files/${msiName}`,
    sha256: sha256File(destMsi),
    sizeBytes: fs.statSync(destMsi).size,
    minCoreVersion: null,
    mandatory: false,
  });
  console.log(`[OK] Registered ${msiName} (${fs.statSync(destMsi).size} bytes)`);
}

if (artifacts.length === 0) {
  console.error('[FAIL] No built artifacts found to publish into local-updates/.');
  process.exit(1);
}

const unsigned = {
  manifestVersion: 1,
  channel: 'local',
  publishedAt: new Date().toISOString(),
  releaseNotesUrl: `${baseUrl}/health`,
  artifacts,
};

if (!fs.existsSync(privKeyPath)) {
  console.error(`[FAIL] No Ed25519 private key found at ${privKeyPath}`);
  process.exit(1);
}

const signed = signManifest(unsigned, fs.readFileSync(privKeyPath, 'utf8'));
const pubKey = fs.readFileSync(pubKeyPath, 'utf8');
if (!verifyManifest(signed, pubKey)) {
  throw new Error('Signed local manifest failed Ed25519 verification against ota/public-keys/ota-release.pub.pem!');
}

const manifestPath = path.join(updatesDir, 'manifest.json');
fs.writeFileSync(manifestPath, JSON.stringify(signed, null, 2) + '\n', 'utf8');

const sums = artifacts.map((a) => `${a.sha256}  ${path.basename(a.url)}`).join('\n') + '\n';
fs.writeFileSync(path.join(updatesDir, 'SHA256SUMS.txt'), sums, 'utf8');

console.log(`[OK] Signed & verified local manifest: ${manifestPath}`);
console.log(`[OK] Base URL embedded: ${baseUrl}`);
console.log(`[OK] Artifacts published: ${artifacts.length}`);
