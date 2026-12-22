-- Covering indexes for optional foreign keys flagged by Supabase performance advisor
create index if not exists idx_device_modules_updated_by_device_id
  on public.device_modules(updated_by_device_id);

create index if not exists idx_pairing_sessions_claimed_by_android_id
  on public.pairing_sessions(claimed_by_android_id);
