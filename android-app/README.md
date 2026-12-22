# DeadBolt Android App (`/android-app`)

**Owner:** `@android-app`  
**Status:** Phase 0 placeholder — full Kotlin + Jetpack Compose (Material 3) build starts in **Phase 2**.

## Pre-generated Branding Assets

Adaptive icon layers are automatically generated into `app/src/main/res/mipmap-*` by running:

```powershell
cd scripts/branding
npm run generate
```

## Planned Phase 2 Scope

- Kotlin + Jetpack Compose (Material 3), dark theme, spring/physics animations
- Android Keystore fingerprint-signed challenge (high-risk actions) + 4-digit Guard PIN (no face recognition)
- QR scanner for PC pairing (`contracts/pairing-qr.schema.json`) + encrypted key exchange
- BLE offline unlock credential storage
- Live module registry reader + ON/OFF switches synced via Supabase Realtime
- Panic/Quick-Action widgets & Quick Settings tile
- Native `PackageInstaller` OTA `.apk` updater verified via `contracts/ota-manifest.schema.json`
