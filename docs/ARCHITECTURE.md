# DeadBolt Architecture & Blueprints

This document explains **how DeadBolt works under the hood** across every layer: Windows Session 0/1 separation, local Named Pipe IPC, Android companion app, Supabase Realtime relay, and signed GitHub Releases OTA.

---

## 1. End-to-End Multi-Process Topology

```mermaid
flowchart TB
    subgraph PHONE["Android Device (API 26 - 36)"]
        PIN["GuardPinManager (PBKDF2 120k)"]
        BIO["BiometricAuthManager (BIOMETRIC_STRONG Fingerprint)"]
        ED["Ed25519Crypto + KeystoreCrypto (AES-GCM)"]
        SC["SupabaseClient (Auth + PostgREST)"]
        CAM["CameraX + ZXing QR Decoder"]
        BLE["BleUnlockManager"]
    end

    subgraph CLOUD["Supabase Cloud"]
        AUTH["GoTrue Auth JWT"]
        PG["PostgreSQL + RLS + FK Indexes"]
        RT["Realtime Phoenix WebSocket"]
    end

    subgraph WIN["Windows PC"]
        subgraph S0["Session 0 (LocalSystem)"]
            SVC["DeadBolt.Service.exe"]
            WD["DeadBolt.Watchdog.exe"]
            CLI["deadbolt.exe CLI"]
            REL["SupabaseRelayClient (ws client + verifier)"]
            REG["ModuleRegistry (35 Active Modules)"]
            DPAPI["LocalMachine DPAPI State & Audit Chain"]
        end

        subgraph S1["Session 1 (Interactive User Desktop)"]
            PAN["DeadBolt.Panel.exe (WinForms + Tray)"]
            WV2["WebView2 Virtual Host (deadbolt.local)"]
            UI["React 19 + Tailwind v4 UI"]
            DESK["Desktop Action Handler (Lock + CopyFromScreen JPEG)"]
        end
    end

    PIN --> SC
    BIO --> ED
    ED --> SC
    SC -->|HTTPS JWT| AUTH
    SC -->|REST INSERT / PATCH| PG
    CAM -->|Claim pairing_sessions| PG
    PG --> RT
    RT -->|wss postgres_changes| REL
    REL -->|Verified Command| REG
    REG -->|Pipe desktop_lock_now / desktop_capture_screen| DESK
    PAN --> DESK
    PAN --> WV2
    WV2 --> UI
    UI -->|window.chrome.webview.postMessage| PAN
    PAN -->|Named Pipe DeadBolt.Ipc.v1| SVC
    WD <-->|Heartbeat DeadBolt.Watchdog.v1| SVC
    SVC --> DPAPI
```

---

## 2. Why Windows Splits Between Session 0 and Session 1

Starting with Windows Vista, all Windows Services run in **Session 0** (a non-interactive security session). This causes two hard OS constraints discovered and solved during development:

1. **Service-to-UI IPC ACLs (`PipeOptions.CurrentUserOnly` Trap):**
   - `DeadBolt.Service.exe` runs as `NT AUTHORITY\SYSTEM`, whereas `DeadBolt.Panel.exe` runs as the signed-in interactive user.
   - `PipeOptions.CurrentUserOnly` rejects different SIDs *and* throws `ArgumentException` when combined with custom `PipeSecurity`.
   - **Solution (`IpcFraming.cs`):** Use explicit `PipeSecurity` granting `FullControl` to `LocalSystemSid` & `BuiltinAdministratorsSid`, `ReadWrite` to `InteractiveSid`, and explicitly **denying** `NetworkSid` and `AnonymousSid`.

2. **Interactive Desktop Operations (`LockWorkStation` & GDI Screen Capture):**
   - Calling Win32 `LockWorkStation()` or GDI `BitBlt` from Session 0 does not affect or read the user's Session 1 desktop framebuffer.
   - **Solution (`DeadBoltWorker.cs` ↔ `TrayAppContext.cs`):**
     - `DeadBolt.Panel.exe` keeps a lightweight background pipe client subscribed via `subscribe_desktop_actions`.
     - When `DeadBolt.Service` executes `lock_message:show_message`, it updates `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System` (`legalnoticecaption` / `legalnoticetext`) **and** broadcasts `desktop_lock_now` to Session 1, which executes `LockWorkStation()` immediately.
     - When `DeadBolt.Service` receives `screenshots:capture_screen`, `TryInvokeDesktopActionAsync("desktop_capture_screen", 7s)` delegates capture to Session 1 (`Graphics.CopyFromScreen` → resized `<= 1024px` wide JPEG quality 60 → `desktop_action_result` back to Session 0 → written to `commands.result_payload` → displayed inline inside Android `DashboardScreen`).

---

## 3. Sequence Diagrams

### A. Live QR Pairing & Trust Establishment

```mermaid
sequenceDiagram
    actor User
    participant WinUI as Windows Control Panel
    participant WinSvc as DeadBolt.Service
    participant Supa as Supabase Postgres
    participant And as Android App

    User->>WinUI: Click "Generate Live Pairing QR"
    WinUI->>WinSvc: IPC create_pairing_qr
    WinSvc->>Supa: INSERT public.pairing_sessions (nonce, 3m TTL, pending)
    WinSvc-->>WinUI: PairingQrPayload (v1 + Ed25519 + ECDH + BLE UUID)
    WinUI-->>User: Render scannable QR Code

    User->>And: Scan QR with CameraX + ZXing
    And->>And: Validate version=1 and expiresAt > now
    And->>And: Persist PC keys & BLE UUID
    And->>Supa: PATCH public.pairing_sessions SET status='claimed', claimed_by_android_id=...
```

### B. Signed Remote Command Execution Relay

```mermaid
sequenceDiagram
    actor User
    participant And as Android App
    participant Supa as Supabase PostgreSQL + Realtime
    participant Svc as DeadBolt.Service (Session 0)
    participant Pan as DeadBolt.Panel (Session 1)

    User->>And: Tap Quick Action (e.g. Screenshot / Loud Alarm)
    opt High-risk module (e.g. loud_alarm)
        And->>User: Prompt BIOMETRIC_STRONG Fingerprint Challenge
    end
    And->>And: Build canonical string (whole-second UTC Z) & sign via Ed25519Crypto
    And->>Supa: POST /rest/v1/commands (status='pending')
    Supa-->>Svc: Realtime WebSocket postgres_changes INSERT
    Svc->>Svc: CommandVerifier.Verify (TTL, nonce replay, Ed25519 pubkey lookup)
    alt Interactive Desktop Action (screenshots / lock)
        Svc->>Pan: desktop_capture_screen / desktop_lock_now over Named Pipe
        Pan-->>Svc: JPEG base64 / LockWorkStation() executed
    else Direct Service Action (WASAPI / Beep / USB / Location / Wipe)
        Svc->>Svc: ModuleRegistry.ExecuteCommandAsync(...)
    end
    Svc->>Supa: PATCH /rest/v1/commands (status='executed', result_payload)
    Svc->>Svc: Append SHA-256 hash-chained audit.jsonl & push audit_logs
    And->>Supa: Poll GET /rest/v1/commands?id=eq.<id>
    Supa-->>And: EXECUTED + message (+ inline screenshot JPEG if present)
```

### C. Signed OTA Update & Atomic WebView2 Hot-Patching

```mermaid
sequenceDiagram
    participant Client as Windows Service / Android App
    participant GH as GitHub Releases (latest/download)
    participant Disk as Staging & Backup Dir

    Client->>GH: GET manifest.json
    Client->>Client: Canonicalize JSON (sorted keys, exclude ed25519Signature)
    Client->>Client: Verify Ed25519 signature vs ota-release.pub.pem
    alt Signature Invalid
        Client-->>Client: Abort update & log warning
    else Valid Signature & Newer SemVer
        Client->>GH: Download artifact (.zip UI patch or .apk)
        Client->>Client: Verify artifact SHA-256 against manifest
        alt Windows UI Hot-Patch
            Client->>Disk: Extract to staging & verify index.html exists
            Client->>Disk: Atomic swap (%ProgramData%\DeadBolt\ui-active) keeping ui-prev-backup
        else Android APK
            Client->>Client: Launch native PackageInstaller session
        end
    end
```

---

## 4. Windows Control Panel UI System (`/windows-ui`)

- **Hosting Model:** `DeadBolt.Panel.exe` targets `net10.0-windows` (`PublishReadyToRun=true`, since `Microsoft.Web.WebView2` WinForms/COM interop is not Native AOT compatible) while the background engine executables use `PublishAot=true`.
- **Virtual Origin:** Serves bundled `wwwroot/` or hot-patched `%ProgramData%\DeadBolt\ui-active\` over `https://deadbolt.local/index.html` (`DenyCors`), preventing tray close from stopping background services.
- **Theme Studio (`windows-ui/app/src/lib/themeContext.tsx`):**
  - **4 Presets:** `frost` (**Frost Glass**, default), `retro` (Retro / Pixelated via `@8bitcn`), `ascii` (ASCII / Terminal with Phosphor Green & Amber palettes), `maglev` (Maglev Clean).
  - **Layouts & Ergonomics:** `Left Sidebar` (default) / `Bottom Dock` toggle, `Compact / Comfortable / Spacious` card density, animation speed multiplier, font pairing switcher, keyboard-only 4-digit PIN entry, `@container`-responsive Audit Log table, and strict zero-red-glow enforcement.

---

## 5. Native AOT & Dependency Constraints

- **Zero Reflection:** All IPC, Supabase REST, and OTA JSON serialization uses source-generated `DeadBoltJsonContext`.
- **Minimal Native Surface:**
  - Screenshots use direct Win32 GDI/GDI+ (no `System.Drawing.Common` inside AOT binaries; `DeadBolt.Modules.Core` uses raw `BitBlt` + `GetDIBits`, while `DeadBolt.Panel` uses WinForms `Graphics.CopyFromScreen`).
  - Master volume & mute use unsafe COM vtable function pointers (`IMMDeviceEnumerator` -> `IMMDevice` -> `IAudioEndpointVolume`) in [WindowsAudioEndpoint.cs](file:///d:/Project-K/Dead_Bolt/windows-engine/src/DeadBolt.Modules.Core/WindowsAudioEndpoint.cs).
  - WebCam capture enumerates DirectShow device keys in Registry and uses `avicap32.dll` (`capCreateCaptureWindowW`).
  - Service DACL hardening uses `advapi32.dll` (`ConvertStringSecurityDescriptorToSecurityDescriptorW` + `SetServiceObjectSecurity`).
