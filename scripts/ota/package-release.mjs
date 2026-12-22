import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { sha256File, signManifest, verifyManifest } from '../../ota/verify-manifest.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '../..');
const releaseDir = path.join(repoRoot, 'dist-release');
const uiDistDir = path.join(repoRoot, 'windows-ui/app/dist');
const uiZipPath = path.join(releaseDir, 'deadbolt-ui-0.1.0.zip');
const privKeyPath = path.join(repoRoot, '.local-keys/ota-ed25519-dev-private.pem');
const pubKeyPath = path.join(repoRoot, '.local-keys/ota-ed25519-dev-public.pem');

fs.mkdirSync(releaseDir, { recursive: true });
if (fs.existsSync(uiZipPath)) fs.unlinkSync(uiZipPath);

// Zip windows-ui/app/dist using PowerShell Compress-Archive (Windows native)
execFileSync('powershell.exe', [
  '-NoProfile',
  '-Command',
  `Compress-Archive -Path "${uiDistDir}\\*" -DestinationPath "${uiZipPath}" -Force`,
], { stdio: 'inherit' });

const uiSha = sha256File(uiZipPath);
const uiSize = fs.statSync(uiZipPath).size;

const artifacts = [
  {
    kind: 'windows_ui_patch',
    version: '0.1.0',
    url: 'https://github.com/OWNER/deadbolt/releases/download/ui-v0.1.0/deadbolt-ui-0.1.0.zip',
    sha256: uiSha,
    sizeBytes: uiSize,
    minCoreVersion: '0.1.0',
    mandatory: false,
  },
];

// Include signed Android release APK if built
const releaseApk = path.join(repoRoot, 'android-app/app/build/outputs/apk/release/app-release.apk');
const debugApk = path.join(repoRoot, 'android-app/app/build/outputs/apk/debug/app-debug.apk');
const apkToInclude = fs.existsSync(releaseApk) ? releaseApk : fs.existsSync(debugApk) ? debugApk : null;
if (apkToInclude) {
  const destApk = path.join(releaseDir, 'deadbolt-0.1.0.apk');
  fs.copyFileSync(apkToInclude, destApk);
  artifacts.push({
    kind: 'android_apk',
    version: '0.1.0',
    url: 'https://github.com/OWNER/deadbolt/releases/download/android-v0.1.0/deadbolt-0.1.0.apk',
    sha256: sha256File(destApk),
    sizeBytes: fs.statSync(destApk).size,
    minCoreVersion: null,
    mandatory: false,
  });
}

const unsigned = {
  manifestVersion: 1,
  channel: 'stable',
  publishedAt: new Date().toISOString(),
  releaseNotesUrl: 'https://github.com/OWNER/deadbolt/releases/tag/v0.1.0',
  artifacts,
};

const privKey = fs.readFileSync(privKeyPath, 'utf8');
const pubKey = fs.readFileSync(pubKeyPath, 'utf8');
const signed = signManifest(unsigned, privKey);

if (!verifyManifest(signed, pubKey)) {
  throw new Error('Generated OTA manifest failed Ed25519 self-verification!');
}

const manifestOut = path.join(releaseDir, 'manifest.json');
fs.writeFileSync(manifestOut, JSON.stringify(signed, null, 2) + '\n', 'utf8');
console.log(`[OK] Packaged UI hot-patch: ${uiZipPath} (${uiSize} bytes, sha256=${uiSha.slice(0, 16)}...)`);
console.log(`[OK] Wrote & verified signed manifest: ${manifestOut} (${artifacts.length} artifact(s)).`);
