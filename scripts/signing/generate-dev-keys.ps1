param(
    [switch]$Force,
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"

$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $RepoRoot ".local-keys"
}

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Write-Host "DeadBolt Dev Signing Key Generator" -ForegroundColor Cyan
Write-Host "Output directory (gitignored): $OutDir"

# Random local passwords (never hardcode production secrets)
function New-RandomPassword([int]$Length = 24) {
    $bytes = New-Object byte[] $Length
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    return ([Convert]::ToBase64String($bytes) -replace '[^a-zA-Z0-9]', '').Substring(0, [Math]::Min($Length, 24))
}

$EnvHintsPath = Join-Path $OutDir "dev-secrets.env"
$AndroidStorePass = New-RandomPassword 24
$AndroidKeyPass = $AndroidStorePass
$WinPfxPass = New-RandomPassword 24

# 1. Android dev keystore (.jks)
$JksPath = Join-Path $OutDir "deadbolt-dev.jks"
if ((Test-Path $JksPath) -and -not $Force) {
    Write-Host "[SKIP] $JksPath already exists (use -Force to regenerate)."
} else {
    $keytool = Get-Command keytool -ErrorAction SilentlyContinue
    if (-not $keytool) {
        throw "keytool not found on PATH. Install OpenJDK 17+."
    }
    if (Test-Path $JksPath) { Remove-Item $JksPath -Force }
    & $keytool.Source -genkeypair `
        -v `
        -keystore $JksPath `
        -storetype JKS `
        -keyalg RSA `
        -keysize 2048 `
        -validity 3650 `
        -alias "deadbolt-dev" `
        -storepass $AndroidStorePass `
        -keypass $AndroidKeyPass `
        -dname "CN=DeadBolt Dev, OU=Engineering, O=DeadBolt Local, C=US" | Out-Null
    Write-Host "[OK] Generated Android dev keystore: $JksPath" -ForegroundColor Green
}

# 2. Windows dev code-signing certificate (.pfx + .cer)
$WinKeyPath = Join-Path $OutDir "deadbolt-win-dev.key"
$WinCerPath = Join-Path $OutDir "deadbolt-win-dev.cer"
$WinPfxPath = Join-Path $OutDir "deadbolt-win-dev.pfx"
if ((Test-Path $WinPfxPath) -and -not $Force) {
    Write-Host "[SKIP] $WinPfxPath already exists (use -Force to regenerate)."
} else {
    $openssl = Get-Command openssl -ErrorAction SilentlyContinue
    if (-not $openssl) {
        throw "openssl not found on PATH."
    }
    $OpensslConf = Join-Path $OutDir "win-codesign.cnf"
    @"
[req]
distinguished_name = dn
x509_extensions = ext
prompt = no

[dn]
CN = DeadBolt Dev Code Signing
O = DeadBolt Local

[ext]
basicConstraints = critical, CA:false
keyUsage = critical, digitalSignature
extendedKeyUsage = codeSigning
subjectKeyIdentifier = hash
"@ | Set-Content -Path $OpensslConf -Encoding ASCII

    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    & $openssl.Source req -x509 -newkey rsa:3072 -nodes `
        -keyout $WinKeyPath `
        -out $WinCerPath `
        -days 1095 `
        -config $OpensslConf 2>$null
    $reqExit = $LASTEXITCODE

    & $openssl.Source pkcs12 -export `
        -out $WinPfxPath `
        -inkey $WinKeyPath `
        -in $WinCerPath `
        -passout "pass:$WinPfxPass" 2>$null
    $p12Exit = $LASTEXITCODE
    $ErrorActionPreference = $prevEap

    if ($reqExit -ne 0) { throw "openssl req failed with exit code $reqExit" }
    if ($p12Exit -ne 0) { throw "openssl pkcs12 failed with exit code $p12Exit" }

    Remove-Item $OpensslConf -Force -ErrorAction SilentlyContinue
    Write-Host "[OK] Generated Windows dev cert: $WinPfxPath" -ForegroundColor Green
}

# 3. Ed25519 OTA manifest & UI hot-patch signing keypair
$OtaPrivPath = Join-Path $OutDir "ota-ed25519-dev-private.pem"
$OtaPubPath = Join-Path $OutDir "ota-ed25519-dev-public.pem"
if ((Test-Path $OtaPrivPath) -and -not $Force) {
    Write-Host "[SKIP] $OtaPrivPath already exists (use -Force to regenerate)."
} else {
    $openssl = Get-Command openssl -ErrorAction SilentlyContinue
    if (-not $openssl) {
        throw "openssl not found on PATH."
    }
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    & $openssl.Source genpkey -algorithm ED25519 -out $OtaPrivPath 2>$null
    $genExit = $LASTEXITCODE
    & $openssl.Source pkey -in $OtaPrivPath -pubout -out $OtaPubPath 2>$null
    $pubExit = $LASTEXITCODE
    $ErrorActionPreference = $prevEap
    if ($genExit -ne 0) { throw "openssl genpkey failed with exit code $genExit" }
    if ($pubExit -ne 0) { throw "openssl pkey failed with exit code $pubExit" }
    Write-Host "[OK] Generated Ed25519 OTA dev keypair: $OtaPrivPath / $OtaPubPath" -ForegroundColor Green
}

# Save generated passwords for local scripts ONLY (gitignored)
if ($Force -or -not (Test-Path $EnvHintsPath)) {
    @"
# LOCAL DEV SIGNING SECRETS - NEVER COMMIT
ANDROID_KEYSTORE_PATH=.local-keys/deadbolt-dev.jks
ANDROID_KEY_ALIAS=deadbolt-dev
ANDROID_STORE_PASS=$AndroidStorePass
ANDROID_KEY_PASS=$AndroidKeyPass
WIN_CERT_PFX_PATH=.local-keys/deadbolt-win-dev.pfx
WIN_CERT_PASS=$WinPfxPass
OTA_ED25519_PRIVATE_KEY_PATH=.local-keys/ota-ed25519-dev-private.pem
OTA_ED25519_PUBLIC_KEY_PATH=.local-keys/ota-ed25519-dev-public.pem
"@ | Set-Content -Path $EnvHintsPath -Encoding UTF8
    Write-Host "[OK] Wrote local password references to: $EnvHintsPath" -ForegroundColor Green
}

Write-Host ""
Write-Host "IMPORTANT: .local-keys/ is gitignored. NEVER commit private keys or dev-secrets.env." -ForegroundColor Yellow
Write-Host "See scripts/signing/SIGNING_SECRETS.md for production GitHub Actions setup."
