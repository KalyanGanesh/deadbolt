# DeadBolt OTA Manifest & Verification (`/ota`)

**Owner:** `@infra`

Public GitHub Releases serve three signed artifact types listed in `manifest.json` (conforms to `contracts/ota-manifest.schema.json`):

1. **`windows_msi`**: Major Windows installer built with WiX v5 (silent upgrade).
2. **`windows_ui_patch`**: Minor signed `.zip` bundle for the WebView2 React UI (`%ProgramData%\DeadBolt\ui-active\`), swapped on next Control Panel launch without reinstalling the MSI.
3. **`android_apk`**: Signed Android `.apk` installed via native `PackageInstaller`.

## Verify a Manifest Locally

```powershell
# Using Ed25519 public key (PEM)
node ota/verify-manifest.mjs ota/manifest.json .local-keys/ota-ed25519-dev-public.pem

# Optional: also verify a downloaded artifact's SHA-256
node ota/verify-manifest.mjs ota/manifest.json ota/public-keys/ota-release.pub.pem --artifact windows_ui_patch ./deadbolt-ui-0.1.0.zip
```
