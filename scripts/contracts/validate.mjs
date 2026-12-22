import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import Ajv2020 from 'ajv/dist/2020.js';
import addFormats from 'ajv-formats';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '../..');
const contractsDir = path.join(repoRoot, 'contracts');

const ajv = new Ajv2020({ allErrors: true, strict: false });
addFormats(ajv);

const schemaFiles = fs.readdirSync(contractsDir).filter((f) => f.endsWith('.schema.json')).sort();
if (schemaFiles.length === 0) {
  throw new Error('No .schema.json files found in /contracts.');
}

const validators = new Map();
for (const file of schemaFiles) {
  const fullPath = path.join(contractsDir, file);
  const schema = JSON.parse(fs.readFileSync(fullPath, 'utf8'));
  const validate = ajv.compile(schema);
  validators.set(file, validate);
  console.log(`[OK] Compiled schema: ${file}`);
}

function assertValid(schemaFile, dataPath, data) {
  const validate = validators.get(schemaFile);
  if (!validate) {
    throw new Error(`Missing validator for ${schemaFile}`);
  }
  const ok = validate(data);
  if (!ok) {
    console.error(`[FAIL] ${dataPath} failed ${schemaFile}:`, validate.errors);
    process.exitCode = 1;
    return false;
  }
  console.log(`[OK] Validated ${dataPath} against ${schemaFile}`);
  return true;
}

// 1. Validate canonical module registry
const moduleManifestPath = path.join(contractsDir, 'module-manifest.json');
const moduleManifest = JSON.parse(fs.readFileSync(moduleManifestPath, 'utf8'));
if (assertValid('module-manifest.schema.json', 'contracts/module-manifest.json', moduleManifest)) {
  const seenIds = new Set();
  for (const mod of moduleManifest.modules) {
    if (seenIds.has(mod.id)) {
      console.error(`[FAIL] Duplicate module id: ${mod.id}`);
      process.exitCode = 1;
    }
    seenIds.add(mod.id);

    if (mod.status === 'deferred' && (mod.userToggleable || mod.defaultEnabled)) {
      console.error(`[FAIL] Deferred module ${mod.id} must have userToggleable=false and defaultEnabled=false.`);
      process.exitCode = 1;
    }
  }
  const deferredCount = moduleManifest.modules.filter((m) => m.status === 'deferred').length;
  console.log(`[OK] Module registry check passed: ${moduleManifest.modules.length} total modules (${deferredCount} deferred hooks).`);
}

// 2. Validate example OTA manifest
const otaExamplePath = path.join(repoRoot, 'ota/manifest.example.json');
const otaExample = JSON.parse(fs.readFileSync(otaExamplePath, 'utf8'));
assertValid('ota-manifest.schema.json', 'ota/manifest.example.json', otaExample);

// 3. Smoke-test sample IPC frames
assertValid('ipc-protocol.schema.json', 'sample:request', {
  kind: 'request',
  id: 'req-1',
  method: 'get_status',
  params: {},
});
assertValid('ipc-protocol.schema.json', 'sample:response', {
  kind: 'response',
  id: 'req-1',
  ok: true,
  result: { serviceState: 'running', watchdogState: 'healthy' },
});
assertValid('ipc-protocol.schema.json', 'sample:event', {
  kind: 'event',
  event: 'telemetry_tick',
  data: { cpuPercent: 4.2, ramPercent: 31.8, netRxKbps: 120, netTxKbps: 28 },
  timestamp: '2026-12-22T13:30:00Z',
});

// 4. Smoke-test sample command envelope & audit event
assertValid('command-envelope.schema.json', 'sample:command', {
  version: 1,
  commandId: '11111111-1111-4111-8111-111111111111',
  targetDeviceId: '22222222-2222-4222-8222-222222222222',
  signerDeviceId: '33333333-3333-4333-8333-333333333333',
  moduleId: 'screenshots',
  action: 'capture_screen',
  payload: {},
  nonce: '0123456789abcdef0123456789abcdef',
  issuedAt: '2026-12-22T13:30:00Z',
  expiresAt: '2026-12-22T13:31:00Z',
  biometricChallengeId: null,
  ed25519Signature: 'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==',
});
assertValid('audit-event.schema.json', 'sample:audit', {
  eventId: '44444444-4444-4444-8444-444444444444',
  seq: 0,
  timestamp: '2026-12-22T13:30:00Z',
  actor: 'system',
  source: 'service',
  moduleId: 'service_core',
  action: 'service_started',
  result: 'ok',
  prevHash: '0'.repeat(64),
  eventHash: 'a'.repeat(64),
});
assertValid('pairing-qr.schema.json', 'sample:pairing-qr', {
  version: 1,
  sessionId: '55555555-5555-4555-8555-555555555555',
  pcDeviceId: '22222222-2222-4222-8222-222222222222',
  pcDisplayName: 'WORKSTATION-PC',
  pcEd25519PublicKey: 'AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=',
  pcEcdhPublicKey: 'BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB=',
  bleMac: 'AA:BB:CC:DD:EE:FF',
  bleServiceUuid: '66666666-6666-4666-8666-666666666666',
  nonce: 'fedcba9876543210fedcba9876543210',
  issuedAt: '2026-12-22T13:30:00Z',
  expiresAt: '2026-12-22T13:33:00Z',
});

if (process.exitCode && process.exitCode !== 0) {
  process.exit(process.exitCode);
}
console.log('All contract validations passed.');
