# DeadBolt

Commercial-grade cross-platform **Windows + Android PC Security & Remote Control Suite** backed by **Supabase** and signed **GitHub Releases OTA**.

## Architecture

| Component | Path | Tech Stack | Owner |
| :--- | :--- | :--- | :--- |
| Contracts & Schemas | `/contracts` | JSON Schema (Draft 2020-12) | `@infra` |
| Backend & RLS | `/supabase` | PostgreSQL, Auth, Realtime, RLS | `@infra` |
| OTA & Manifest | `/ota` | Signed `manifest.json` + Ed25519 + SHA-256 | `@infra` |
| Branding & Signing | `/scripts` | SVG -> `.ico`/`.bmp`/`mipmap`, dev keygen | `@infra` |
| Windows Engine | `/windows-engine` | C# (`.NET 10 Native AOT`), Service + Watchdog + CLI + WiX v5 | `@windows-core` |
| Windows Control Panel | `/windows-ui` | C# WebView2 Shell + React/TS/Vite/Tailwind v4/`shadcn/ui` | `@windows-ui` |
| Android App | `/android-app` | Kotlin + Jetpack Compose (Material 3) *(Phase 2)* | `@android-app` |

## Current Status

- **Phase 0 (Repo, Contracts, Supabase, Branding & CI):** In progress.
- **Phase 1 (Windows Core + Live Theme Studio):** Pending Review Gate 0.
- **Phase 2 (Android App & QR+BLE Pairing):** Planned.
- **Phase 3 (Core Modules + Emergency Exit):** Planned.
- **Phase 4 (Extra Security, Rich Extras & OTA Packaging):** Planned.

## Quick Links

- [Security Policy](SECURITY.md)
- [Signing Secrets Guide](scripts/signing/SIGNING_SECRETS.md)
- [Module Registry](contracts/module-manifest.json)
- [Supabase Setup](supabase/README.md)
- [OTA Verification](ota/README.md)

## Local Dev Setup

1. Generate branding assets (`.ico`, MSI banners, web icons, Android adaptive icons):
   ```powershell
   cd scripts/branding
   npm install
   npm run generate
   ```
2. Generate local dev signing keys (stored in gitignored `.local-keys/`):
   ```powershell
   pwsh -File scripts/signing/generate-dev-keys.ps1
   # or on Windows PowerShell 5.1:
   powershell -ExecutionPolicy Bypass -File scripts/signing/generate-dev-keys.ps1
   ```
3. Validate `/contracts` JSON Schemas & `/ota/manifest.example.json`:
   ```powershell
   cd scripts/contracts
   npm install
   npm run validate
   ```

## License

TBD (add `LICENSE` before first public release).
