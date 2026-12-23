# DeadBolt Windows Engine (`/windows-engine`)

**Stack:** C# (`.NET 10 Native AOT`) + Win32 P/Invoke (`[LibraryImport]` / COM vtables) + WiX Toolset v5  
**Current Version:** `0.4.6`

---

## Solution Structure

| Project | Output | Notes |
| :--- | :--- | :--- |
| `DeadBolt.Contracts` | Class Library | 100% source-generated `System.Text.Json` DTOs (`DeadBoltJsonContext`, zero reflection) |
| `DeadBolt.PluginSdk` | Class Library | `IAppModule` interface, `AppModuleBase`, and reserved inert `IDeferredModuleHook` stubs |
| `DeadBolt.Core` | Class Library | `IpcFraming` (ACL-hardened Named Pipes), `CommandVerifier` (Ed25519 + persistent nonces), `SupabaseRelayClient` (Auth + Phoenix Realtime WebSocket), `OtaUpdateService` (Ed25519 manifest check + atomic UI swap), `AuditLogStore` (SHA-256 hash chain), `PinAuthService` (DPAPI + PBKDF2-SHA256), `EmergencyExitCoordinator` (TOTP + recovery codes + BLE HMAC + Safe Mode), `SystemTelemetrySampler`, `ModuleRegistry` |
| `DeadBolt.Modules.Core` | Plugin Library | `EmergencyExitModule` (`Ctrl+Alt+Shift+U` `RegisterHotKey`), `ScreenshotsModule` (GDI `BitBlt` + `GetDIBits`), `WebcamCaptureModule` (`avicap32.dll` + DirectShow registry), `InputBlockModule` (`BlockInput` + 5m timer), `AudioControlModule` (raw COM vtable WASAPI), `LoudAlarmModule` (siren + forced 100% vol + 10m timer), `LocationTrackingModule` (Wi-Fi BSSID + HTTPS IP geo), `LockMessageModule` (`HKLM` legal notice) |
| `DeadBolt.Modules.Extras` | Plugin Library | 9 Extra Security modules (Security Log `4625` monitor, `USBSTOR` registry policy, AC power monitor, double-confirmed `RemoteWipeModule`, etc.) + 14 Rich Extras modules (`RemotePower`, `SystemMonitor`, `MediaControl`, `RemoteInput`, `FileTransfer`, `EncryptedBackup`, allowlisted `RemoteLaunch`, etc.) |
| `DeadBolt.Service` | Native AOT Exe | `DeadBolt.Service.exe` (`LocalSystem` Windows Service via `AddWindowsService()`, `ServiceDaclHelper` SDDL hardening, Session-0 ↔ Session-1 desktop action bridge) |
| `DeadBolt.Watchdog` | Native AOT Exe | `DeadBolt.Watchdog.exe` (mutual heartbeat over `\\.\pipe\DeadBolt.Watchdog.v1` + auto-restart when no `maintenance.flag` exists) |
| `DeadBolt.Cli` | Native AOT Exe | `deadbolt.exe` tamper-protected admin CLI |
| `DeadBolt.Installer` | WiX v5 MSI | `Package.wxs` producing signed `DeadBolt-<ver>-x64.msi` (bundles engine `.exe`s, `libsodium.dll`, `DeadBolt.Panel.exe`, `wwwroot/`, and Start Menu shortcut) |
| `DeadBolt.Tests` | xUnit | Unit tests covering IPC framing, hash-chained audit logs, PIN lockout backoff, Ed25519 verification (`Z` vs `+00:00` normalization & replay), persistent nonces & emergency state, Safe Mode bypass, WASAPI/GDI/webcam/telemetry hooks, and OTA canonical Ed25519 manifest checks |

---

## Local Build & Test

Requires **`.NET 10 SDK`** + **Visual Studio Build Tools C++ (`VCTools`)** on Windows x64 (CI runs cleanly on GitHub `windows-latest`):

```powershell
# Run full unit tests
dotnet test windows-engine/DeadBolt.sln -c Release

# Build all Windows binaries
dotnet build windows-engine/src/DeadBolt.Service/DeadBolt.Service.csproj -c Release -r win-x64
dotnet build windows-engine/src/DeadBolt.Watchdog/DeadBolt.Watchdog.csproj -c Release -r win-x64
dotnet build windows-engine/src/DeadBolt.Cli/DeadBolt.Cli.csproj -c Release -r win-x64
dotnet build windows-ui/host/DeadBolt.Panel.csproj -c Release -r win-x64

# Publish Native AOT & build MSI (requires WiX Toolset v5.0.2)
dotnet publish windows-engine/src/DeadBolt.Service/DeadBolt.Service.csproj -c Release -r win-x64 /p:PublishAot=true
wix build windows-engine/src/DeadBolt.Installer/Package.wxs -b windows-engine/src/DeadBolt.Installer -ext WixToolset.UI.wixext -o DeadBolt-x64.msi
```

> **Note:** `DeadBolt.Service.exe` dynamically loads `libsodium.dll` (via `NSec.Cryptography`). Any custom packaging MUST include `libsodium.dll` alongside `DeadBolt.Service.exe`.
