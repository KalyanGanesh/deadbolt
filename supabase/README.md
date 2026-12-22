# DeadBolt Supabase Backend (`/supabase`)

**Owner:** `@infra`

## Files

- `config.toml` — Local Supabase CLI settings (email confirmation required, 15-min JWT expiry, refresh token rotation, no anonymous sign-ins).
- `migrations/20261222190000_initial_schema.sql` — Core tables, indexes, triggers, strict RLS policies, explicit Data API grants, and Realtime publication.
- `seed.sql` — Mirrors `contracts/module-manifest.json` (`v1.0.0`) into `public.module_catalog`, including the 4 deferred hooks.

## Linking & Pushing to a Hosted Supabase Project

```powershell
# 1. Link project (requires Supabase CLI + scoped access token or login)
supabase link --project-ref <YOUR_PROJECT_REF>

# 2. Push migrations
supabase db push

# 3. Load module catalog seed (or run seed.sql in SQL Editor)
supabase db query --file supabase/seed.sql

# 4. Run security & performance advisors
supabase db advisors
```

## Security Checklist Applied

- [x] RLS enabled on every table in `public`
- [x] `anon` and `PUBLIC` revoked; least-privilege `GRANT`s for `authenticated`
- [x] No deprecated `auth.role()` calls; every policy uses `TO authenticated` + `(select auth.uid())`
- [x] Every `UPDATE` policy defines both `USING` and `WITH CHECK`
- [x] Zero authorization based on `user_metadata`
- [x] `set_updated_at()` trigger is `SECURITY INVOKER` with `set search_path = ''`
- [x] `audit_logs` is append-only (`SELECT` + `INSERT` only)
- [x] Single trusted primary Android device enforced via partial unique index
