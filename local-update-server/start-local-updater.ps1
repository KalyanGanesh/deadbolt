param(
  [string]$Version = "0.5.0",
  [int]$Port = 8787
)
$ErrorActionPreference = "Stop"
$env:DEADBOLT_UPDATE_PORT = "$Port"
Write-Host "Publishing local DeadBolt artifacts (v$Version) into local-updates\ ..."
node scripts/ota/publish-local.mjs $Version
Write-Host "Starting DeadBolt Local Update Server on port $Port ..."
node local-update-server/server.mjs
