# Security Architecture, Cryptography & Protocols

DeadBolt is designed around **defense in depth**: every remote action is cryptographically signed at the source, isolated per user by Postgres RLS, replay-protected at the endpoint, auditable in a tamper-evident hash chain, and bounded by local Emergency Exit safeguards.

---

## 1. Ed25519 Command Signing Specification

Remote commands are defined in `contracts/command-envelope.schema.json` and relayed through `public.commands`.

### Canonical String Format (`CommandVerifier.cs` ↔ `SupabaseClient.kt`)

```text
1|<commandId>|<targetDeviceId>|<signerDeviceId>|<moduleId>|<action>|<canonicalPayloadJson>|<nonce>|<issuedAtUtc>|<expiresAtUtc>|<biometricChallengeIdOrEmpty>
```

### Real-World Interoperability Invariants

1. **Raw 32-Byte Key Exchange:**
   - Windows uses `NSec.Cryptography.SignatureAlgorithm.Ed25519` (`KeyBlobFormat.RawPublicKey` → 32 raw bytes → 44-char Base64).
   - Android uses `net.i2p.crypto:eddsa:0.3.0` across all API levels (26–36), exporting `EdDSAPublicKeySpec.a.toByteArray()` (identical 32 raw bytes).
2. **Whole-Second Canonical UTC Normalization (`yyyy-MM-ddTHH:mm:ssZ`):**
   - PostgreSQL stores `issued_at` / `expires_at` as `timestamptz` and returns ISO strings formatted with `+00:00` / `+00` and trimmed trailing microseconds.
   - Android truncates timestamps with `Instant.now().truncatedTo(ChronoUnit.SECONDS)` before signing; Windows `CommandVerifier.NormalizeIsoUtc` normalizes parsed timestamps back to `yyyy-MM-ddTHH:mm:ssZ` before hashing.
3. **Canonical JSON Payload (`NormalizePayloadJson`):**
   - Object keys are sorted lexicographically with compact formatting (zero extra whitespace), matching PostgreSQL `jsonb` re-serialization deterministically.
4. **TTL & Persistent Replay Protection:**
   - Clock skew tolerance: `<= 30s` future skew (`_maxClockSkew`).
   - Command TTL: `120s` default from Android.
   - Accepted nonces (`<signerDeviceId>:<nonce>`) are recorded in `%ProgramData%\DeadBolt\state\nonces.json` until expiry, surviving service restarts.

---

## 2. Cryptographic Key & Credential Storage

| Secret | Windows Storage (`DeadBolt.Service`) | Android Storage (`app.deadbolt.android`) |
| :--- | :--- | :--- |
| Device Ed25519 Private Key | `%ProgramData%\DeadBolt\state\supabase.json` (Windows `DPAPI LocalMachine`) | `SharedPreferences` encrypted via `AndroidKeyStore` AES-256-GCM (`KeystoreCrypto`) |
| Supabase Refresh Token | `%ProgramData%\DeadBolt\state\supabase.json` (Windows `DPAPI LocalMachine`) | `SharedPreferences` encrypted via `AndroidKeyStore` AES-256-GCM (`KeystoreCrypto`) |
| 4-Digit App / Guard PIN | `PBKDF2-SHA256` (210,000 iterations + salt) in DPAPI `pin.dpapi` | `PBKDF2WithHmacSHA256` (120,000 iterations + salt) in `deadbolt_guard_pin` |
| Emergency Secrets & Recovery Codes | `emergency.json` (TOTP & BLE HMAC secrets protected via DPAPI; recovery codes SHA-256 hashed) | Biometric hardware key (`AndroidKeyStore` ECDSA `BIOMETRIC_STRONG` — NO face unlock) |
| Signed OTA Release Public Key | Compiled constant & committed `ota/public-keys/ota-release.pub.pem` | Compiled SPKI constant verified via `Ed25519Crypto` |

---

## 3. Authentication Rate Limiting & Brute-Force Backoff

Both Windows `PinAuthService` and Android `GuardPinManager` / Windows `VerifyAdminPassphrase` enforce exponential backoff:
- First 2 failed attempts: `0s` lockout.
- Attempt 3+: `min(300s, 2^(attempts - 2) * 5s)` (e.g., 10s → 20s → 40s → … → 300s cap).

---

## 4. Supabase PostgreSQL Schema & RLS Hardening

Defined in `supabase/migrations/20261222190000_initial_schema.sql` and `20261222204000_add_missing_fk_indexes.sql`.

| Table | Purpose | Security Controls |
| :--- | :--- | :--- |
| `public.devices` | PCs & Android devices (`ed25519_public_key`, `ecdh_public_key`, BLE UUID/MAC) | Owner RLS (`(select auth.uid()) = user_id`), unique partial index enforcing at most 1 primary Android device per user |
| `public.module_catalog` | Mirror of all 39 modules from `contracts/module-manifest.json` | Read-only (`SELECT` granted to `authenticated` only) |
| `public.device_modules` | Live per-device ON/OFF module switches synced over Realtime | Owner RLS verifying target `device_id` belongs to `(select auth.uid())` |
| `public.pairing_sessions` | 3-minute TTL short-lived QR sessions (`pending` → `claimed`) | Only owner Windows devices can insert; owner can claim |
| `public.commands` | Signed remote command bus (`pending` → `executed` / `rejected`) | Checks BOTH `target_device_id` and `signer_device_id` belong to `auth.uid()`; unique `(signer_device_id, nonce)` |
| `public.audit_logs` | Hash-chained audit event mirror | **Append-only:** `SELECT` and `INSERT` only (`UPDATE` and `DELETE` disabled) |
| `public.user_security_settings` | Encrypted PIN verifiers & UI theme prefs | Strict owner `SELECT`/`INSERT`/`UPDATE` (with matching `WITH CHECK`) |

All tables revoke access from `anon` and `PUBLIC`, use explicit `TO authenticated` clauses (never deprecated `auth.role()` or mutable `user_metadata`), index all foreign keys, and enforce `SECURITY INVOKER` + empty `search_path` on triggers.

---

## 5. Hash-Chained Audit Ledger (`AuditLogStore.cs`)

Each event written to `%ProgramData%\DeadBolt\logs\audit.jsonl` (and pushed to Supabase `audit_logs`) binds cryptographically to the preceding record:

```text
eventHash = SHA256(seq | timestampIso | actor | source | moduleId | action | result | prevHash)
```

- Genesis entry starts with `prevHash = 0000...0000` (64 hex zeroes).
- Modifying or deleting any line invalidates `AuditLogStore.VerifyChain(...)` immediately.

---

## 6. Windows Tamper Protection & Emergency Exit Matrix

### Service DACL Hardening (`ServiceDaclHelper.cs`)
Applies the SDDL security descriptor to `DeadBoltService`:
- `SY` (`LocalSystem`): Generic All (`GA`) — preserves MSI upgrades, Watchdog restarts, and system shutdown.
- `BA` (`Built-in Administrators`) & `IU` (`Interactive Users`): Query config, query status, interrogate, user-defined control — blocks casual/accidental `sc stop` or `services.msc` termination without emergency recovery credentials.

### Fail-Safe Emergency Exits (`EmergencyExitCoordinator.cs`)

| Safeguard | Mechanism | Guarantees |
| :--- | :--- | :--- |
| **Mandatory Safety Timers** | Registered per active module | `input_block` auto-unlocks at max `5m`; `loud_alarm` stops at max `10m` |
| **Global Emergency Hotkey** | Dedicated Win32 message thread (`RegisterHotKey`) | **`Ctrl+Alt+Shift+U`** immediately releases every block & siren |
| **Windows Safe Mode Bypass** | Win32 `GetSystemMetrics(SM_CLEANBOOT)` check | Disables `input_block` and `phone_approval_login` whenever booted into Safe Mode |
| **Offline RFC 6238 TOTP** | 6-digit HMAC-SHA1 (`30s` step, `±1` skew) | Unlocks without internet or phone |
| **Single-Use Recovery Codes** | 10 codes (`DB-XXXX-XXXX`), SHA-256 hashed + persisted | Burn immediately upon redemption |
| **BLE Offline Unlock** | HMAC-SHA256 challenge (`deadbolt-ble-unlock\|nonce`) | Works over Bluetooth LE proximity when WAN is offline |
