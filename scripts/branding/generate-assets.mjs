import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { Resvg } from '@resvg/resvg-js';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '../..');
const svgDir = path.join(__dirname, 'svg');

function ensureDir(dir) {
  fs.mkdirSync(dir, { recursive: true });
}

function renderPngBuffer(svgString, width, height = width) {
  const resvg = new Resvg(svgString, {
    fitTo: { mode: 'width', value: width },
    background: 'rgba(0,0,0,0)',
  });
  const rendered = resvg.render();
  if (rendered.width !== width || rendered.height !== height) {
    // Re-render without background mismatch if aspect ratio differs
    return rendered;
  }
  return rendered;
}

/**
 * Encodes one or more PNG buffers into a standard Windows multi-size .ico file
 * (PNG-compressed entries supported on Windows Vista+ / .NET / WiX / WebView2).
 */
function encodeIco(pngEntries) {
  const count = pngEntries.length;
  const headerSize = 6 + count * 16;
  const header = Buffer.alloc(headerSize);
  header.writeUInt16LE(0, 0); // reserved
  header.writeUInt16LE(1, 2); // type = icon
  header.writeUInt16LE(count, 4);

  let offset = headerSize;
  const chunks = [header];

  for (let i = 0; i < count; i++) {
    const { size, data } = pngEntries[i];
    const entryOffset = 6 + i * 16;
    header.writeUInt8(size >= 256 ? 0 : size, entryOffset); // width
    header.writeUInt8(size >= 256 ? 0 : size, entryOffset + 1); // height
    header.writeUInt8(0, entryOffset + 2); // palette count
    header.writeUInt8(0, entryOffset + 3); // reserved
    header.writeUInt16LE(1, entryOffset + 4); // planes
    header.writeUInt16LE(32, entryOffset + 6); // bpp
    header.writeUInt32LE(data.length, entryOffset + 8);
    header.writeUInt32LE(offset, entryOffset + 12);
    chunks.push(data);
    offset += data.length;
  }

  return Buffer.concat(chunks);
}

/**
 * Encodes raw RGBA pixels into an uncompressed 24-bit bottom-up Windows BMP
 * (required by WiX Toolset WixUI_InstallDir banner & dialog bitmaps).
 */
function encodeBmp24(rgba, width, height) {
  const rowSize = Math.ceil((width * 3) / 4) * 4;
  const pixelBytes = rowSize * height;
  const fileSize = 54 + pixelBytes;
  const buf = Buffer.alloc(fileSize);

  // BITMAPFILEHEADER (14 bytes)
  buf.write('BM', 0, 'ascii');
  buf.writeUInt32LE(fileSize, 2);
  buf.writeUInt32LE(0, 6);
  buf.writeUInt32LE(54, 10);

  // BITMAPINFOHEADER (40 bytes)
  buf.writeUInt32LE(40, 14);
  buf.writeInt32LE(width, 18);
  buf.writeInt32LE(height, 22); // positive = bottom-up
  buf.writeUInt16LE(1, 26); // planes
  buf.writeUInt16LE(24, 28); // bpp
  buf.writeUInt32LE(0, 30); // BI_RGB
  buf.writeUInt32LE(pixelBytes, 34);
  buf.writeInt32LE(2835, 38); // ~72 dpi
  buf.writeInt32LE(2835, 42);
  buf.writeUInt32LE(0, 46);
  buf.writeUInt32LE(0, 50);

  for (let y = 0; y < height; y++) {
    const srcRow = (height - 1 - y) * width * 4;
    const dstRow = 54 + y * rowSize;
    for (let x = 0; x < width; x++) {
      const si = srcRow + x * 4;
      const di = dstRow + x * 3;
      const a = rgba[si + 3] / 255;
      // Composite onto white for banner cleanliness
      const r = Math.round(rgba[si] * a + 255 * (1 - a));
      const g = Math.round(rgba[si + 1] * a + 255 * (1 - a));
      const b = Math.round(rgba[si + 2] * a + 255 * (1 - a));
      buf[di] = b;
      buf[di + 1] = g;
      buf[di + 2] = r;
    }
  }
  return buf;
}

function buildWixBannerSvg() {
  return `<svg xmlns="http://www.w3.org/2000/svg" width="493" height="58" viewBox="0 0 493 58">
    <rect width="493" height="58" fill="#0B1220"/>
    <rect y="56" width="493" height="2" fill="#38BDF8"/>
    <g transform="translate(437, 5) scale(0.185)">
      <rect x="8" y="8" width="240" height="240" rx="56" fill="#111C33" stroke="#334155" stroke-width="6"/>
      <path d="M88 112V82C88 59.9 105.9 42 128 42C150.1 42 168 59.9 168 82V112" stroke="#E2E8F0" stroke-width="18" stroke-linecap="round" fill="none"/>
      <rect x="62" y="106" width="132" height="106" rx="24" fill="#F8FAFC"/>
      <rect x="148" y="144" width="52" height="30" rx="8" fill="#0B1220"/>
      <rect x="164" y="150" width="38" height="18" rx="5" fill="#38BDF8"/>
      <path d="M126 130L106 162H122L116 188L142 152H125L134 130H126Z" fill="#0B1220"/>
    </g>
    <text x="18" y="29" fill="#F8FAFC" font-family="Segoe UI, Arial, sans-serif" font-size="16" font-weight="700">DeadBolt</text>
    <text x="18" y="45" fill="#94A3B8" font-family="Segoe UI, Arial, sans-serif" font-size="10">PC Security &amp; Remote Control Engine</text>
  </svg>`;
}

function buildWixDialogSvg() {
  return `<svg xmlns="http://www.w3.org/2000/svg" width="493" height="312" viewBox="0 0 493 312">
    <rect width="493" height="312" fill="#F8FAFC"/>
    <rect width="164" height="312" fill="#0B1220"/>
    <rect x="162" width="2" height="312" fill="#38BDF8"/>
    <g transform="translate(34, 62) scale(0.37)">
      <rect x="8" y="8" width="240" height="240" rx="56" fill="#111C33" stroke="#1E293B" stroke-width="6"/>
      <path d="M88 112V82C88 59.9 105.9 42 128 42C150.1 42 168 59.9 168 82V112" stroke="#E2E8F0" stroke-width="18" stroke-linecap="round" fill="none"/>
      <rect x="62" y="106" width="132" height="106" rx="24" fill="#F8FAFC"/>
      <rect x="148" y="144" width="52" height="30" rx="8" fill="#0B1220"/>
      <rect x="164" y="150" width="38" height="18" rx="5" fill="#38BDF8"/>
      <path d="M126 130L106 162H122L116 188L142 152H125L134 130H126Z" fill="#0B1220"/>
    </g>
    <text x="82" y="192" text-anchor="middle" fill="#F8FAFC" font-family="Segoe UI, Arial, sans-serif" font-size="18" font-weight="700">DeadBolt</text>
    <text x="82" y="212" text-anchor="middle" fill="#94A3B8" font-family="Segoe UI, Arial, sans-serif" font-size="9">Windows Core Installer</text>
    <text x="82" y="276" text-anchor="middle" fill="#64748B" font-family="Segoe UI, Arial, sans-serif" font-size="8">Native AOT Service • Watchdog</text>
    <text x="82" y="289" text-anchor="middle" fill="#64748B" font-family="Segoe UI, Arial, sans-serif" font-size="8">Signed OTA • Tamper Protected</text>
  </svg>`;
}

function writeIcoFromSvg(svgStr, sizes, outPath) {
  ensureDir(path.dirname(outPath));
  const entries = sizes.map((size) => {
    const rendered = renderPngBuffer(svgStr, size, size);
    return { size, data: Buffer.from(rendered.asPng()) };
  });
  fs.writeFileSync(outPath, encodeIco(entries));
}

function writePngFromSvg(svgStr, size, outPath) {
  ensureDir(path.dirname(outPath));
  const rendered = renderPngBuffer(svgStr, size, size);
  fs.writeFileSync(outPath, Buffer.from(rendered.asPng()));
}

function writeBmpFromSvg(svgStr, width, height, outPath) {
  ensureDir(path.dirname(outPath));
  const resvg = new Resvg(svgStr, {
    fitTo: { mode: 'width', value: width },
    background: '#0B1220',
  });
  const rendered = resvg.render();
  fs.writeFileSync(outPath, encodeBmp24(rendered.pixels, rendered.width, rendered.height));
}

const logoSvg = fs.readFileSync(path.join(svgDir, 'deadbolt-logo.svg'), 'utf8');
const markSvg = fs.readFileSync(path.join(svgDir, 'deadbolt-mark.svg'), 'utf8');
const trayOnlineSvg = fs.readFileSync(path.join(svgDir, 'tray-online.svg'), 'utf8');
const trayOfflineSvg = fs.readFileSync(path.join(svgDir, 'tray-offline.svg'), 'utf8');
const trayLockedSvg = fs.readFileSync(path.join(svgDir, 'tray-locked.svg'), 'utf8');

const appIcoSizes = [16, 24, 32, 48, 64, 128, 256];
const trayIcoSizes = [16, 20, 24, 32, 48];

// 1. Windows Installer assets (WiX v5)
const installerAssets = path.join(repoRoot, 'windows-engine/src/DeadBolt.Installer/assets');
writeIcoFromSvg(logoSvg, appIcoSizes, path.join(installerAssets, 'deadbolt.ico'));
writeBmpFromSvg(buildWixBannerSvg(), 493, 58, path.join(installerAssets, 'banner-top.bmp'));
writeBmpFromSvg(buildWixDialogSvg(), 493, 312, path.join(installerAssets, 'dialog-bg.bmp'));

// 2. Windows WebView2 Host & Tray icons
const hostAssets = path.join(repoRoot, 'windows-ui/host/assets');
writeIcoFromSvg(logoSvg, appIcoSizes, path.join(hostAssets, 'deadbolt.ico'));
writeIcoFromSvg(trayOnlineSvg, trayIcoSizes, path.join(hostAssets, 'tray-online.ico'));
writeIcoFromSvg(trayOfflineSvg, trayIcoSizes, path.join(hostAssets, 'tray-offline.ico'));
writeIcoFromSvg(trayLockedSvg, trayIcoSizes, path.join(hostAssets, 'tray-locked.ico'));

// 3. Web Control Panel icons
const webPublic = path.join(repoRoot, 'windows-ui/app/public');
ensureDir(webPublic);
fs.writeFileSync(path.join(webPublic, 'favicon.svg'), logoSvg, 'utf8');
fs.writeFileSync(path.join(webPublic, 'deadbolt-mark.svg'), markSvg, 'utf8');
writeIcoFromSvg(logoSvg, [16, 32, 48], path.join(webPublic, 'favicon.ico'));
writePngFromSvg(logoSvg, 192, path.join(webPublic, 'icon-192.png'));
writePngFromSvg(logoSvg, 512, path.join(webPublic, 'icon-512.png'));

// 4. Android Adaptive Icons (mipmap-*)
const androidRes = path.join(repoRoot, 'android-app/app/src/main/res');
const densities = [
  { name: 'mipmap-mdpi', launcher: 48, fg: 108 },
  { name: 'mipmap-hdpi', launcher: 72, fg: 162 },
  { name: 'mipmap-xhdpi', launcher: 96, fg: 216 },
  { name: 'mipmap-xxhdpi', launcher: 144, fg: 324 },
  { name: 'mipmap-xxxhdpi', launcher: 192, fg: 432 },
];

// Wrap mark inside safe 66% center zone for adaptive icon foreground
const adaptiveFgSvg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 108 108" fill="none">
  <g transform="translate(22, 22) scale(0.25)">
    ${markSvg.replace(/<\/?svg[^>]*>/g, '')}
  </g>
</svg>`;

const adaptiveMonoSvg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 108 108" fill="none">
  <g transform="translate(22, 22) scale(0.25)">
    ${markSvg.replace(/<\/?svg[^>]*>/g, '').replaceAll('#38BDF8', '#FFFFFF').replaceAll('#F8FAFC', '#FFFFFF')}
  </g>
</svg>`;

for (const d of densities) {
  const dir = path.join(androidRes, d.name);
  writePngFromSvg(logoSvg, d.launcher, path.join(dir, 'ic_launcher.png'));
  writePngFromSvg(adaptiveFgSvg, d.fg, path.join(dir, 'ic_launcher_foreground.png'));
  writePngFromSvg(adaptiveMonoSvg, d.fg, path.join(dir, 'ic_launcher_monochrome.png'));
}

const anyDpiDir = path.join(androidRes, 'mipmap-anydpi-v26');
ensureDir(anyDpiDir);
const adaptiveXml = `<?xml version="1.0" encoding="utf-8"?>
<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">
    <background android:drawable="@color/ic_launcher_background" />
    <foreground android:drawable="@mipmap/ic_launcher_foreground" />
    <monochrome android:drawable="@mipmap/ic_launcher_monochrome" />
</adaptive-icon>
`;
fs.writeFileSync(path.join(anyDpiDir, 'ic_launcher.xml'), adaptiveXml, 'utf8');
fs.writeFileSync(path.join(anyDpiDir, 'ic_launcher_round.xml'), adaptiveXml, 'utf8');

const valuesDir = path.join(androidRes, 'values');
ensureDir(valuesDir);
fs.writeFileSync(
  path.join(valuesDir, 'ic_launcher_background.xml'),
  `<?xml version="1.0" encoding="utf-8"?>\n<resources>\n    <color name="ic_launcher_background">#0B1220</color>\n</resources>\n`,
  'utf8',
);

console.log('Generated all DeadBolt branding assets cleanly.');
