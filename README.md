<div align="center">

<a href="https://github.com/KalyanGanesh/deadbolt/releases/latest">
  <img src="docs/assets/banner.svg" alt="DeadBolt — Cross-Platform PC Security & Remote Control Suite" width="100%" />
</a>

<br /><br />

[![Latest Release](https://img.shields.io/github/v/release/KalyanGanesh/deadbolt?style=for-the-badge&logo=github&color=38BDF8&labelColor=0B1220)](https://github.com/KalyanGanesh/deadbolt/releases/latest)
[![CI Status](https://img.shields.io/github/actions/workflow/status/KalyanGanesh/deadbolt/ci.yml?branch=main&style=for-the-badge&logo=githubactions&label=CI&labelColor=0B1220)](https://github.com/KalyanGanesh/deadbolt/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-34D399?style=for-the-badge&labelColor=0B1220)](LICENSE)
[![.NET 10 Native AOT](https://img.shields.io/badge/.NET%2010-Native%20AOT-818CF8?style=for-the-badge&logo=dotnet&labelColor=0B1220)](windows-engine/README.md)
[![Android API 26+](https://img.shields.io/badge/Android-API%2026%2B%20Compose-34D399?style=for-the-badge&logo=android&labelColor=0B1220)](android-app/README.md)
[![Supabase RLS](https://img.shields.io/badge/Supabase-Auth%20%2B%20Realtime%20RLS-3ECF8E?style=for-the-badge&logo=supabase&labelColor=0B1220)](supabase/README.md)

<p>
  <strong>Tamper-hardened Windows background security engine &amp; Material 3 Android remote companion</strong><br />
  Powered by <strong>Ed25519 signed commands</strong>, <strong>Supabase Realtime + RLS</strong>, and <strong>zero-reinstall signed OTA updates</strong>.
</p>

[⬇️ Download v0.4.6](https://github.com/KalyanGanesh/deadbolt/releases/tag/v0.4.6) &nbsp;·&nbsp;
[📸 Showcase](#-live-app-showcase) &nbsp;·&nbsp;
[🏗️ Architecture](docs/ARCHITECTURE.md) &nbsp;·&nbsp;
[🔐 Security](docs/SECURITY_AND_PROTOCOLS.md) &nbsp;·&nbsp;
[🧩 39 Modules](docs/MODULES.md) &nbsp;·&nbsp;
[🛠️ Build Guide](docs/BUILD_AND_RELEASE.md)

</div>

---

## ⬇️ Latest Release Downloads (`v0.4.6`)

| Platform | Package | Size | Verification | Download |
| :--- | :--- | ---: | :--- | :--- |
| **Windows 10 / 11 (x64)** | `DeadBolt-0.4.6-x64.msi` | 7.55 MB | Authenticode + `SHA256SUMS.txt` | [**Download MSI**](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/DeadBolt-0.4.6-x64.msi) |
| **Android 8.0+ (API 26–36)** | `deadbolt-0.4.6.apk` | 2.30 MB | R8 + APK Release Signature | [**Download APK**](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/deadbolt-0.4.6.apk) |
| **Windows UI Hot-Patch** | `deadbolt-ui-0.4.6.zip` | 302 KB | Ed25519 `manifest.json` + SHA-256 | [**Download UI Zip**](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/deadbolt-ui-0.4.6.zip) |
| **Signed OTA Manifest** | `manifest.json` | 1.3 KB | Verified via `ota-release.pub.pem` | [**Inspect JSON**](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/manifest.json) |

---

## 📸 Live App Showcase

<table>
  <tr>
    <th width="67%">Windows Control Panel — Frost Glass &amp; Live Theme Studio</th>
    <th width="33%">Android Companion App — Live Control</th>
  </tr>
  <tr>
    <td align="center">
      <img src="docs/assets/windows-control-panel.png" alt="DeadBolt Windows Control Panel showing Frost Glass theme and Live Theme Studio" />
      <br /><sub>React 19 + Tailwind v4 inside WebView2 · 4 Live Themes · Keyboard-only PIN</sub>
    </td>
    <td align="center">
      <img src="docs/assets/android-companion.jpg" alt="DeadBolt Android Companion App connected to PC with EXECUTED lock status" />
      <br /><sub>Jetpack Compose Material 3 · Biometric Fingerprint · Live Screenshot Viewer</sub>
    </td>
  </tr>
</table>

---

## ✨ Why DeadBolt?

<table>
  <tr>
    <td width="50%" valign="top">
      <h3>🛡️ Tamper-Hardened Windows Engine</h3>
      <ul>
        <li><strong>.NET 10 Native AOT:</strong> Zero-reflection background Service + Watchdog (<code>DeadBolt.Service.exe</code> + <code>DeadBolt.Watchdog.exe</code>) + admin CLI.</li>
        <li><strong>Kernel &amp; Service Hardening:</strong> Win32 SDDL DACL (<code>SetServiceObjectSecurity</code>), interactive-session ACL Named Pipes (<code>DeadBolt.Ipc.v1</code>), and DPAPI-encrypted state.</li>
        <li><strong>Session-0 ↔ Session-1 Bridge:</strong> Executes instant <code>LockWorkStation()</code> and real JPEG desktop capture cleanly from interactive Session 1 back to Android.</li>
        <li><strong>Real OS Subsystems:</strong> GDI/GDI+ screenshots, DirectShow + <code>avicap32</code> webcam, COM WASAPI audio/siren, global <code>Ctrl+Alt+Shift+U</code> hotkey, Wi-Fi/IP geo, USB policy, Security Log <code>4625</code> queries, and system telemetry.</li>
      </ul>
    </td>
    <td width="50%" valign="top">
      <h3>📱 Zero-Trust Android Companion</h3>
      <ul>
        <li><strong>Cross-API Ed25519 Signing (API 26–36):</strong> Every remote command is signed with hardware-encrypted keys (<code>AndroidKeyStore</code> AES-256-GCM + <code>net.i2p.crypto:eddsa</code>).</li>
        <li><strong>Biometrics + Guard PIN:</strong> Android-only 0–9 keypad + strict <code>BIOMETRIC_STRONG</code> fingerprint Keystore challenges (zero face unlock).</li>
        <li><strong>Live Visual Feedback:</strong> Inline <strong>Desktop Screenshot Viewer</strong>, <code>executed</code>/<code>rejected</code> command status polling, Quick Settings Tile, and Home Screen Widget.</li>
        <li><strong>QR + BLE Pairing:</strong> CameraX + pure ZXing scanner with 3-minute Supabase session claiming and BLE proximity scan credentials.</li>
      </ul>
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <h3>☁️ Supabase Cloud &amp; Emergency Exits</h3>
      <ul>
        <li><strong>Strict Row-Level Security:</strong> 7 PostgreSQL tables with <code>(select auth.uid())</code> isolation, append-only SHA-256 hash-chained audit ledger, and Phoenix Realtime WebSocket command relay.</li>
        <li><strong>Always-Active Safety Nets:</strong> Auto-expiring timers (<code>5m</code> block / <code>10m</code> alarm), global <code>Ctrl+Alt+Shift+U</code> hotkey, offline RFC 6238 TOTP, 10 single-use recovery codes, and Windows Safe Mode bypass.</li>
      </ul>
    </td>
    <td width="50%" valign="top">
      <h3>🚀 Signed OTA &amp; Modular Plugins</h3>
      <ul>
        <li><strong>39 Modular Plugins:</strong> Static AOT <code>ModuleRegistry</code> supporting <strong>35 active modules</strong> toggleable live from phone or PC + <strong>4 inert deferred hooks</strong>.</li>
        <li><strong>Ed25519 OTA Updates:</strong> Verified canonical JSON <code>manifest.json</code> supporting Android <code>PackageInstaller</code> APKs and atomic WebView2 UI hot-patch swaps with backup rollback.</li>
      </ul>
    </td>
  </tr>
</table>

---

## 🏗️ Architecture Overview

```mermaid
flowchart LR
    subgraph ANDROID["Android Companion App (Kotlin + Jetpack Compose)"]
        AUI["Guard PIN + Fingerprint Challenge"]
        AKEY["AndroidKeyStore AES-GCM + Ed25519"]
        AQR["CameraX + ZXing QR Scanner"]
        ATILE["Quick Settings Tile & Home Widget"]
    end

    subgraph SUPABASE["Supabase Cloud Backend"]
        SAUTH["GoTrue Auth JWT"]
        SDB["PostgreSQL + Strict RLS (7 Tables)"]
        SRT["Phoenix Realtime WebSocket"]
    end

    subgraph WIN0["Windows Session 0 (NT AUTHORITY\\SYSTEM)"]
        WSVC["DeadBolt.Service.exe (.NET 10 Native AOT)"]
        WWATCH["DeadBolt.Watchdog.exe (Mutual Heartbeat)"]
        WMODS["ModuleRegistry (35 Active + 4 Deferred Hooks)"]
        WLOG["DPAPI State + Hash-Chained audit.jsonl"]
    end

    subgraph WIN1["Windows Session 1 (Interactive Desktop)"]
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

## 🚀 Quick Start (PC + Phone)

1. **Install on Windows:** Download and run [`DeadBolt-0.4.6-x64.msi`](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/DeadBolt-0.4.6-x64.msi) *(choose **More info → Run anyway** if SmartScreen prompts for the self-signed test cert)*.
2. **Install on Android:** Install [`deadbolt-0.4.6.apk`](https://github.com/KalyanGanesh/deadbolt/releases/download/v0.4.6/deadbolt-0.4.6.apk).
3. **Unlock:** Enter default PIN `1234` on both apps, then update both PINs in **Settings** / **Pair PC**.
4. **Sign In & Pair:** Keep **DeadBolt Control Panel** open in the Windows tray → go to **Pairing** → sign into Supabase → click **Generate Live Pairing QR** → scan with Android's **Pair PC** tab.
5. **Test Remote Control:** Fire **Ping PC**, **Lock Screen**, **Screenshot** (views live inside Android), or fingerprint-gated **Loud Alarm**. Press **`Ctrl+Alt+Shift+U`** on Windows anytime for instant emergency override.

---

## 📚 Complete Blueprints & Documentation

| Document | Contents |
| :--- | :--- |
| [**Architecture & Blueprints**](docs/ARCHITECTURE.md) | System diagrams, Session-0/1 Windows IPC bridge, sequence diagrams (QR, Commands, OTA), Theme Studio |
| [**Security & Protocols**](docs/SECURITY_AND_PROTOCOLS.md) | Canonical Ed25519 command spec (`yyyy-MM-ddTHH:mm:ssZ`), `DPAPI` / `AndroidKeyStore`, Supabase RLS schema, Emergency Exit matrix |
| [**Module Catalog (39)**](docs/MODULES.md) | Complete specification of all 35 active + 4 deferred reserved hooks (`contracts/module-manifest.json`) |
| [**Build & Release Guide**](docs/BUILD_AND_RELEASE.md) | End-to-end build setup from scratch, branding automation, signing secrets, WiX MSI, CI & automated releases |
| [**Original Project Spec**](docs/PROJECT_SPEC.md) | Initial phased blueprint & design requirements |
| [**Changelog**](CHANGELOG.md) | Full build timeline & real-hardware engineering fixes (`v0.1.0` → `v0.4.6`) |
| [**Security Policy**](SECURITY.md) & [**Contributing**](CONTRIBUTING.md) | Vulnerability disclosure, PR guidelines & community standards |

---

<details>
<summary><strong>🛠️ Developer Commands & Repository Layout (Click to expand)</strong></summary>

### Local Validation & Build Commands

```powershell
# 1. Validate all 7 JSON Schemas, sample payloads & 39-module registry
node scripts/contracts/validate.mjs

# 2. Regenerate all branding icons (.ico, .bmp banners, adaptive mipmaps) from SVG
cd scripts/branding && npm install && npm run generate

# 3. Typecheck & build Windows Control Panel React UI
cd windows-ui/app && npm install && npx tsc --noEmit && npm run build

# 4. Run Windows Engine xUnit suite & compile x64 binaries (.NET 10)
dotnet test windows-engine/DeadBolt.sln -c Release

# 5. Build Android APK (Debug / Signed R8 Release)
cd android-app && .\gradlew.bat :app:assembleRelease --no-daemon
```

### Repository Structure

```text
deadbolt/
├── .github/            # CI + Unified Release workflows, Issue/PR templates & Dependabot
├── android-app/        # Kotlin + Jetpack Compose Material 3 companion APK
├── contracts/          # 7 Locked Draft 2020-12 JSON Schemas + module-manifest.json
├── docs/               # Architecture, security, build & module blueprints + docs/assets/
├── ota/                # Ed25519 release public key + canonical manifest verifier
├── scripts/            # SVG asset generator, AJV validator, OTA bundler & keygen scripts
├── supabase/           # PostgreSQL RLS migrations + module_catalog seed
├── windows-engine/     # .NET 10 Native AOT Solution (Service, Watchdog, CLI, Core, Modules, Tests, WiX MSI)
├── windows-ui/         # WebView2 Session-1 Tray Host + React 19 Tailwind v4 Control Panel
├── CHANGELOG.md
├── CODE_OF_CONDUCT.md
├── CONTRIBUTING.md
├── LICENSE             # MIT License
└── SECURITY.md
```

</details>

---

<div align="center">
  Licensed under the <a href="LICENSE"><strong>MIT License</strong></a> · Built with ❤️ by <a href="https://github.com/KalyanGanesh">KalyanGanesh</a>
</div>
