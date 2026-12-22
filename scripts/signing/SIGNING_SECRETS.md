# DeadBolt Signing Keys & GitHub Actions Secrets Guide

> **Never commit `.jks`, `.pfx`, `.key`, private `.pem` files, or `.local-keys/` to Git.**

## 1. Local Development Keys

Generate isolated local dev keys using:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/signing/generate-dev-keys.ps1
```

Outputs (inside gitignored `.local-keys/`):
- `deadbolt-dev.jks` — Android debug/dev release keystore (`alias: deadbolt-dev`)
- `deadbolt-win-dev.pfx` / `.cer` — Self-signed Windows test code-signing cert (NOT trusted by SmartScreen; dev/local install testing only)
- `ota-ed25519-dev-private.pem` / `ota-ed25519-dev-public.pem` — Ed25519 keypair for signing `ota/manifest.json` and UI hot-patch `.zip` bundles
- `dev-secrets.env` — Randomly generated local passwords for the dev keys above

> **Optional local Windows trust (testing only):** Do not import test certs into `TrustedPublisher` on production machines.

---

## 2. Production Secrets in GitHub Actions

Before cutting a public release on `deadbolt`, configure the following **Repository Secrets** (`Settings → Secrets and variables → Actions`):

| Secret Name | Value | Used By |
| :--- | :--- | :--- |
| `ANDROID_KEYSTORE_B64` | Base64 of production `.jks` keystore | `release-android.yml` |
| `ANDROID_KEY_ALIAS` | Key alias inside `.jks` | `release-android.yml` |
| `ANDROID_STORE_PASS` | Keystore password | `release-android.yml` |
| `ANDROID_KEY_PASS` | Key password | `release-android.yml` |
| `WIN_CERT_PFX_B64` | Base64 of EV/OV Windows code-signing `.pfx` (or Azure Trusted Signing config) | `release-windows.yml` |
| `WIN_CERT_PASS` | Password for `.pfx` | `release-windows.yml` |
| `OTA_ED25519_PRIVATE_KEY_B64` | Base64 of production Ed25519 PKCS#8 private `.pem` | `release-windows.yml`, `release-ui-patch.yml`, `release-android.yml` |
| `SUPABASE_URL` | Hosted Supabase project URL (`https://<ref>.supabase.co`) | All release builds |
| `SUPABASE_PUBLISHABLE_KEY` | Supabase **publishable** (public client) key — never `service_role`! | All release builds |

### Encoding a File to Base64 (PowerShell)

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("path\to\secret-file")) | Set-Clipboard
```

## 3. Rotating the OTA Ed25519 Key

1. Generate a fresh production Ed25519 keypair offline:
   ```powershell
   openssl genpkey -algorithm ED25519 -out ota-prod-private.pem
   openssl pkey -in ota-prod-private.pem -pubout -out ota-prod-public.pem
   ```
2. Update `ota/public-keys/ota-release.pub.pem` (public key only!) and ship a signed minor release trusting **both** old and new keys during the transition window.
3. Replace `OTA_ED25519_PRIVATE_KEY_B64` in GitHub Actions Secrets and securely archive/destroy the old private key.
