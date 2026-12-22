-- DeadBolt Initial Schema (Contract Version 1.0.0)
-- Security posture:
--   - RLS enabled on every table in public
--   - Explicit TO authenticated + (select auth.uid()) = user_id predicates
--   - Every UPDATE policy defines both USING and WITH CHECK
--   - No auth.role(), no user_metadata checks, no SECURITY DEFINER in public
--   - Explicit GRANTs for authenticated role

-- Helper trigger for updated_at (SECURITY INVOKER with empty search_path)
create or replace function public.set_updated_at()
returns trigger
language plpgsql
security invoker
set search_path = ''
as $$
begin
  new.updated_at := pg_catalog.now();
  return new;
end;
$$;

-- 1. Registered devices (Windows PCs & Android phones)
create table public.devices (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references auth.users(id) on delete cascade,
  platform text not null check (platform in ('windows', 'android')),
  display_name text not null check (char_length(display_name) between 1 and 80),
  ed25519_public_key text not null check (char_length(ed25519_public_key) >= 40),
  ecdh_public_key text not null check (char_length(ecdh_public_key) >= 40),
  ble_mac text null check (ble_mac is null or ble_mac ~ '^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$'),
  ble_service_uuid uuid null,
  is_trusted_primary boolean not null default false,
  trusted_confirmed_at timestamptz null,
  app_version text not null check (app_version ~ '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$'),
  ui_version text null check (ui_version is null or ui_version ~ '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$'),
  os_version text null check (os_version is null or char_length(os_version) <= 80),
  last_seen_at timestamptz not null default now(),
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now()
);

create index idx_devices_user_id on public.devices(user_id);
create index idx_devices_user_platform on public.devices(user_id, platform);
create unique index idx_devices_one_primary_android
  on public.devices(user_id)
  where platform = 'android' and is_trusted_primary = true;

create trigger trg_devices_updated_at
  before update on public.devices
  for each row execute function public.set_updated_at();

-- 2. Module catalog mirror (read-only reference synchronized from contracts/module-manifest.json)
create table public.module_catalog (
  id text primary key check (id ~ '^[a-z][a-z0-9_]{2,48}$'),
  name text not null check (char_length(name) between 2 and 64),
  description text not null check (char_length(description) between 4 and 240),
  category text not null check (category in ('foundation', 'core', 'extra_security', 'rich_extras', 'emergency', 'deferred')),
  risk_level text not null check (risk_level in ('low', 'medium', 'high', 'critical')),
  requires_biometric boolean not null default false,
  user_toggleable boolean not null default true,
  default_enabled boolean not null default false,
  always_active boolean not null default false,
  has_safety_timer boolean not null default false,
  phase integer null check (phase is null or phase between 1 and 4),
  status text not null check (status in ('active', 'planned', 'deferred')),
  actions jsonb not null default '[]'::jsonb,
  updated_at timestamptz not null default now()
);

-- 3. Per-device module states (live ON/OFF toggles controlled from Android or PC)
create table public.device_modules (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references auth.users(id) on delete cascade,
  device_id uuid not null references public.devices(id) on delete cascade,
  module_id text not null references public.module_catalog(id) on delete restrict,
  enabled boolean not null default false,
  config jsonb not null default '{}'::jsonb,
  updated_by_device_id uuid null references public.devices(id) on delete set null,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  unique (device_id, module_id)
);

create index idx_device_modules_user_id on public.device_modules(user_id);
create index idx_device_modules_device_id on public.device_modules(device_id);
create index idx_device_modules_module_id on public.device_modules(module_id);

create trigger trg_device_modules_updated_at
  before update on public.device_modules
  for each row execute function public.set_updated_at();

-- 4. Short-lived QR pairing sessions
create table public.pairing_sessions (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references auth.users(id) on delete cascade,
  pc_device_id uuid not null references public.devices(id) on delete cascade,
  claimed_by_android_id uuid null references public.devices(id) on delete set null,
  nonce text not null check (char_length(nonce) between 24 and 128),
  ble_service_uuid uuid not null,
  ble_mac text null check (ble_mac is null or ble_mac ~ '^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$'),
  status text not null default 'pending' check (status in ('pending', 'claimed', 'expired', 'revoked')),
  expires_at timestamptz not null,
  claimed_at timestamptz null,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now()
);

create index idx_pairing_sessions_user_id on public.pairing_sessions(user_id);
create index idx_pairing_sessions_pc_device_id on public.pairing_sessions(pc_device_id);
create index idx_pairing_sessions_expires_at on public.pairing_sessions(expires_at)
  where status = 'pending';

create trigger trg_pairing_sessions_updated_at
  before update on public.pairing_sessions
  for each row execute function public.set_updated_at();

-- 5. Signed remote command relay (Realtime)
create table public.commands (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references auth.users(id) on delete cascade,
  target_device_id uuid not null references public.devices(id) on delete cascade,
  signer_device_id uuid not null references public.devices(id) on delete cascade,
  module_id text not null references public.module_catalog(id) on delete restrict,
  action text not null check (action ~ '^[a-z][a-z0-9_.-]{1,48}$'),
  payload jsonb not null default '{}'::jsonb,
  nonce text not null check (char_length(nonce) between 24 and 128),
  biometric_challenge_id uuid null,
  ed25519_signature text not null check (char_length(ed25519_signature) >= 64),
  status text not null default 'pending' check (status in ('pending', 'delivered', 'executed', 'rejected', 'expired')),
  result_payload jsonb null,
  issued_at timestamptz not null,
  expires_at timestamptz not null,
  executed_at timestamptz null,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  unique (signer_device_id, nonce)
);

create index idx_commands_user_id on public.commands(user_id);
create index idx_commands_target_pending on public.commands(target_device_id, created_at desc)
  where status = 'pending';
create index idx_commands_signer_device_id on public.commands(signer_device_id);
create index idx_commands_module_id on public.commands(module_id);

create trigger trg_commands_updated_at
  before update on public.commands
  for each row execute function public.set_updated_at();

-- 6. Append-only hash-chained audit logs (clients can SELECT and INSERT only)
create table public.audit_logs (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references auth.users(id) on delete cascade,
  device_id uuid not null references public.devices(id) on delete cascade,
  seq bigint not null check (seq >= 0),
  actor text not null check (char_length(actor) between 1 and 120),
  source text not null check (source in ('service', 'watchdog', 'cli', 'windows_ui', 'android', 'ble_offline', 'system')),
  module_id text not null check (module_id ~ '^[a-z][a-z0-9_]{2,48}$'),
  action text not null check (char_length(action) between 1 and 80),
  result text not null check (result in ('ok', 'denied', 'failed', 'warning')),
  details jsonb not null default '{}'::jsonb,
  prev_hash text not null check (prev_hash ~ '^[0-9a-f]{64}$'),
  event_hash text not null check (event_hash ~ '^[0-9a-f]{64}$'),
  occurred_at timestamptz not null,
  created_at timestamptz not null default now(),
  unique (device_id, seq)
);

create index idx_audit_logs_user_occurred on public.audit_logs(user_id, occurred_at desc);
create index idx_audit_logs_device_seq on public.audit_logs(device_id, seq desc);

-- 7. Per-user security metadata (PIN verifier hashes & theme prefs — never plaintext secrets)
create table public.user_security_settings (
  user_id uuid primary key references auth.users(id) on delete cascade,
  app_pin_hash text null,
  guard_pin_hash text null,
  pin_reset_requested_at timestamptz null,
  failed_attempts integer not null default 0 check (failed_attempts >= 0),
  locked_until timestamptz null,
  recovery_codes_remaining integer not null default 0 check (recovery_codes_remaining >= 0),
  ui_theme_prefs jsonb not null default '{}'::jsonb,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now()
);

create trigger trg_user_security_settings_updated_at
  before update on public.user_security_settings
  for each row execute function public.set_updated_at();

-- Enable Row-Level Security on EVERY table
alter table public.devices enable row level security;
alter table public.module_catalog enable row level security;
alter table public.device_modules enable row level security;
alter table public.pairing_sessions enable row level security;
alter table public.commands enable row level security;
alter table public.audit_logs enable row level security;
alter table public.user_security_settings enable row level security;

-- Explicit least-privilege Data API grants
revoke all on table
  public.devices,
  public.module_catalog,
  public.device_modules,
  public.pairing_sessions,
  public.commands,
  public.audit_logs,
  public.user_security_settings
from anon, public;

grant select on table public.module_catalog to authenticated;
grant select, insert, update, delete on table public.devices to authenticated;
grant select, insert, update, delete on table public.device_modules to authenticated;
grant select, insert, update, delete on table public.pairing_sessions to authenticated;
grant select, insert, update on table public.commands to authenticated;
grant select, insert on table public.audit_logs to authenticated;
grant select, insert, update on table public.user_security_settings to authenticated;

-- RLS Policies: module_catalog (read-only for authenticated users)
create policy "module_catalog_select_authenticated"
  on public.module_catalog for select
  to authenticated
  using (true);

-- RLS Policies: devices
create policy "devices_select_own"
  on public.devices for select
  to authenticated
  using ((select auth.uid()) = user_id);

create policy "devices_insert_own"
  on public.devices for insert
  to authenticated
  with check ((select auth.uid()) = user_id);

create policy "devices_update_own"
  on public.devices for update
  to authenticated
  using ((select auth.uid()) = user_id)
  with check ((select auth.uid()) = user_id);

create policy "devices_delete_own"
  on public.devices for delete
  to authenticated
  using ((select auth.uid()) = user_id);

-- RLS Policies: device_modules (must belong to user's own device)
create policy "device_modules_select_own"
  on public.device_modules for select
  to authenticated
  using ((select auth.uid()) = user_id);

create policy "device_modules_insert_own"
  on public.device_modules for insert
  to authenticated
  with check (
    (select auth.uid()) = user_id
    and exists (
      select 1 from public.devices d
      where d.id = device_id and d.user_id = (select auth.uid())
    )
  );

create policy "device_modules_update_own"
  on public.device_modules for update
  to authenticated
  using ((select auth.uid()) = user_id)
  with check (
    (select auth.uid()) = user_id
    and exists (
      select 1 from public.devices d
      where d.id = device_id and d.user_id = (select auth.uid())
    )
  );

create policy "device_modules_delete_own"
  on public.device_modules for delete
  to authenticated
  using ((select auth.uid()) = user_id);

-- RLS Policies: pairing_sessions
create policy "pairing_sessions_select_own"
  on public.pairing_sessions for select
  to authenticated
  using ((select auth.uid()) = user_id);

create policy "pairing_sessions_insert_own"
  on public.pairing_sessions for insert
  to authenticated
  with check (
    (select auth.uid()) = user_id
    and exists (
      select 1 from public.devices d
      where d.id = pc_device_id and d.user_id = (select auth.uid()) and d.platform = 'windows'
    )
  );

create policy "pairing_sessions_update_own"
  on public.pairing_sessions for update
  to authenticated
  using ((select auth.uid()) = user_id)
  with check ((select auth.uid()) = user_id);

create policy "pairing_sessions_delete_own"
  on public.pairing_sessions for delete
  to authenticated
  using ((select auth.uid()) = user_id);

-- RLS Policies: commands (both target and signer must belong to user)
create policy "commands_select_own"
  on public.commands for select
  to authenticated
  using ((select auth.uid()) = user_id);

create policy "commands_insert_own"
  on public.commands for insert
  to authenticated
  with check (
    (select auth.uid()) = user_id
    and exists (
      select 1 from public.devices d
      where d.id = target_device_id and d.user_id = (select auth.uid())
    )
    and exists (
      select 1 from public.devices d
      where d.id = signer_device_id and d.user_id = (select auth.uid())
    )
  );

create policy "commands_update_own"
  on public.commands for update
  to authenticated
  using ((select auth.uid()) = user_id)
  with check ((select auth.uid()) = user_id);

-- RLS Policies: audit_logs (append-only: SELECT and INSERT only)
create policy "audit_logs_select_own"
  on public.audit_logs for select
  to authenticated
  using ((select auth.uid()) = user_id);

create policy "audit_logs_insert_own"
  on public.audit_logs for insert
  to authenticated
  with check (
    (select auth.uid()) = user_id
    and exists (
      select 1 from public.devices d
      where d.id = device_id and d.user_id = (select auth.uid())
    )
  );

-- RLS Policies: user_security_settings
create policy "user_security_settings_select_own"
  on public.user_security_settings for select
  to authenticated
  using ((select auth.uid()) = user_id);

create policy "user_security_settings_insert_own"
  on public.user_security_settings for insert
  to authenticated
  with check ((select auth.uid()) = user_id);

create policy "user_security_settings_update_own"
  on public.user_security_settings for update
  to authenticated
  using ((select auth.uid()) = user_id)
  with check ((select auth.uid()) = user_id);

-- Realtime publications for live presence, module switches, and signed command relay
alter publication supabase_realtime add table public.devices;
alter publication supabase_realtime add table public.device_modules;
alter publication supabase_realtime add table public.commands;
