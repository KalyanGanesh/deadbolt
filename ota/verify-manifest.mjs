import crypto from 'node:crypto';
import fs from 'node:fs';

function canonicalize(value) {
  if (Array.isArray(value)) {
    return `[${value.map(canonicalize).join(',')}]`;
  }
  if (value && typeof value === 'object') {
    const keys = Object.keys(value).sort();
    return `{${keys.map((k) => `${JSON.stringify(k)}:${canonicalize(value[k])}`).join(',')}}`;
  }
  return JSON.stringify(value);
}

export function signManifest(unsignedManifest, privateKeyPem) {
  const payload = Buffer.from(canonicalize(unsignedManifest), 'utf8');
  const signature = crypto.sign(null, payload, privateKeyPem);
  return {
    ...unsignedManifest,
    ed25519Signature: signature.toString('base64'),
  };
}

export function verifyManifest(manifest, publicKeyPem) {
  const { ed25519Signature, ...unsigned } = manifest;
  if (!ed25519Signature) {
    throw new Error('Manifest is missing ed25519Signature.');
  }
  const payload = Buffer.from(canonicalize(unsigned), 'utf8');
  const sig = Buffer.from(ed25519Signature, 'base64');
  return crypto.verify(null, payload, publicKeyPem, sig);
}

export function sha256File(filePath) {
  const hash = crypto.createHash('sha256');
  hash.update(fs.readFileSync(filePath));
  return hash.digest('hex');
}

// CLI mode:
//   node ota/verify-manifest.mjs <manifest.json> <public.pem> [--artifact <kind> <file>]
const args = process.argv.slice(2);
if (process.argv[1] && process.argv[1].endsWith('verify-manifest.mjs')) {
  if (args.length < 2) {
    console.error('Usage: node ota/verify-manifest.mjs <manifest.json> <public.pem> [--artifact <kind> <file>]');
    process.exit(2);
  }
  const manifest = JSON.parse(fs.readFileSync(args[0], 'utf8'));
  const pubKey = fs.readFileSync(args[1], 'utf8');
  if (!verifyManifest(manifest, pubKey)) {
    console.error('[FAIL] Invalid Ed25519 manifest signature.');
    process.exit(1);
  }
  console.log('[OK] Manifest Ed25519 signature verified.');

  const artIdx = args.indexOf('--artifact');
  if (artIdx !== -1) {
    const kind = args[artIdx + 1];
    const file = args[artIdx + 2];
    const entry = manifest.artifacts.find((a) => a.kind === kind);
    if (!entry) {
      console.error(`[FAIL] Artifact kind "${kind}" not found in manifest.`);
      process.exit(1);
    }
    const actual = sha256File(file);
    if (actual !== entry.sha256) {
      console.error(`[FAIL] SHA-256 mismatch for ${kind}: expected ${entry.sha256}, got ${actual}`);
      process.exit(1);
    }
    console.log(`[OK] Artifact "${kind}" SHA-256 verified (${actual}).`);
  }
}
