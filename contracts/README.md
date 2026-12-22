# DeadBolt Contracts (`/contracts`)

**Owner:** `@infra`  
**Contract Version:** `1.0.0`  
**Status:** LOCKED for Phase 1

All cross-platform boundaries (`windows-engine`, `windows-ui`, `android-app`, `supabase`, and `ota`) MUST conform to these Draft 2020-12 JSON Schemas. Breaking changes require bumping the schema `$id` major version and updating every consumer together.

| File | Purpose |
| :--- | :--- |
| `device.schema.json` | Registered Windows PC / Android device identity, keys & BLE metadata |
| `pairing-qr.schema.json` | Short-lived QR pairing payload shown on Windows, scanned by Android |
| `module-manifest.schema.json` | Schema for the modular `IAppModule` registry |
| `module-manifest.json` | Canonical list of all modules + 4 reserved deferred hooks |
| `command-envelope.schema.json` | Ed25519-signed command envelope with replay protection |
| `audit-event.schema.json` | Append-only SHA-256 hash-chained audit event |
| `ipc-protocol.schema.json` | Length-prefixed JSON frame protocol for `\\.\pipe\DeadBolt.Ipc.v1` |
| `ota-manifest.schema.json` | Signed GitHub Releases OTA manifest (`.msi`, `.apk`, UI `.zip` hot-patch) |

Validate all schemas and manifests via:

```powershell
cd scripts/contracts
npm install
npm run validate
```
