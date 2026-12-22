# Security Policy

DeadBolt is a security-critical Windows + Android remote control suite. We take vulnerabilities seriously.

## Supported Versions

| Version | Supported |
| :--- | :--- |
| `0.x` (pre-release) | Active development (`main`) |

## Security Design Principles

- **Fail-safe & Emergency Exit:** Every blocking/lock action ships with safety timers, emergency hotkey, BLE offline unlock, offline TOTP, and recovery codes.
- **No plaintext secrets in repo:** Signing keys, `.jks`, `.pfx`, `.pem` private keys, and `.env` files are gitignored and managed exclusively via GitHub Actions Secrets.
- **Signed Commands & Updates:** Remote commands and OTA manifests (`manifest.json`, `.msi`, `.apk`, UI hot-patch `.zip`) are verified with Ed25519 signatures and SHA-256 checksums.
- **Row-Level Security:** Every exposed Supabase table enforces strict RLS (`TO authenticated`, ownership predicates via `(select auth.uid())`, zero `user_metadata` authorization).
- **Tamper Protection:** `DeadBolt.Service` and `DeadBolt.Watchdog` run with mutual heartbeats and ACL-hardened IPC pipes (`\\.\pipe\DeadBolt.Ipc.v1`).

## Reporting a Vulnerability

Please report security issues privately using GitHub Security Advisories on the repository rather than opening a public issue. Include reproduction steps, affected component (`windows-engine`, `windows-ui`, `android-app`, `supabase`, or `ota`), and potential impact.
