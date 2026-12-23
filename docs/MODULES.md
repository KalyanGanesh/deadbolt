# DeadBolt Modular Plugin Catalog (39 Modules)

DeadBolt implements every PC feature as a self-contained AOT-safe `IAppModule` defined in `contracts/module-manifest.json` (`1.0.0`) and mirrored in Supabase `public.module_catalog`.

- **35 Active Modules** (Foundation, Emergency, Core, Extra Security, Rich Extras)
- **4 Deferred Reserved Hooks** (Intentionally inert per specification)

---

## 1. Foundation (`alwaysActive: true`, `userToggleable: false`)

| ID | Name | Risk | Actions | Implementation |
| :--- | :--- | :--- | :--- | :--- |
| `service_core` | Service & Watchdog | High | `status`, `heartbeat` | `DeadBoltWorker` + `DeadBolt.Watchdog` mutual Named Pipe heartbeat |
| `tamper_protection` | Tamper Protection | Critical | `verify_dacl`, `request_maintenance_window` | `ServiceDaclHelper` Win32 `SetServiceObjectSecurity` + DPAPI PIN & backoff |
| `command_crypto` | Signed Command Bus | Critical | `verify_envelope` | `CommandVerifier` Ed25519 check + persistent replay nonces |
| `audit_log` | Hash-Chained Audit Log | Medium | `query`, `verify_chain`, `export` | `AuditLogStore` SHA-256 chain (`audit.jsonl`) synced to Supabase |

---

## 2. Emergency Safeguard (`alwaysActive: true`, `userToggleable: false`)

| ID | Name | Risk | Actions | Implementation |
| :--- | :--- | :--- | :--- | :--- |
| `emergency_exit` | Emergency Exit Safeguards | Critical | `unlock_ble`, `unlock_totp`, `unlock_recovery`, `trigger_safe_mode` | `EmergencyExitCoordinator` + `EmergencyHotkeyListener` (`Ctrl+Alt+Shift+U`) + Safe Mode (`SM_CLEANBOOT`) bypass |

---

## 3. Core Protection & Utility Modules (`DeadBolt.Modules.Core`)

| ID | Name | Risk | Biometric / Timer | Actions | OS Mechanism |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `webcam_capture` | Webcam Capture | High | Biometric | `capture_photo`, `capture_burst`, `capture_clip` *(+ `list_cameras`)* | DirectShow registry enumeration + `avicap32.dll` BMP frame grab |
| `screenshots` | Screenshots | Medium | — | `capture_screen` | Session-1 `Graphics.CopyFromScreen` JPEG bridge (fallback GDI `BitBlt`) |
| `input_block` | Keyboard & Mouse Block | High | Biometric / **5m Timer** | `block_input`, `unblock_input` | Win32 `BlockInput` + Windows Safe Mode bypass + hotkey release |
| `loud_alarm` | Loud Alarm | Medium | **10m Timer** *(fingerprint-gated on Android Quick Action)* | `start_alarm`, `stop_alarm` | Forces WASAPI 100% unmute + background Win32 `Beep` siren loop |
| `audio_control` | Mute & Volume Control | Low | — | `set_volume`, `mute`, `unmute` *(+ `get_audio`)* | Unsafe COM vtable `IAudioEndpointVolume` |
| `location_tracking` | Location Tracking | Medium | — | `get_location`, `start_tracking`, `stop_tracking` | `netsh wlan show interfaces` BSSID + HTTPS `ipapi.co` fallback |
| `lock_message` | Lock-Screen Message | Medium | — | `show_message`, `clear_message` | `HKLM\...\Policies\System` legal notice + Session-1 `LockWorkStation()` |

---

## 4. Extra Security Modules (`DeadBolt.Modules.Extras`, 9 Modules)

| ID | Name | Risk | Biometric / Timer | Actions | Implementation Status |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `intruder_alert` | Intruder Alert | High | Biometric | `configure`, `test_alert` *(+ `recent_failures`)* | Queries Windows Security Log Event ID `4625` via `wevtutil` |
| `power_state_alerts` | Boot, Wake & Lid Alerts | Low | — | `configure` | Service lifecycle hook & module state |
| `phone_approval_login` | Phone-Approval Login | Critical | Biometric / Timer | `request_approval`, `cancel_approval` | Safe Mode bypass guard + contract validation |
| `usb_control` | USB Control & Alerts | High | Biometric | `list_devices`, `set_storage_policy` | Enumerates `HKLM\...\Enum\USB` & sets `USBSTOR\Start` (4=block, 3=allow) |
| `charger_unplug_alert` | Charger-Unplug Alert | Low | — | `arm`, `disarm` *(+ `status`)* | Win32 `GetSystemPowerStatus` AC line & battery percent |
| `geofence_offline_alerts` | Geofence & Offline Alerts | Medium | — | `set_geofence`, `set_offline_timeout` | Contract hook & module state |
| `media_clips` | Short Video & Audio Clips | High | Biometric / Timer | `record_audio`, `record_video` | Bounded safety-timer contract hook |
| `remote_wipe` | Remote Wipe | Critical | Biometric | `prepare_wipe`, `confirm_wipe` | Enforces 2-minute expiring single-use double-confirmation token before authorization |
| `time_based_access` | Time-Based Access | Medium | Biometric | `set_schedule`, `grant_override` | Schedule override contract hook |

---

## 5. Rich Extras Modules (`DeadBolt.Modules.Extras`, 14 Modules)

| ID | Name | Risk | Biometric / Timer | Actions | Implementation Status |
| :--- | :--- | :--- | :--- | :--- | :--- |
| `remote_power` | Remote Power Control | High | Biometric | `shutdown`, `restart`, `sleep`, `hibernate` | `shutdown.exe` / Win32 `SetSuspendState` (requires explicit `execute: true`) |
| `live_stream` | Live Screen & Webcam View | High | Biometric / Timer | `start_screen`, `start_webcam`, `stop_stream` | Safety-timer contract hook |
| `file_transfer` | File Transfer | High | Biometric | `list`, `upload`, `download` | Real directory entry listing (`list`) + upload/download contract hooks |
| `system_monitor` | System Monitor | Low | — | `snapshot`, `list_processes` | Real `SystemTelemetrySampler` (`GetSystemTimes` + `GlobalMemoryStatusEx` + NIC stats) & `Process.GetProcesses()` |
| `remote_input` | Remote Trackpad & Keyboard | Medium | — | `move`, `click`, `type_text` | Win32 `mouse_event` cursor move/click injection |
| `media_control` | Media Control | Low | — | `play_pause`, `next`, `previous` | Win32 `keybd_event` media hardware key injection |
| `clipboard_sync` | Clipboard Sync | Medium | — | `push`, `pull` | Contract hook |
| `notification_mirror` | Notification Mirroring | Low | — | `configure`, `dismiss` | Contract hook |
| `remote_launch` | Open Apps & Websites | Medium | — | `open_app`, `open_url` | Strict `http`/`https` scheme allowlist + `Process.Start(UseShellExecute=true)` |
| `encrypted_backup` | Encrypted Auto Backup | Medium | Biometric | `run_now`, `configure` | Real zip archive creation + SHA-256 digest in `%ProgramData%\DeadBolt\backups\` |
| `focus_screentime` | Screen-Time & Focus | Low | — | `get_stats`, `start_focus` | Contract hook |
| `routines` | Routines | Medium | — | `list`, `save`, `run` | Contract hook |
| `reports` | Daily & Weekly Reports | Low | — | `generate_now` | Contract hook |
| `voice_commands` | Voice Commands | Medium | — | `dispatch` | Contract hook |

---

## 6. Deferred Reserved Hooks (`status: "deferred"`, Inert Only)

These 4 entries exist strictly as schema/UI/registry placeholders and reject execution attempts across Windows, Android, and Supabase:

1. `panic_mode` — Coordinated multi-module emergency lockdown
2. `app_control` — Application execution blocking & visibility manager
3. `folder_vault` — Encrypted folder vault & honeypot tripwires
4. `auto_lock_rules` — Context-aware automatic lock rule engine
