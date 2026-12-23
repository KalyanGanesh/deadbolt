> **Historical Design Brief:** This document is the original project specification. During Review Gate 1, the default Windows Control Panel theme was finalized as **Frost Glass** with **Left Sidebar** navigation.

# PROJECT: DeadBolt (Cross-Platform PC Security & Remote Control Suite)

Build **DeadBolt**, a commercial-grade Windows + Android security and remote-control application hosted in a **public GitHub repository** (`deadbolt`) with **Supabase** as the backend.

---

## 1. CORE ARCHITECTURE & TECH STACK (STRICT)
- **Windows Background Engine (`/windows-engine`)**: **C# (.NET 10 Native AOT)**.
  - Runs as a silent, headless Windows Service + dual-process Watchdog (auto-starts on boot, low CPU/RAM, zero UI).
  - Tamper protection: cannot be stopped or uninstalled normally; requires a special CLI command + admin password/recovery code.
  - Local IPC via **Windows Named Pipes** (ACL-secured) to communicate with the Control Panel UI.
  - Modular Plugin Architecture: every PC feature is a self-contained C# module implementing `IAppModule` so any feature can be toggled ON/OFF from Android or cleanly removed without breaking the core.
- **Windows Control Panel UI (`/windows-ui`)**: **React + TypeScript + Vite + Tailwind CSS v4** hosted inside a lightweight **C# WebView2** shell.
  - Pure dashboard and settings UI; can be opened/closed anytime without stopping background services.
  - Protected by a **4-digit App PIN** (resettable via Supabase email link).
  - Open-source UI ecosystem: initialize `shadcn/ui` (`pnpm dlx shadcn@latest init`), add **`8bitcn/ui`** (`@8bitcn` registry + `@8bitcn/agent-guide`), **Motion Primitives**, **Animate UI**, **Lucide/Phosphor Icons**, and **shadcn/ui Charts (Recharts)**.
- **Android App (`/android-app`)**: **Kotlin + Jetpack Compose (Material 3)**.
  - Single signed `.apk`, Material 3 spring/physics animations, dark theme, Panic/Quick-Action widgets, Quick Settings tile.
  - Unlock: Android Keystore **fingerprint-signed challenge** for high-risk actions, **4-digit Guard PIN** for everyday access. (NO face recognition.)
  - Reads the module registry from Supabase and renders live **ON/OFF switches** to control which modules are active on the PC.
- **Backend & OTA (`/supabase`, `/contracts`, `/ota`)**:
  - **Supabase**: Email/password registration with email confirmation, primary trusted device verification, password/PIN reset links, PostgreSQL (devices, module states, audit logs), and Realtime command relay.
  - **Public GitHub Releases OTA**: Signed `manifest.json` with SHA-256 checksums.
    - Major updates: Windows **`.msi`** (built via WiX Toolset, silent upgrade) and Android **`.apk`** (native `PackageInstaller`).
    - Minor UI/theme hot-patches: signed `.zip` bundle for the WebView2 UI that hot-swaps on next launch without reinstalling the MSI.

---

## 2. MULTI-AGENT OWNERSHIP (`/swarm` RULES)
Never allow two agents to edit the same folder. Always lock `/contracts` first.
- `@infra`: Owns `/contracts`, `/supabase`, `/ota`, `.github/workflows`.
- `@windows-core`: Owns `/windows-engine` (C# Native AOT service, watchdog, IPC, WiX `.msi` packaging).
- `@windows-ui`: Owns `/windows-ui` (WebView2 host + React/`shadcn/ui` animated Control Panel + Theme Engine).
- `@android-app`: Owns `/android-app` (Kotlin Material 3 app, QR scanner, BLE offline unlock, Gradle `.apk` build).
- `@verifier`: Runs builds, tests, `/browser` visual checks, and validates every Review Gate.

---

## 3. AUTOMATED BRANDING, LOGO & SIGNING
Do not wait for manual assets. Automate all of the following via scripts:
1. Design a clean, minimalist **SVG vector logo** for **DeadBolt** plus monochrome tray icons (online, offline, locked).
2. Auto-generate Windows `.ico`, MSI installer banners, and Android Adaptive Icons (`mipmap`) from the SVG.
3. Generate local dev signing keys (Android `.jks` keystore and Windows test code-signing cert) with clear instructions for replacing them in GitHub Actions Secrets for production releases.

---

## 4. UI SYSTEM DESIGN & LIVE THEME REVIEW WORKFLOW (CRITICAL)
- **NO STATIC IMAGES:** Never generate static mockup images to show UI designs or themes.
- **RESEARCH & BUILD LIVE PRESETS:** Research open-source design systems, fonts, and component styles, then build a **Live Theme & Layout Studio** directly inside the running Windows Control Panel (previewable via `/browser`).
- **4 REQUIRED LIVE THEME PRESETS (NO RED GLOW):**
  1. **Frost Glass**: Frosted glass, ultra-fluid physics-based panel transitions (`Motion Primitives` + `Animate UI`), rounded cards, clean typography (*Inter* / *Plus Jakarta Sans*).
  2. **Retro / Pixelated**: Authentic 8-bit/16-bit aesthetic using **`8bitcn/ui`** components and *Press Start 2P* / *Silkscreen* pixel fonts.
  3. **ASCII / Classic Terminal**: Sharp ASCII box borders, classic monochrome technical palette (phosphor green / amber options), and *JetBrains Mono* / *VT323*.
  4. **Maglev Clean**: Sleek, fast, utilitarian layout inspired by modern open-source downloadersâ€”compact status bars, crisp cards, zero clutter.
- **LIVE THEME COMPARISON & CUSTOMIZATION:**
  - Include a live **Theme & Layout Comparison View** with interactive **shadcn/ui Charts** (e.g., live simulated CPU/RAM/network graphs and audit log tables) styled in each theme so the user can see how real data, animations, and charts look in every preset.
  - Allow live customization of navigation layout (sidebar vs. bottom dock), card density, animation speed, and font pairings.
  - **Mandatory Review Prompt:** At the end of Phase 1, launch the app in `/browser`, present the 4 live themes, and **ask the user which theme/layout is better and what changes they want** before locking the default and moving to Phase 2.

---

## 5. AUTH, PAIRING & FEATURE SCOPE
- **Auth & Pairing**:
  1. Register/login with Email + Password via Supabase (confirm email).
  2. Confirm Android phone as Primary Trusted Device.
  3. Windows displays a short-lived **QR Code** containing its device ID, public key, and Bluetooth LE MAC/UUID.
  4. Android scans the QR code to complete encrypted key exchange and automatically save BLE credentials for offline unlock.
- **In Scope (Build Phased as `IAppModule` Plugins)**:
  - *Foundation*: Boot auto-start, watchdog, tamper protection, encrypted signed commands, full audit log, tray icon.
  - *Core*: Webcam capture (photo/burst/clip + wrong-password capture), screenshots, keyboard/mouse block (with safety timer + emergency hotkey), loud alarm (forces volume up), mute/unmute & volume control, ongoing location (Wi-Fi + IP fallback), remote lock-screen message.
  - *Extra Security*: Intruder alert with photo, boot/wake/lid alerts, phone-approval login, USB control & alerts, charger-unplug alert, geofence/offline alerts, short video/audio clips, remote wipe (double-confirm), time-based access, audit log viewer.
  - *Rich Extras*: Remote power control (shutdown/restart/sleep/hibernate), live screen/webcam view, file transfer, system monitor, remote trackpad/keyboard, media control, clipboard sync, notification mirroring, open apps/websites, encrypted auto backup, screen-time/focus, routines, daily/weekly reports, voice commands.
  - *Emergency Exit (Always Active)*: Safety timers, emergency hotkey, BLE offline unlock, offline TOTP, printed recovery codes, admin passphrase with growing delay, Safe Mode fallback.
- **Deferred (Do NOT build yet; reserve clean hooks only)**: Panic Mode, App Blocking / App Visibility Manager, Folder Protection (vault/honeypot), Auto-lock Rules.

---

## 6. PHASED EXECUTION & REVIEW GATES
Stop and ask for user review at the end of EVERY phase before proceeding:
- **Phase 0 (Repo, Contracts & Branding)**: Scaffold monorepo, Supabase schema/auth, `/contracts` JSON schemas, SVG logo + icon generator, and GitHub Actions for `.msi` / `.apk` / UI hot-patch releases.
- **Phase 1 (Windows Core + Live Theme Studio)**: Build C# Native AOT service + watchdog + Named Pipes IPC, and the React/`shadcn/ui` Control Panel with the 4 live themes, live charts, and 4-digit PIN lock. **â†’ REVIEW GATE 1: User tests live themes in `/browser`, picks favorite, requests tweaks.**
- **Phase 2 (Android App & QR+BLE Pairing)**: Build Kotlin Material 3 app, QR scanner, BLE key handoff, biometrics + Guard PIN, and live Phone-to-PC status ping + module ON/OFF toggles. **â†’ REVIEW GATE 2.**
- **Phase 3 (Core Modules)**: Implement Core `IAppModule` plugins + Emergency Exit safeguards. **â†’ REVIEW GATE 3: User tests every toggle from Android.**
- **Phase 4 (Extra Security, Rich Extras & OTA Packaging)**: Implement remaining modules, test signed `.msi`, `.apk`, and UI hot-patch OTA flow via GitHub Releases. **â†’ FINAL REVIEW.**

Start now by generating the detailed **Phase 0 & Phase 1 implementation plan**.