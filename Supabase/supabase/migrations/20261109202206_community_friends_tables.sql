-- Community 2a/3: user_blocks and user_reports tables (RLS on, read-only for their owners / admins).
-- Part of the Community friends migration, split into three parts. No existing rows are changed.

-- 2. Blocks: a block hides both users from each other and stops requests and messages both ways.
create table public.user_blocks (
  blocker_id uuid not null references public.profiles(id) on delete cascade,
  blocked_id uuid not null references public.profiles(id) on delete cascade,
  created_at timestamptz not null default now(),
  primary key (blocker_id, blocked_id),
  constraint user_blocks_not_self check (blocker_id <> blocked_id)
);
create index user_blocks_blocked on public.user_blocks (blocked_id);
alter table public.user_blocks enable row level security;
revoke all on public.user_blocks from anon, authenticated;
grant select on public.user_blocks to authenticated;
create policy user_blocks_read_own on public.user_blocks for select to authenticated
  using (blocker_id = (select auth.uid()));

-- 3. Reports, reviewed by admins (profiles.role = 'admin'). Reporters can see their own reports.
create table public.user_reports (
  id uuid primary key default gen_random_uuid(),
  reporter_id uuid not null references public.profiles(id) on delete cascade,
  reported_id uuid not null references public.profiles(id) on delete cascade,
  reason text not null check (reason in ('spam', 'harassment', 'inappropriate', 'impersonation', 'safety', 'other')),
  details text check (details is null or char_length(details) <= 500),
  status text not null default 'open' check (status in ('open', 'reviewed', 'actioned', 'dismissed')),
  moderator_notes text check (moderator_notes is null or char_length(moderator_notes) <= 2000),
  reviewed_by uuid references public.profiles(id) on delete set null,
  reviewed_at timestamptz,
  created_at timestamptz not null default now(),
  constraint user_reports_not_self check (reporter_id <> reported_id)
);
create index user_reports_reporter_created on public.user_reports (reporter_id, created_at desc);
create index user_reports_open on public.user_reports (status, created_at) where status = 'open';
create index user_reports_reported on public.user_reports (reported_id);
alter table public.user_reports enable row level security;
revoke all on public.user_reports from anon, authenticated;
grant select on public.user_reports to authenticated;
grant update (status, moderator_notes, reviewed_by, reviewed_at) on public.user_reports to authenticated;
create policy user_reports_read_own on public.user_reports for select to authenticated
  using (reporter_id = (select auth.uid()));
create policy user_reports_admin_read on public.user_reports for select to authenticated
  using (exists (select 1 from public.profiles p where p.id = (select auth.uid()) and p.role = 'admin'));
create policy user_reports_admin_update on public.user_reports for update to authenticated
  using (exists (select 1 from public.profiles p where p.id = (select auth.uid()) and p.role = 'admin'))
  with check (exists (select 1 from public.profiles p where p.id = (select auth.uid()) and p.role = 'admin'));
