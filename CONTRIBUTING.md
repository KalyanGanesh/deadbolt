# Contributing to DeadBolt

Thank you for helping improve DeadBolt!

## Development Workflow

1. **Respect Contract Locks:** All cross-platform boundaries live in [`contracts/`](contracts/README.md). If you change a schema or module definition, run schema validation before committing:
   ```powershell
   node scripts/contracts/validate.mjs
   ```
2. **Keep Native AOT Clean:** Anything inside `windows-engine/` (except `DeadBolt.Panel` and `DeadBolt.Tests`) MUST remain **100% Native AOT compatible**—zero runtime reflection, source-generated JSON via `DeadBoltJsonContext`, and explicit `[LibraryImport]` P/Invoke signatures.
3. **Preserve Deferred Boundaries:** The 4 deferred hooks (`panic_mode`, `app_control`, `folder_vault`, `auto_lock_rules`) must remain inactive unless an issue explicitly activates them.
4. **Never Commit Secrets:** Do not commit `.local-keys/`, `.env.local`, `.jks`, `.pfx`, `.key`, or private `.pem` files.
5. **Visual / UI Rules:** Preserve `Frost Glass` + `Left Sidebar` defaults, zero `"Telegram"` branding text, zero red glow, keyboard-only PC PIN, Android-only on-screen keypad, and strict fingerprint-only biometrics (no face unlock).

## Pre-PR Checklist

- [ ] `node scripts/contracts/validate.mjs` passes
- [ ] `cd windows-ui/app && npx tsc --noEmit && npm run build` passes
- [ ] `dotnet test windows-engine/DeadBolt.sln -c Release` passes
- [ ] `cd android-app && .\gradlew.bat :app:compileDebugKotlin --no-daemon` passes (0 errors/warnings)
- [ ] No sensitive files staged (`git status`)
