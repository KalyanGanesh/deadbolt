## Summary
Describe what this PR changes and which components (`windows-engine`, `windows-ui`, `android-app`, `supabase`, `contracts`, `docs`) are affected.

## Verification Checklist
- [ ] `node scripts/contracts/validate.mjs` passes
- [ ] `cd windows-ui/app && npx tsc --noEmit && npm run build` passes
- [ ] `dotnet test windows-engine/DeadBolt.sln -c Release` passes
- [ ] `cd android-app && .\gradlew.bat :app:compileDebugKotlin --no-daemon` passes (0 errors/warnings)
- [ ] Confirmed no secrets, `.pfx`, `.jks`, `.pem` private keys, or `.env.local` files are included
