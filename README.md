# DeadBolt

**Commercial-grade cross-platform Windows + Android PC Security & Remote Control Suite**, backed by **Supabase** (Auth, RLS PostgreSQL, Phoenix Realtime) and **Ed25519-signed GitHub Releases OTA**.

**Latest Release:** [`v0.4.6`](https://github.com/KalyanGanesh/deadbolt/releases/tag/v0.4.6) · **Contract Version:** `1.0.0` · **License:** [MIT](LICENSE)

---

## Live Downloads (`v0.4.6`)

| Platform | Artifact | Size | Verification | Download |
| :--- | :--- | ---: | :--- | :--- |
| **Windows 10/11 (x64)** | `DeadBolt-0.4.6-x64.msi` | 7.55 MB | Authenticode + `SHA256SUMS.txt` | [Download MSI](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/DeadBolt-0.4.6-x64.msi) |
| **Android 8.0+ (API 26–36)** | `deadbolt-0.4.6.apk` | 2.30 MB | APK Release Signature + R8 | [Download APK](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/deadbolt-0.4.6.apk) |
| **Windows UI Hot-Patch** | `deadbolt-ui-0.4.6.zip` | 302 KB | Ed25519 `manifest.json` + SHA-256 | [Download UI Zip](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/deadbolt-ui-0.4.6.zip) |
| **Signed OTA Manifest** | `manifest.json` | 1.3 KB | Ed25519 Public Key (`ota/public-keys/ota-release.pub.pem`) | [View Manifest](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/manifest.json) |

---

## System Blueprint at a Glance

```mermaid
flowchart LR
    subgraph ANDROID["Android Companion App (Kotlin + Jetpack Compose)"]
        AUI["Guard PIN + Fingerprint Challenge"]
        AKEY["AndroidKeyStore AES-GCM + Ed25519"]
        AQR["CameraX + ZXing QR Scanner"]
        ATILE["Quick Settings Tile & Home Widget"]
    end

    subgraph SUPABASE["Supabase Cloud Backend (ap-south-1)"]
        SAUTH["GoTrue Auth (Email / Password + JWT)"]
        SDB["PostgreSQL + Strict RLS (7 Tables)"]
        SRT["Phoenix Realtime WebSocket"]
    end

    subgraph WIN0["Windows Session 0 (NT AUTHORITY\\SYSTEM)"]
        WSVC["DeadBolt.Service.exe (.NET 10 Native AOT)"]
        WWATCH["DeadBolt.Watchdog.exe (Mutual Heartbeat)"]
        WMODS["ModuleRegistry (35 Active + 4 Deferred Hooks)"]
        WLOG["DPAPI State + Hash-Chained audit.jsonl"]
    end

    subgraph WIN1["Windows Session 1 (Interactive User Desktop)"]
        WPANEL["DeadBolt.Panel.exe (WinForms + WebView2 + Tray)"]
        WREACT["React 19 Control Panel (4 Live Themes)"]
    end

    subgraph GITHUB["GitHub Releases OTA"]
        GMAN["Ed25519-Signed manifest.json"]
        GART["MSI + APK + WebView2 UI Hot-Patch Zip"]
    end

    AKEY -->|Signed commands + Auth| SAUTH
    AKEY -->|POST commands & toggles| SDB
    SDB --> SRT
    SRT -->|wss realtime events| WSVC
    WSVC -->|IPC Named Pipe DeadBolt.Ipc.v1| WPANEL
    WPANEL -->|Hosts & bridges| WREACT
    WSVC <-->|Heartbeat DeadBolt.Watchdog.v1| WWATCH
    WSVC --> WMODS
    WSVC --> WLOG
    AUI --> AKEY
    AQR -->|Claim pairing_sessions| SDB
    ATILE --> AKEY
    WSVC -->|Check & atomic UI swap| GMAN
    AUI -->|Verify manifest & PackageInstaller| GMAN
    GMAN --> GART
```

---

## Key Features Built

### 1. Windows Background Engine (`/windows-engine`, `.NET 10 Native AOT`)
- **Tamper-Hardened Dual Process:** `DeadBolt.Service.exe` (LocalSystem service with Win32 `SetServiceObjectSecurity` SDDL DACL) paired with `DeadBolt.Watchdog.exe` over `\\.\pipe\DeadBolt.Watchdog.v1` and `deadbolt.exe` admin CLI.
- **Zero-Reflection AOT Contracts:** `System.Text.Json` source generation (`DeadBoltJsonContext`) and static `ModuleRegistry` hosting **35 active modules** + **4 reserved deferred hooks**.
- **Session-0 → Session-1 Desktop Bridge:** Routes interactive actions (`desktop_lock_now`, `desktop_capture_screen`) over `\\.\pipe\DeadBolt.Ipc.v1` to `DeadBolt.Panel.exe` so Lock Screen executes `LockWorkStation()` immediately in Session 1 and Screenshots capture real JPEG frames back to Android.
- **Real Win32 OS Hooks:** GDI desktop capture, `avicap32.dll` + DirectShow webcam capture, raw COM vtable WASAPI volume/mute, cancellable Win32 `Beep` siren, global `Ctrl+Alt+Shift+U` `RegisterHotKey`, `HKLM` legal notice banner, `netsh` BSSID + IP geolocation, `GetSystemTimes`/`GlobalMemoryStatusEx` real telemetry, `USBSTOR` registry control, Security Log `4625` monitor, `SendInput` cursor/click, and zip backup.
- **Emergency Exit Safeguards:** Mandatory safety timers (`5m` input block, `10m` alarm), global `Ctrl+Alt+Shift+U` hotkey, RFC 6238 offline TOTP, 10 DPAPI-persisted single-use recovery codes, BLE HMAC unlock, exponential-delay admin passphrase, and Windows Safe Mode (`SM_CLEANBOOT`) bypass.

### 2. Windows Control Panel (`/windows-ui`, WebView2 + React 19 + Tailwind v4)
- **Live Theme Studio:** 4 live switchable presets — **Frost Glass** (default), **Retro / Pixelated** (`@8bitcn` pixel borders), **ASCII / Terminal** (Phosphor Green / Amber), and **Maglev Clean** — plus **Left Sidebar** (default) vs. **Bottom Dock** layout, density controls, and zero-red-glow enforcement.
- **Keyboard-Only 4-Digit App PIN:** Default `1234` verified by `PBKDF2-SHA256` (210k iterations) + DPAPI storage with exponential backoff.
- **Live Cloud Pairing & OTA:** Sign in to Supabase, generate 3-minute scannable QR pairing payloads, monitor hash-chained `audit.jsonl`, toggle modules live, and apply atomic Ed25519-verified WebView2 UI hot-patches without reinstalling the `.msi`.

### 3. Android Companion App (`/android-app`, Kotlin + Material 3)
- **Zero-Trust Unlock & Key Storage:** On-screen 0–9 touch Guard PIN keypad + `BIOMETRIC_STRONG` fingerprint Keystore challenge (NO face unlock), plus `AndroidKeyStore` AES-256-GCM encryption for the resting Ed25519 seed and Supabase refresh token.
- **Cross-API Ed25519 Signing (`API 26–36`):** Uses `net.i2p.crypto:eddsa` to generate raw 32-byte keys, sign canonical whole-second UTC commands (`yyyy-MM-ddTHH:mm:ssZ`), and cryptographically verify OTA `manifest.json` signatures on every supported Android version.
- **Remote Control & Screenshot Viewer:** Fingerprint-gated **Loud Alarm**, instant **Lock Screen**, inline **Captured Desktop Screenshot** viewer, **Mute Audio**, live **Ping PC**, BLE proximity scan, live **Quick Settings Tile**, **Home Widget**, and CameraX + ZXing QR pairing scanner.

---

## Quick Start (End Users)

1. **Install on Windows:** Download and run [`DeadBolt-0.4.6-x64.msi`](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/DeadBolt-0.4.6-x64.msi) *(if Windows SmartScreen prompts because the test cert is self-signed, choose **More info → Run anyway**)*.
2. **Install on Android:** Install [`deadbolt-0.4.6.apk`](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/deadbolt-0.4.6.apk).
3. **Unlock Both Apps:** Enter the default dev PIN `1234` *(change both PINs in Settings / Pair PC afterward)*.
4. **Connect & Pair:**
   - Open **DeadBolt Control Panel** on Windows (keep it running in the system tray for desktop lock/screenshot support).
   - Go to **Pairing**, enter your Supabase URL, Publishable Key, and email/password to sign in *(or create an account and confirm email)*.
   - Click **Generate Live Pairing QR**.
   - On Android, open **Pair PC**, sign into the same Supabase account, and tap **Scan Windows Pairing QR**.
5. **Control Remotely:** From Android **Home** or **Modules**, tap **Ping PC**, **Lock Screen**, **Screenshot**, **Loud Alarm** (fingerprint-verified), or toggle any active module.
6. **Emergency Override on PC:** Press **`Ctrl+Alt+Shift+U`** anytime to immediately terminate active input blocks and sirens.

---

## Documentation Blueprints (`/docs`)

| Guide | What It Covers |
| :--- | :--- |
| [Architecture & End-to-End Blueprints](docs/ARCHITECTURE.md) | System diagrams, Session-0 vs. Session-1 Windows IPC bridge, Realtime WebSocket relay, sequence flows, WebView2 theme engine |
| [Security, Cryptography & Schema](docs/SECURITY_AND_PROTOCOLS.md) | Canonical Ed25519 signing spec, Postgres `timestamptz` UTC fix, DPAPI / AndroidKeyStore encryption, 7-table RLS policies, hash-chained audit logs, Emergency Exit matrix |
| [Build, Deployment & GitHub Release Guide](docs/BUILD_AND_RELEASE.md) | How everything was built from scratch, Supabase provisioning, key generation, GitHub Actions Secrets, local builds, WiX v5 MSI, and automated `vX.Y.Z` Unified Releases |
| [Complete Module Catalog (39 Modules)](docs/MODULES.md) | Breakdown of all Foundation, Emergency, Core, Extra Security, Rich Extras, and Reserved Deferred modules (`contracts/module-manifest.json`) |
| [Changelog](CHANGELOG.md) | Version-by-version engineering history and real-device bug fixes (`v0.1.0` → `v0.4.6`) |
| [Security Policy](SECURITY.md) | Disclosure guidelines and core security invariants |

---

## Repository Map

```text
deadbolt/
├── android-app/        # Kotlin + Jetpack Compose Material 3 companion APK
├── contracts/          # 7 Locked Draft 2020-12 JSON Schemas + module-manifest.json
├── docs/               # Full technical blueprints, build manual & module catalog
├── ota/                # Ed25519 public key + manifest verifier (verify-manifest.mjs)
├── scripts/
│   ├── branding/       # Master SVGs + @resvg/resvg-js generator (.ico, .bmp, mipmap)
│   ├── contracts/      # AJV schema & sample validator
│   ├── ota/            # Local OTA bundler & Ed25519 signer
│   └── signing/        # Dev keypair generator + GitHub Actions secrets guide
├── supabase/           # Postgres migrations (RLS + FK indexes) + module_catalog seed
├── windows-engine/     # .NET 10 Native AOT Solution (Service, Watchdog, CLI, Core, Modules, Tests, WiX MSI)
├── windows-ui/         # WinForms WebView2 + Tray Host (Session 1) + React 19 Vite Tailwind v4 UI
├── .github/workflows/  # CI + Unified Release (MSI + APK + UI Hot-Patch + Ed25519 manifest)
├── CHANGELOG.md
├── LICENSE             # MIT License
└── SECURITY.md
```

---

## Quick Developer Commands

```powershell
# 1. Validate all JSON contracts, samples & 39-module registry
node scripts/contracts/validate.mjs

# 2. Regenerate all branding icons & WiX installer bitmaps from SVG
cd scripts/branding && npm install && npm run generate

# 3. Typecheck & build Windows Control Panel React bundle
cd windows-ui/app && npm install && npx tsc --noEmit && npm run build

# 4. Test & compile Windows Engine (.NET 10 x64)
dotnet test windows-engine/DeadBolt.sln -c Release

# 5. Build Android APK (Debug / Signed Release)
cd android-app
.\gradlew.bat :app:assembleRelease --no-daemon
```

---

## License

Licensed under the **[MIT License](LICENSE)** — Copyright © 2026 KalyanGanesh.
