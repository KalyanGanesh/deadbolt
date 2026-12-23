# DeadBolt Changelog

All notable engineering milestones, releases, and real-device fixes from project inception to the current release.

---

## [v0.4.6] — 2026-12-23
### Added
- **Session-1 Desktop Action Bridge (`DeadBolt.Service` ↔ `DeadBolt.Panel`):** Routes interactive desktop actions (`desktop_lock_now` and `desktop_capture_screen`) over the local Named Pipe (`\\.\pipe\DeadBolt.Ipc.v1`) so remote **Lock Screen** triggers an immediate `LockWorkStation()` in Session 1 alongside updating the `HKLM` lock-screen banner, and **Screenshot** captures the real Session-1 desktop as a scaled JPEG (`<= 1024px`, quality 60).
- **In-App Android Screenshot Viewer:** `SupabaseClient.fetchCommandStatus` decodes `result_payload.data.dataBase64` (`CommandStatusResult`) and renders the captured PC desktop screenshot directly inside `DashboardScreen` with a dismiss button.

---

## [v0.4.5] — 2026-12-23
### Fixed
- **Ed25519 Cross-Platform Signature Verification (`timestamptz` normalization):** Postgres stores `issued_at`/`expires_at` in `timestamptz` and returns `+00:00` with trimmed trailing zeros instead of `Z`, causing canonical payload mismatches between Android and Windows. Both `CommandVerifier.BuildCanonicalPayload` (`DeadBolt.Core`) and `SupabaseClient.enqueueSignedCommand` (`android-app`) now normalize timestamps to whole-second canonical UTC (`yyyy-MM-ddTHH:mm:ssZ`) and canonical sorted JSON payloads.
- Added regression unit test covering `+00:00` vs `Z` timestamp verification in `DeadBoltCoreTests`.

---

## [v0.4.4] — 2026-12-23
### Fixed
- **Android Device Registration (`23502` Not-Null Violation):** Configured `explicitNulls = false` on `kotlinx.serialization.json.Json` in `SupabaseClient.kt` so null optional fields (especially `id = null` on first `POST /rest/v1/devices`) are omitted and Postgres `DEFAULT gen_random_uuid()` generates the UUID cleanly.

---

## [v0.4.3] — 2026-12-23
### Fixed
- **Named Pipe IPC `CurrentUserOnly` ACL Conflict (`supabase_sign_in` timeout):** `IpcFraming.CreateServerPipe` previously combined `PipeOptions.CurrentUserOnly` (which requires the pipe client to run as `LocalSystem` and throws `ArgumentException` when paired with custom `PipeSecurity`) with a `PipeSecurity` ACL. Switched to explicit `LocalSystemSid`, `BuiltinAdministratorsSid`, and `InteractiveSid` allow rules (with `NetworkSid` and `AnonymousSid` explicitly denied).
- **Non-blocking WebView2 IPC Error Propagation:** `TrayAppContext.ForwardToPipeAsync` now reads frames until the matching `response` arrives (forwarding interleaved events) and returns structured `IpcResponse.Failure` errors on exceptions instead of silently swallowing them.

---

## [v0.4.2] — 2026-12-23
### Changed
- Unified maintenance version bump across Windows Engine, WebView2 UI bundle, and Android APK (`versionCode = 6`, `0.4.2`).

---

## [v0.4.1] — 2026-12-23
### Fixed
- **Windows MSI Installer Hang at "Starting services":** Windows Event Log revealed `DeadBolt.Service.exe` threw `DllNotFoundException: Unable to load DLL 'libsodium'` because `Package.wxs` did not bundle `libsodium.dll` from the publish output, and `ExecuteAsync` performed synchronous startup work before yielding to SCM.
- Bundled `libsodium.dll` in `DeadBolt.Installer/Package.wxs` and added `await Task.Yield()` at the top of `DeadBoltWorker.ExecuteAsync`.

---

## [v0.4.0] — 2026-12-23
### Added
- **Security State Persistence:** `EmergencyExitCoordinator` (TOTP secret, BLE shared secret, admin passphrase hash, 10 recovery codes via DPAPI) and `CommandVerifier` replay nonces (`nonces.json`) now persist across service restarts.
- **Live QR Code Pairing & Session Claiming:** `SupabaseRelayClient.CreatePairingQrAsync` creates 3-minute `public.pairing_sessions` rows, `PairingPage.tsx` renders scannable QR codes via `qrcode`, and Android claims scanned sessions in Supabase.
- **Live Panel IPC Wiring:** Connected `SettingsPage.tsx` (`pin_change`) and `App.tsx` (`set_module_state`) to `callHostIpc`.
- **Real Windows Telemetry & Extras OS Hooks:** Added `SystemTelemetrySampler` (`GetSystemTimes`, `GlobalMemoryStatusEx`, `NetworkInterface`, `GetSystemPowerStatus`), Win32 `USBSTOR` policy & Security Log `4625` queries in `ExtraSecurityModules`, and `ExitWindowsEx`/`SetSuspendState`, `keybd_event`, `mouse_event`, `Process`, and AES-SHA256 zip backup in `RichExtrasModules`.
- **Android Hardware Keystore Hardening & Live Controls:** Added `KeystoreCrypto` (`AndroidKeyStore` AES-256-GCM) protecting the Ed25519 seed and Supabase refresh token, biometric-gated `loud_alarm`, command status polling, in-app Guard PIN change, and live Ed25519 Tile & Widget actions.
- **Full CI Solution Verification:** Expanded `.github/workflows/ci.yml` to compile all 4 Windows binaries (`DeadBolt.Service`, `DeadBolt.Watchdog`, `DeadBolt.Cli`, `DeadBolt.Panel`).

---

## [v0.3.0] — 2026-12-23
### Added
- **Cross-API Ed25519 on Android (API 26–36):** Integrated pure-Java `net.i2p.crypto:eddsa:0.3.0` (`Ed25519Crypto.kt`), enabling cryptographic manifest verification on API 26–32 as well as 33+, plus live Ed25519-signed Quick Action dispatch from `DashboardScreen`.
- **Windows Webcam & Service DACL:** Implemented DirectShow registry enumeration + `avicap32.dll` frame capture in `WebcamCaptureModule`, and `SetServiceObjectSecurity` SDDL tamper hardening in `ServiceDaclHelper.cs`.

---

## [v0.2.0] — 2026-12-23
### Added
- **Signed OTA Updater:** Added `OtaUpdateService.cs` (Ed25519 canonical JSON verification, SHA-256 check, atomic UI hot-patch swap with backup rollback) and upgraded `OtaUpdateChecker.kt` for Android `PackageInstaller`.
- **Cloud Auth & Update UIs:** Added Supabase Cloud Relay sign-in/up/out and OTA update check controls in both `PairingPage.tsx`/`SettingsPage.tsx` (Windows) and `PairingScreen.kt` (Android).

---

## [v0.1.0] — 2026-12-22 → 2026-12-23
### Added (Phases 0–4 Foundation & Initial Unified Release)
- **Phase 0 (Contracts, Supabase, Branding & CI):** Locked 7 Draft 2020-12 JSON Schemas + 39-module `module-manifest.json`; deployed Supabase schema + RLS + Realtime + FK indexes; built SVG → `.ico`/`.bmp`/adaptive icon pipeline; generated release Ed25519 OTA keys; configured 9 encrypted GitHub Actions secrets.
- **Phase 1 (Windows Engine + WebView2 Control Panel):** Built `.NET 10 Native AOT` Service, Watchdog, CLI, WiX v5 MSI, and React 19 Control Panel with 4 live themes (`Frost Glass` default, `Retro / Pixelated`, `ASCII / Terminal`, `Maglev Clean`), `Left Sidebar` default, keyboard-only 4-digit PIN (`1234`), zero `"Telegram"` text, and zero red glow.
- **Phase 2 (Android Companion App):** Built Material 3 Compose APK with Android-only 0–9 touch PIN pad, `BIOMETRIC_STRONG` fingerprint challenge (no face recognition), CameraX + ZXing QR scanner, BLE scan, Quick Settings tile, and home widget.
- **Phase 3 (Core Modules & Emergency Exit):** Implemented 8 core/emergency plugins (`ScreenshotsModule`, `AudioControlModule` via WASAPI COM vtables, `LoudAlarmModule` siren + safety timer, `InputBlockModule` with Safe Mode bypass, `LockMessageModule`, `LocationTrackingModule`, `WebcamCaptureModule`, `EmergencyExitCoordinator` with `Ctrl+Alt+Shift+U`, offline RFC 6238 TOTP, and 10 recovery codes).
- **Phase 4 (Extras, Supabase Relay & Releases):** Registered all Extra Security (9) and Rich Extras (14) modules (keeping 4 deferred hooks inert), wired `SupabaseRelayClient` & `SupabaseClient.kt`, and published first Unified Release (`DeadBolt-0.1.0-x64.msi`, `deadbolt-0.1.0.apk`, `deadbolt-ui-0.1.0.zip`, `manifest.json`, `SHA256SUMS.txt`).
