# DeadBolt Android App (`/android-app`)

**Stack:** Kotlin `2.1.0` + Jetpack Compose (Material 3) + CameraX + ZXing + Android Keystore + `net.i2p.crypto:eddsa`  
**Package ID:** `app.deadbolt.android` | **Min SDK:** `26` (Android 8.0) | **Target SDK:** `35` (`compileSdk 36`) | **Current Version:** `0.4.6` (`versionCode = 10`)

---

## Implemented Modules & Security Features

| File | Responsibility |
| :--- | :--- |
| `MainActivity.kt` | Root Material 3 Compose shell (`Home`, `Modules`, `Pair PC`), PIN/biometric gate, live command dispatch + 9.6s result polling, screenshot bitmap decoding |
| `crypto/KeystoreCrypto.kt` | Hardware-backed `AndroidKeyStore` AES-256-GCM encryption for resting Ed25519 seed and Supabase refresh token |
| `crypto/Ed25519Crypto.kt` | Cross-API (API 26+) Ed25519 keygen (raw 32-byte public key matching NSec), canonical payload signing, and OTA manifest signature verification |
| `auth/GuardPinManager.kt` | 4-digit Guard PIN (`1234` default) using `PBKDF2WithHmacSHA256` (120k iterations + salt) and exponential lockout backoff |
| `auth/BiometricAuthManager.kt` | Strict `BIOMETRIC_STRONG` fingerprint Keystore challenge (NO face unlock) gating high-risk toggles and `loud_alarm` Quick Action |
| `data/SupabaseClient.kt` | Zero-dependency HTTP client (`explicitNulls = false`) for Supabase Auth (`/auth/v1`), PostgREST device registration, module sync, QR `pairing_sessions` claiming, and canonical whole-second UTC (`yyyy-MM-ddTHH:mm:ssZ`) Ed25519 command dispatch |
| `data/DeadBoltRepository.kt` | Reads bundled `module-manifest.json`, manages paired PC credentials, pings online state, syncs module toggles |
| `ble/BleUnlockManager.kt` | Bluetooth LE scanner matching paired PC's `bleServiceUuid` for proximity offline unlock |
| `ota/OtaUpdateChecker.kt` | Fetches signed `manifest.json` from GitHub Releases, validates canonical JSON + Ed25519 signature, verifies APK SHA-256, and launches native `PackageInstaller` |
| `system/DeadBoltQuickTileService.kt` | Quick Settings tile firing signed `lock_message:show_message` directly over Supabase relay |
| `system/DeadBoltWidgetProvider.kt` | Home-screen widget with live **Ping PC** and signed **Quick Lock** buttons |
| `ui/screens/GuardPinScreen.kt` | Android-only 0–9 touch PIN keypad + fingerprint trigger |
| `ui/screens/DashboardScreen.kt` | PC online status, Ping/BLE actions, Quick Actions (`Lock Screen`, `Screenshot`, `Loud Alarm`, `Mute Audio`), inline **Captured Desktop Screenshot** viewer |
| `ui/screens/ModulesScreen.kt` | Live toggle grid for all 39 modules (enforces always-active foundation protections and inert deferred hooks) |
| `ui/screens/PairingScreen.kt` | Supabase sign-in/up/out, CameraX + ZXing QR pairing scanner, signed OTA update checker & installer, Guard PIN changer |

---

## Building Locally

Requires **JDK 17** and **Android SDK 36** (`android-app/local.properties` pointing to your SDK):

```powershell
cd android-app

# Debug build
.\gradlew.bat :app:assembleDebug --no-daemon

# Signed R8-minified release APK (~2.3 MB)
# Reads ../.local-keys/deadbolt-dev.jks + ../.local-keys/dev-secrets.env or CI env vars
$env:SUPABASE_URL = "https://<ref>.supabase.co"
$env:SUPABASE_PUBLISHABLE_KEY = "sb_publishable_..."
.\gradlew.bat :app:assembleRelease --no-daemon
```

Adaptive launcher icon assets (`mipmap-*`) are generated from SVG via:

```powershell
cd scripts/branding
npm install
npm run generate
```
