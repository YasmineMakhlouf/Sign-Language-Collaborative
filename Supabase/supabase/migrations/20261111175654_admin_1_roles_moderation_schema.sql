-- Admin 1/4: roles (owner / admin / learner), the owner account, and the moderation tables.
-- Nothing is deleted. Learning content and progress are untouched. Existing reports are kept.

-- 1. Roles. 'learner' is the regular "User" role. Exactly one owner at most.
alter table public.profiles drop constraint profiles_role_check;
alter table public.profiles add constraint profiles_role_check check (role in ('learner', 'admin', 'owner'));
create unique index profiles_single_owner on public.profiles ((role)) where role = 'owner';

-- 2. The owner: the existing account registered with the owner's email, identified from here on by its UUID.
do $$
declare v_owner uuid;
begin
  select u.id into strict v_owner from auth.users u where lower(u.email) = 'yasminemakhlouf1102@gmail.com';
  if not exists (select 1 from public.profiles where id = v_owner) then
    raise exception 'owner profile row missing';
  end if;
  update public.profiles set role = 'owner' where id = v_owner;
end $$;

-- 3. Role protection. Roles are never writable by app users (no column grant). In addition:
--    - no role change at all through an API request (any request carrying a JWT), including SECURITY DEFINER
--      functions, so nothing in the app can promote or demote anyone;
--    - the owner can't be demoted, and no second owner can be created, even from the SQL editor, unless the
--      session explicitly sets app.owner_transfer = 'on'.
create or replace function public.profiles_protect_role() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if new.role is distinct from old.role then
    if nullif(current_setting('request.jwt.claims', true), '') is not null then
      raise exception 'role_change_not_allowed' using errcode = '42501';
    end if;
    if (old.role = 'owner' or new.role = 'owner') and coalesce(current_setting('app.owner_transfer', true), '') <> 'on' then
      raise exception 'owner_role_protected' using errcode = '42501';
    end if;
  end if;
  return new;
end $$;
revoke execute on function public.profiles_protect_role() from public, anon, authenticated;
create trigger profiles_protect_role before update of role on public.profiles
  for each row execute function public.profiles_protect_role();

-- 4. Staff helpers.
create or replace function public.staff_role(p_user uuid) returns text
language sql stable security definer set search_path = '' as $$
  select p.role from public.profiles p where p.id = p_user and p.role in ('owner', 'admin');
$$;

-- Raises unless the caller is staff. p_min = 'admin' (owner or admin) or 'owner' (owner only).
create or replace function public.require_staff(p_min text default 'admin') returns uuid
language plpgsql stable security definer set search_path = '' as $$
declare v_role text;
begin
  if auth.uid() is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  v_role := public.staff_role(auth.uid());
  if v_role is null or (p_min = 'owner' and v_role <> 'owner') then
    raise exception 'not_authorized' using errcode = '42501';
  end if;
  return auth.uid();
end $$;
revoke execute on function public.staff_role(uuid), public.require_staff(text) from public, anon, authenticated;

-- 5. Account moderation state (one row per moderated user; no row = active).
create table public.account_moderation (
  user_id uuid primary key references public.profiles(id) on delete cascade,
  status text not null default 'active' check (status in ('active', 'suspended', 'banned')),
  suspended_until timestamptz,
  reason text check (reason is null or char_length(reason) <= 1000),
  updated_at timestamptz not null default now(),
  updated_by uuid,
  constraint account_moderation_suspension_end check (status <> 'suspended' or suspended_until is not null)
);
alter table public.account_moderation enable row level security;
revoke all on public.account_moderation from anon, authenticated;

create or replace function public.account_status(p_user uuid) returns text
language sql stable security definer set search_path = '' as $$
  select coalesce((
    select case when m.status = 'banned' then 'banned'
                when m.status = 'suspended' and m.suspended_until > now() then 'suspended'
                else 'active' end
      from public.account_moderation m where m.user_id = p_user), 'active');
$$;
create or replace function public.account_is_active(p_user uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select p_user is null or public.account_status(p_user) = 'active';
$$;
revoke execute on function public.account_status(uuid) from public, anon, authenticated;
revoke execute on function public.account_is_active(uuid) from public, anon;
grant execute on function public.account_is_active(uuid) to authenticated; -- used inside RLS policies

-- 6. Moderation history (warnings, suspensions, bans, message removals, report decisions, appeal decisions).
--    No foreign key to profiles: the history (with a username snapshot) outlives a deleted account.
create table public.moderation_actions (
  id uuid primary key default gen_random_uuid(),
  target_user_id uuid,
  target_username text,
  actor_id uuid not null,
  action text not null check (action in ('warn', 'suspend', 'reactivate', 'ban', 'hide_message', 'restore_message',
                                         'report_status', 'appeal_accepted', 'appeal_rejected', 'delete_account')),
  reason text not null check (char_length(reason) between 1 and 1000),
  report_id uuid,
  message_id uuid,
  expires_at timestamptz,
  previous_state jsonb,
  new_state jsonb,
  acknowledged_at timestamptz, -- warnings: when the user confirmed reading it
  created_at timestamptz not null default now()
);
create index moderation_actions_target on public.moderation_actions (target_user_id, created_at desc);
create index moderation_actions_report on public.moderation_actions (report_id) where report_id is not null;
alter table public.moderation_actions enable row level security;
revoke all on public.moderation_actions from anon, authenticated;

-- 7. Appeals against a suspension or ban.
create table public.appeals (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references public.profiles(id) on delete cascade,
  moderation_action_id uuid,
  status_at_submission text not null check (status_at_submission in ('suspended', 'banned')),
  message text not null check (char_length(message) between 20 and 1000),
  status text not null default 'pending' check (status in ('pending', 'accepted', 'rejected')),
  decided_by uuid,
  decided_at timestamptz,
  decision_note text check (decision_note is null or char_length(decision_note) <= 1000),
  created_at timestamptz not null default now()
);
create index appeals_user on public.appeals (user_id, created_at desc);
create unique index appeals_one_pending on public.appeals (user_id) where status = 'pending';
alter table public.appeals enable row level security;
revoke all on public.appeals from anon, authenticated;

-- 8. Audit log: every administrative action. Append-only (see the manual file for the immutability trigger).
create table public.admin_audit_log (
  id bigint generated always as identity primary key,
  actor_id uuid not null,
  actor_role text not null,
  action text not null,
  target_type text not null,
  target_id text,
  reason text,
  previous_state jsonb,
  new_state jsonb,
  created_at timestamptz not null default now()
);
create index admin_audit_log_created on public.admin_audit_log (created_at desc);
create index admin_audit_log_target on public.admin_audit_log (target_type, target_id);
alter table public.admin_audit_log enable row level security;
revoke all on public.admin_audit_log from anon, authenticated;

create or replace function public.admin_audit(p_action text, p_target_type text, p_target_id text, p_reason text,
                                              p_previous jsonb, p_new jsonb) returns void
language sql security definer set search_path = '' as $$
  insert into public.admin_audit_log (actor_id, actor_role, action, target_type, target_id, reason, previous_state, new_state)
  values (auth.uid(), coalesce(public.staff_role(auth.uid()), 'system'), p_action, p_target_type, p_target_id, p_reason, p_previous, p_new);
$$;
revoke execute on function public.admin_audit(text, text, text, text, jsonb, jsonb) from public, anon, authenticated;

-- 9. Report categories (managed by the owner) replace the hard-coded reason list.
create table public.report_categories (
  key text primary key check (key ~ '^[a-z][a-z_]{1,29}$'),
  label text not null check (char_length(label) between 2 and 40),
  description text check (description is null or char_length(description) <= 200),
  is_active boolean not null default true,
  sort_order integer not null default 0
);
insert into public.report_categories (key, label, description, sort_order) values
  ('spam', 'Spam', 'Unwanted repeated messages, advertising or scams.', 1),
  ('harassment', 'Bullying or harassment', 'Insults, threats, or targeting someone.', 2),
  ('inappropriate', 'Inappropriate content', 'Sexual, violent or hateful content.', 3),
  ('impersonation', 'Pretending to be someone', 'Pretending to be another person or the app team.', 4),
  ('safety', 'I feel unsafe', 'Someone may be in danger. Reviewed first.', 5),
  ('other', 'Something else', 'Anything else that breaks the Community rules.', 6);
alter table public.report_categories enable row level security;
revoke all on public.report_categories from anon, authenticated;

-- 10. Reports: categories by foreign key, review statuses, and retention independent of account deletion.
--     'open' is shown as "Pending". Reports keep the usernames at the time of the report, and no longer
--     disappear when either account is deleted (dropping the profile foreign keys also keeps
--     public.delete_user_data from removing them).
alter table public.user_reports drop constraint user_reports_reason_check;
alter table public.user_reports add constraint user_reports_reason_fkey foreign key (reason) references public.report_categories(key);
alter table public.user_reports drop constraint user_reports_status_check;
alter table public.user_reports add constraint user_reports_status_check
  check (status in ('open', 'under_review', 'reviewed', 'resolved', 'actioned', 'dismissed'));
alter table public.user_reports drop constraint user_reports_reporter_id_fkey;
alter table public.user_reports drop constraint user_reports_reported_id_fkey;
alter table public.user_reports drop constraint user_reports_reviewed_by_fkey;
alter table public.user_reports
  add column reporter_username text,
  add column reported_username text,
  add column conversation_id uuid,
  add column message_created_at timestamptz,
  add column decision text check (decision is null or char_length(decision) <= 1000),
  add column updated_at timestamptz not null default now();
update public.user_reports r set
  reporter_username = (select username from public.profiles where id = r.reporter_id),
  reported_username = (select username from public.profiles where id = r.reported_id);
create index user_reports_status_created on public.user_reports (status, created_at desc);

-- 11. Evidence explicitly submitted with a report: the reported message and, if the reporter chose to
--     share it, a few earlier messages from the same conversation. Copied at report time, so it stays
--     available for review even if the chat is later deleted.
create table public.report_evidence (
  id uuid primary key default gen_random_uuid(),
  report_id uuid not null references public.user_reports(id) on delete cascade,
  message_id uuid,
  sender_id uuid,
  sender_username text,
  body text not null check (char_length(body) <= 1000),
  sent_at timestamptz,
  is_reported_message boolean not null default false,
  position integer not null default 0
);
create index report_evidence_report on public.report_evidence (report_id, position);
alter table public.report_evidence enable row level security;
revoke all on public.report_evidence from anon, authenticated;

-- 12. Removed messages: the original text moves to an owner-only table; participants see a placeholder.
alter table public.messages
  add column hidden_at timestamptz,
  add column hidden_reason text check (hidden_reason is null or char_length(hidden_reason) <= 500);
create table public.message_moderation (
  message_id uuid primary key references public.messages(id) on delete cascade,
  original_body text not null,
  hidden_by uuid not null,
  hidden_at timestamptz not null default now(),
  reason text not null
);
alter table public.message_moderation enable row level security;
revoke all on public.message_moderation from anon, authenticated;
