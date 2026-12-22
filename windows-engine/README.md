# DeadBolt Windows Engine (`/windows-engine`)

**Owner:** `@windows-core`  
**Stack:** C# (`.NET 10 Native AOT`) + WiX Toolset v5

## Projects

| Project | Output | Notes |
| :--- | :--- | :--- |
| `DeadBolt.Contracts` | Library | Source-generated `System.Text.Json` DTOs (zero reflection) |
| `DeadBolt.PluginSdk` | Library | `IAppModule` plugin SDK + reserved `IDeferredModuleHook` stubs |
| `DeadBolt.Core` | Library | ACL Named Pipes framing, Ed25519 verifier, SHA-256 hash-chained audit log, DPAPI PBKDF2 PIN auth, static AOT `ModuleRegistry` |
| `DeadBolt.Service` | Native AOT Exe | Headless Windows Service (`AddWindowsService()`) |
| `DeadBolt.Watchdog` | Native AOT Exe | Dual-process mutual-heartbeat watchdog |
| `DeadBolt.Cli` | Native AOT Exe | `deadbolt.exe` tamper-protected admin CLI |
| `DeadBolt.Installer` | WiX v5 | `Package.wxs` producing `DeadBolt-<ver>-x64.msi` with auto-generated banners |
| `DeadBolt.Tests` | xUnit | Unit tests for IPC, audit chain, PIN backoff, Ed25519 replay rejection, module registry |

## Prerequisites to Build Locally

This machine currently has `.NET 8.0.428` SDK (and `.NET 10.0.12` runtime). To compile and test `.NET 10 Native AOT` locally:

```powershell
winget install Microsoft.DotNet.SDK.10
winget install Microsoft.VisualStudio.2022.BuildTools --override "--quiet --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
```

## Build, Test & Publish

```powershell
dotnet test windows-engine/DeadBolt.sln -c Release
dotnet publish windows-engine/src/DeadBolt.Service/DeadBolt.Service.csproj -c Release -r win-x64
dotnet publish windows-engine/src/DeadBolt.Watchdog/DeadBolt.Watchdog.csproj -c Release -r win-x64
dotnet publish windows-engine/src/DeadBolt.Cli/DeadBolt.Cli.csproj -c Release -r win-x64
```
