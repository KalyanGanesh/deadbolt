# Build, Setup & GitHub Release Blueprint

Complete step-by-step instructions to reproduce every layer of DeadBolt from a fresh clone—including branding generation, Supabase provisioning, cryptographic keys, local builds, and automated GitHub Releases.

---

## 1. Prerequisites

| Toolchain | Version Used | Required For |
| :--- | :--- | :--- |
| **Node.js** | `22.x` (tested on `v22` CI & `v26` local) | Contract validation, SVG asset generator, React Control Panel UI, OTA manifest signer |
| **.NET SDK** | `.NET 10 SDK` + **VS Build Tools (`VCTools` C++)** | Compiling Native AOT Windows Engine & running xUnit tests (runs automatically on CI `windows-latest`) |
| **WiX Toolset** | `v5.0.2` + `WixToolset.UI.wixext/5.0.2` | Packaging `DeadBolt-<ver>-x64.msi` |
| **OpenJDK** | `17` (Temurin) | Compiling the Android Gradle project |
| **Android SDK** | Platform `36` (`compileSdk 36`, `targetSdk 35`, `minSdk 26`) | Building `app-debug.apk` and R8 release APK |
| **OpenSSL** | Any modern 3.x (e.g. Git/MSYS2 OpenSSL) | Generating dev certs & Ed25519 keypairs (`generate-dev-keys.ps1`) |

---

## 2. Step-by-Step Local Setup From Scratch

### Step A — Generate Brand Assets & Validate Schemas

```powershell
# 1. Generate .ico tray icons, 24-bit MSI banners, web icons & Android mipmap-* adaptive icons
cd scripts/branding
npm install
npm run generate

# 2. Validate all 7 JSON Schemas, 39-module manifest, and protocol samples
cd ../contracts
npm install
npm run validate
```

### Step B — Generate Local Signing Keys (Gitignored `.local-keys/`)

```powershell
powershell -ExecutionPolicy Bypass -File scripts/signing/generate-dev-keys.ps1
```

Creates gitignored dev credentials in `.local-keys/`:
- `deadbolt-dev.jks` (Android keystore)
- `deadbolt-win-dev.pfx` / `.cer` / `.key` (Self-signed test Authenticode cert)
- `ota-ed25519-dev-private.pem` / `ota-ed25519-dev-public.pem`
- `dev-secrets.env`

*(For your production OTA release channel, generate a separate production keypair offline with `openssl genpkey -algorithm ED25519 -out ota-prod-private.pem`, extract its SPKI public key into `ota/public-keys/ota-release.pub.pem`, and verify the hardcoded SPKI constant matches in `OtaUpdateService.cs` and `OtaUpdateChecker.kt`.)*

---

## 3. Supabase Cloud Setup

1. Create a Supabase project (we use `ap-south-1`).
2. Apply migrations in order:
   - `supabase/migrations/20261222190000_initial_schema.sql`
   - `supabase/migrations/20261222204000_add_missing_fk_indexes.sql`
3. Run `supabase/seed.sql` to populate all 39 modules in `public.module_catalog`.
4. Copy `.env.example` → `.env.local` (gitignored) with your `SUPABASE_URL` and **Publishable Key** (`sb_publishable_...` — **never** use or ship `service_role`).
5. *(Recommended for production)* Configure custom SMTP and Auth redirect URLs in **Supabase Dashboard → Authentication**.

---

## 4. Building Individual Components Locally

### Windows Control Panel UI (React + Vite)
```powershell
cd windows-ui/app
npm install
npx tsc --noEmit
npm run build
# Preview UI locally in browser at http://127.0.0.1:5173
npm run dev
```

### Android APK (Debug & Signed R8 Release)
Ensure `android-app/local.properties` points to your Android SDK (`sdk.dir=...`).

```powershell
cd android-app
# Compile & check Kotlin sources
.\gradlew.bat :app:compileDebugKotlin --no-daemon

# Build signed, R8-minified APK (~2.3 MB)
$env:SUPABASE_URL = "https://<ref>.supabase.co"
$env:SUPABASE_PUBLISHABLE_KEY = "sb_publishable_..."
.\gradlew.bat :app:assembleRelease --no-daemon
# Output: android-app/app/build/outputs/apk/release/app-release.apk
```

### Windows Engine & WiX v5 MSI
Requires `.NET 10 SDK` + C++ Build Tools + WiX `5.0.2`:

```powershell
dotnet test windows-engine/DeadBolt.sln -c Release
dotnet publish windows-engine/src/DeadBolt.Service/DeadBolt.Service.csproj -c Release -r win-x64 /p:PublishAot=true
dotnet publish windows-engine/src/DeadBolt.Watchdog/DeadBolt.Watchdog.csproj -c Release -r win-x64 /p:PublishAot=true
dotnet publish windows-engine/src/DeadBolt.Cli/DeadBolt.Cli.csproj -c Release -r win-x64 /p:PublishAot=true
dotnet publish windows-ui/host/DeadBolt.Panel.csproj -c Release -r win-x64 /p:PublishReadyToRun=true

wix extension add -g WixToolset.UI.wixext/5.0.2
wix build windows-engine/src/DeadBolt.Installer/Package.wxs `
  -b windows-engine/src/DeadBolt.Installer `
  -d Version=0.4.6 `
  -d PanelDir="windows-ui/host/bin/Release/net10.0-windows/win-x64/publish" `
  -d WwwRootDir="windows-ui/app/dist" `
  -ext WixToolset.UI.wixext `
  -o DeadBolt-0.4.6-x64.msi
```

---

## 5. GitHub Actions CI & Unified Releases (`vX.Y.Z`)

### Configured Repository Secrets
Set all 9 secrets under **GitHub Repo → Settings → Secrets and variables → Actions** (see [scripts/signing/SIGNING_SECRETS.md](../scripts/signing/SIGNING_SECRETS.md)):
- `ANDROID_KEYSTORE_B64`, `ANDROID_KEY_ALIAS`, `ANDROID_STORE_PASS`, `ANDROID_KEY_PASS`
- `WIN_CERT_PFX_B64`, `WIN_CERT_PASS` *(use an EV/OV cert or Azure Trusted Signing to avoid Windows SmartScreen prompts)*
- `OTA_ED25519_PRIVATE_KEY_B64`
- `SUPABASE_URL`, `SUPABASE_PUBLISHABLE_KEY`

### Automated Workflows (`.github/workflows/`)
- **`ci.yml`** (every push/PR to `main`): validates schemas + regenerates branding + typechecks/builds Windows UI + runs `dotnet test` + compiles `Service`, `Watchdog`, `Cli`, and `Panel`.
- **`release-all.yml`** (triggered on `v[0-9]*` tags or manual `workflow_dispatch`):
  1. `windows-msi` (`windows-latest`): publishes `.NET 10 Native AOT` binaries + `DeadBolt.Panel.exe`, builds WiX v5 MSI, signs with `signtool.exe`.
  2. `ui-patch` (`ubuntu-latest`): builds & zips `deadbolt-ui-<ver>.zip`.
  3. `android-apk` (`ubuntu-latest`): builds signed R8 `deadbolt-<ver>.apk`.
  4. `publish-release` (`ubuntu-latest`): computes `SHA256SUMS.txt`, signs canonical `manifest.json` with `OTA_ED25519_PRIVATE_KEY_B64`, self-verifies against `ota/public-keys/ota-release.pub.pem`, and publishes all 5 assets to GitHub Releases.

### Cutting a New Release

```powershell
# 1. Bump version in:
#    - android-app/app/build.gradle.kts (versionCode + versionName)
#    - windows-engine/src/DeadBolt.Service/DeadBoltWorker.cs (EngineVersion)
#    - windows-ui/app/src/lib/ipcClient.ts (engineVersion + uiVersion)
# 2. Commit & push to main (verify CI 4/4 green)
git push origin main
# 3. Tag and push to trigger Unified Release
git tag v0.4.7
git push origin v0.4.7
```
