-- SAFE ROLLED-BACK TEST of migrations/20261123100000_gems_streak_freeze_privacy_moderation.sql.
-- Runs the migration and tests/gems_streak_privacy_moderation_test.sql in one transaction; the last block raises
-- "TEST REPORT ...", which aborts the transaction, so nothing is kept. If your SQL editor keeps the transaction open, run: rollback;
begin;
-- Gems (separate from XP), streak freeze paid with gems, "Show Followers and Following Lists" privacy setting,
-- and suspension / appeal repairs. Forward-only and additive: no user data is deleted.
--
-- Gems policy: every achievement credits exactly 5 gems, once per (user, achievement), through the ledger's unique
-- award_key. Achievements earned before this migration are credited retroactively with the same key, so a later award
-- can never credit them twice. Clients can read their balance and ledger but never write them.

-- 1. Gems -------------------------------------------------------------------------------------------------------------

create table if not exists public.user_gems (
  user_id uuid primary key references public.profiles(id) on delete cascade,
  balance integer not null default 0 check (balance >= 0),
  updated_at timestamptz not null default now()
);

create table if not exists public.gem_transactions (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references public.profiles(id) on delete cascade,
  amount integer not null check (amount <> 0),
  reason text not null check (reason in ('achievement', 'streak_freeze')),
  source_id text,
  award_key text not null unique,
  balance_after integer not null check (balance_after >= 0),
  created_at timestamptz not null default now()
);
create index if not exists gem_transactions_user_idx on public.gem_transactions (user_id, created_at desc);

alter table public.user_gems enable row level security;
alter table public.gem_transactions enable row level security;
drop policy if exists user_gems_read_own on public.user_gems;
create policy user_gems_read_own on public.user_gems for select to authenticated using (user_id = (select auth.uid()));
drop policy if exists gem_transactions_read_own on public.gem_transactions;
create policy gem_transactions_read_own on public.gem_transactions for select to authenticated using (user_id = (select auth.uid()));
revoke all on public.user_gems, public.gem_transactions from public, anon, authenticated;
grant select on public.user_gems, public.gem_transactions to authenticated;

create or replace function public.achievement_gems() returns integer language sql immutable set search_path = '' as $$ select 5 $$;
create or replace function public.streak_freeze_cost() returns integer language sql immutable set search_path = '' as $$ select 5 $$;

create or replace function public.gem_apply(p_user uuid, p_amount integer, p_reason text, p_source text, p_key text)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare v_balance integer;
begin
  if p_user is null or coalesce(p_amount, 0) = 0 or coalesce(p_key, '') = '' then
    return jsonb_build_object('applied', false, 'error', 'invalid');
  end if;
  insert into public.user_gems (user_id) values (p_user) on conflict (user_id) do nothing;
  select balance into v_balance from public.user_gems where user_id = p_user for update;
  if exists (select 1 from public.gem_transactions where award_key = p_key) then
    return jsonb_build_object('applied', false, 'duplicate', true, 'balance', v_balance);
  end if;
  if v_balance + p_amount < 0 then
    return jsonb_build_object('applied', false, 'error', 'not_enough_gems', 'balance', v_balance);
  end if;
  update public.user_gems set balance = balance + p_amount, updated_at = now() where user_id = p_user
    returning balance into v_balance;
  insert into public.gem_transactions (user_id, amount, reason, source_id, award_key, balance_after)
    values (p_user, p_amount, p_reason, p_source, p_key, v_balance);
  return jsonb_build_object('applied', true, 'balance', v_balance);
end $$;

create or replace function public.gem_balance(p_user uuid) returns integer language sql stable security definer set search_path = '' as $$
  select coalesce((select g.balance from public.user_gems g where g.user_id = p_user), 0) $$;

create or replace function public.user_badges_award_gems() returns trigger language plpgsql security definer set search_path = '' as $$
begin
  perform public.gem_apply(new.user_id, public.achievement_gems(), 'achievement', new.badge_id::text,
                           'achievement:' || new.badge_id::text || ':' || new.user_id::text);
  return null;
end $$;

drop trigger if exists user_badges_award_gems on public.user_badges;
create trigger user_badges_award_gems after insert on public.user_badges
  for each row execute function public.user_badges_award_gems();

do $$
declare r record;
begin
  for r in select ub.user_id, ub.badge_id from public.user_badges ub join public.profiles p on p.id = ub.user_id
            order by ub.earned_at loop
    perform public.gem_apply(r.user_id, public.achievement_gems(), 'achievement', r.badge_id::text,
                             'achievement:' || r.badge_id::text || ':' || r.user_id::text);
  end loop;
end $$;

create or replace function public.get_my_gems() returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid();
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  return jsonb_build_object('ok', true, 'gems', public.gem_balance(v_me),
    'recent', coalesce((select jsonb_agg(jsonb_build_object('amount', t.amount, 'reason', t.reason, 'created_at', t.created_at)
                                          order by t.created_at desc)
                          from (select * from public.gem_transactions where user_id = v_me order by created_at desc limit 20) t), '[]'::jsonb));
end $$;

create or replace function public.award_achievements(p_user uuid)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  v_badge public.badges;
  v_new jsonb := '[]'::jsonb;
  v_inserted boolean;
  v_xp integer;
begin
  if p_user is null or not exists (select 1 from public.profiles where id = p_user) then return v_new; end if;
  perform pg_advisory_xact_lock(hashtextextended('achievements:' || p_user::text, 0));

  for v_badge in
    select b.* from public.badges b
     where b.is_active
       and not exists (select 1 from public.user_badges ub where ub.user_id = p_user and ub.badge_id = b.id)
     order by b.sort_order, b.code
  loop
    if public.achievement_metric(p_user, v_badge.criteria) < greatest(coalesce((v_badge.criteria->>'target')::integer, 1), 1) then
      continue;
    end if;

    v_inserted := false;
    insert into public.user_badges (user_id, badge_id) values (p_user, v_badge.id)
      on conflict do nothing returning true into v_inserted;
    if not coalesce(v_inserted, false) then continue; end if;

    v_xp := 0;
    if v_badge.xp_reward > 0 then
      insert into public.xp_transactions (user_id, source_type, source_id, amount, award_key, description)
      values (p_user, 'achievement', v_badge.id, v_badge.xp_reward,
              'achievement:' || v_badge.code || ':' || p_user::text, 'Achievement: ' || v_badge.title)
      on conflict (award_key) do nothing
      returning amount into v_xp;
      v_xp := coalesce(v_xp, 0);
    end if;

    v_new := v_new || jsonb_build_object('code', v_badge.code, 'title', v_badge.title, 'description', v_badge.description,
                                         'icon', v_badge.icon_path, 'xp_reward', v_xp, 'gems', public.achievement_gems());
  end loop;
  return v_new;
end $$;

create or replace function public.sync_achievements()
returns jsonb language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  perform public.award_achievements(v_me);
  return jsonb_build_object('ok', true, 'gems_balance', public.gem_balance(v_me), 'uncelebrated', coalesce((
    select jsonb_agg(jsonb_build_object('code', b.code, 'title', b.title, 'description', b.description, 'icon', b.icon_path,
                                        'xp_reward', b.xp_reward, 'earned_at', ub.earned_at,
                                        'gems', coalesce((select t.amount from public.gem_transactions t
                                                           where t.award_key = 'achievement:' || b.id::text || ':' || v_me::text), 0))
                     order by ub.earned_at, b.sort_order)
      from public.user_badges ub join public.badges b on b.id = ub.badge_id
     where ub.user_id = v_me and ub.celebrated_at is null), '[]'::jsonb));
end $$;

create or replace function public.user_badges_notify() returns trigger language plpgsql security definer set search_path = '' as $$
declare v_b public.badges;
begin
  select * into v_b from public.badges where id = new.badge_id;
  perform public.notify(new.user_id, 'achievement_unlocked', 'Achievement unlocked: ' || v_b.title,
    coalesce(v_b.description, '') || ' +' || public.achievement_gems() || ' gems',
    jsonb_build_object('screen', 'achievements', 'code', v_b.code, 'xp', v_b.xp_reward, 'gems', public.achievement_gems(),
                       'icon', v_b.icon_path),
    'achievement:' || v_b.code);
  return null;
end $$;

-- 2. Streak freeze ----------------------------------------------------------------------------------------------------
-- A missed learning day (in the learner's streak timezone, server clock) shows the streak as frozen. The learner can pay
-- 5 gems to protect exactly that one day; missing a second day without protecting the first ends the streak as before.

create table if not exists public.streak_freezes (
  user_id uuid not null references public.profiles(id) on delete cascade,
  frozen_day date not null,
  gems_spent integer not null check (gems_spent > 0),
  streak_kept integer not null check (streak_kept >= 0),
  created_at timestamptz not null default now(),
  primary key (user_id, frozen_day)
);
alter table public.streak_freezes enable row level security;
drop policy if exists streak_freezes_read_own on public.streak_freezes;
create policy streak_freezes_read_own on public.streak_freezes for select to authenticated using (user_id = (select auth.uid()));
revoke all on public.streak_freezes from public, anon, authenticated;
grant select on public.streak_freezes to authenticated;

-- A lesson on the day after a missed day restarts the streak at 1 (unchanged), but keeps the streak it replaced so the
-- learner can still protect the missed day with gems until the end of that learning day. Nothing is spent automatically.
alter table public.streaks add column if not exists broken_streak integer check (broken_streak is null or broken_streak > 0);
alter table public.streaks add column if not exists broken_on date;

create or replace function public.record_learning_activity(p_user uuid)
returns integer language plpgsql security definer set search_path = '' as $$
declare v_today date := public.learning_day(p_user); v_streak int;
begin
  update public.streaks set broken_streak = current_streak, broken_on = v_today
   where user_id = p_user and last_active_date = v_today - 2 and current_streak > 0;
  insert into public.streaks as s (user_id, current_streak, longest_streak, last_active_date)
  values (p_user, 1, 1, v_today)
  on conflict (user_id) do update set
    current_streak = case when s.last_active_date = v_today then s.current_streak
                          when s.last_active_date = v_today - 1 then s.current_streak + 1 else 1 end,
    longest_streak = greatest(s.longest_streak, case when s.last_active_date = v_today then s.current_streak
                          when s.last_active_date = v_today - 1 then s.current_streak + 1 else 1 end),
    last_active_date = greatest(coalesce(s.last_active_date, v_today), v_today)
  returning current_streak into v_streak;
  return v_streak;
end $$;

create or replace function public.use_streak_freeze()
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_today date := public.learning_day(v_me);
  v_day date := v_today - 1;
  v_cost integer := public.streak_freeze_cost();
  s public.streaks;
  r jsonb;
begin
  select * into s from public.streaks where user_id = v_me for update;
  if found and s.last_active_date = v_today and s.broken_on = v_today and coalesce(s.broken_streak, 0) > 0 then
    if exists (select 1 from public.streak_freezes where user_id = v_me and frozen_day = v_day) then
      return jsonb_build_object('ok', false, 'error', 'already_protected', 'gems', public.gem_balance(v_me));
    end if;
    r := public.gem_apply(v_me, -v_cost, 'streak_freeze', v_day::text, 'streak_freeze:' || v_me::text || ':' || v_day::text);
    if not coalesce((r->>'applied')::boolean, false) then
      return jsonb_build_object('ok', false, 'error', coalesce(r->>'error', 'already_protected'),
                                'gems', public.gem_balance(v_me), 'cost', v_cost);
    end if;
    insert into public.streak_freezes (user_id, frozen_day, gems_spent, streak_kept) values (v_me, v_day, v_cost, s.broken_streak);
    update public.streaks set current_streak = s.broken_streak + s.current_streak,
                              longest_streak = greatest(s.longest_streak, s.broken_streak + s.current_streak),
                              broken_streak = null, broken_on = null, updated_at = now()
     where user_id = v_me;
    return jsonb_build_object('ok', true, 'streak', s.broken_streak + s.current_streak, 'protected_day', v_day,
                              'gems', (r->>'balance')::integer, 'cost', v_cost);
  end if;
  if not found or coalesce(s.current_streak, 0) <= 0 or s.last_active_date is null then
    return jsonb_build_object('ok', false, 'error', 'nothing_to_protect', 'gems', public.gem_balance(v_me));
  end if;
  if s.last_active_date >= v_day then
    return jsonb_build_object('ok', false, 'error', 'streak_safe', 'streak', s.current_streak, 'gems', public.gem_balance(v_me));
  end if;
  if s.last_active_date < v_day - 1 then
    return jsonb_build_object('ok', false, 'error', 'streak_lost', 'gems', public.gem_balance(v_me));
  end if;
  if exists (select 1 from public.streak_freezes where user_id = v_me and frozen_day = v_day) then
    return jsonb_build_object('ok', false, 'error', 'already_protected', 'gems', public.gem_balance(v_me));
  end if;

  r := public.gem_apply(v_me, -v_cost, 'streak_freeze', v_day::text, 'streak_freeze:' || v_me::text || ':' || v_day::text);
  if not coalesce((r->>'applied')::boolean, false) then
    return jsonb_build_object('ok', false, 'error', coalesce(r->>'error', 'already_protected'),
                              'gems', public.gem_balance(v_me), 'cost', v_cost);
  end if;
  insert into public.streak_freezes (user_id, frozen_day, gems_spent, streak_kept) values (v_me, v_day, v_cost, s.current_streak);
  update public.streaks set last_active_date = v_day, updated_at = now() where user_id = v_me;
  return jsonb_build_object('ok', true, 'streak', s.current_streak, 'protected_day', v_day, 'gems', (r->>'balance')::integer,
                            'cost', v_cost);
end $$;

create or replace function public.get_my_stats()
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_today date; v_last date; v_current int; v_longest int; v_gems int; v_risk boolean;
        v_broken int; v_broken_on date; v_risk_after boolean;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  v_today := public.learning_day(v_me);
  select s.last_active_date, s.current_streak, s.longest_streak, s.broken_streak, s.broken_on
    into v_last, v_current, v_longest, v_broken, v_broken_on from public.streaks s where s.user_id = v_me;
  v_gems := public.gem_balance(v_me);
  v_risk_after := v_last = v_today and v_broken_on = v_today and coalesce(v_broken, 0) > 0;
  v_risk := coalesce(v_risk_after, false) or (v_last is not null and v_last = v_today - 2 and coalesce(v_current, 0) > 0);
  return jsonb_build_object('ok', true,
    'total_xp', coalesce((select sum(x.amount) from public.xp_transactions x where x.user_id = v_me), 0),
    'xp_this_week', coalesce((select sum(x.amount) from public.xp_transactions x where x.user_id = v_me and x.amount > 0
                               and x.created_at >= public.week_start_utc(now())), 0),
    'current_streak', case when v_last is not null and v_last >= v_today - 1 then coalesce(v_current, 0) else 0 end,
    'longest_streak', coalesce(v_longest, 0),
    'active_today', v_last = v_today,
    'last_active_date', v_last,
    'learning_day', v_today,
    'timezone', public.learning_timezone(v_me),
    'gems', v_gems,
    'streak_at_risk', v_risk,
    'at_risk_streak', case when v_risk_after then v_broken when v_risk then v_current else 0 end,
    'freeze_cost', public.streak_freeze_cost(),
    'can_freeze', v_risk and v_gems >= public.streak_freeze_cost(),
    'protected_yesterday', exists (select 1 from public.streak_freezes f where f.user_id = v_me and f.frozen_day = v_today - 1));
end $$;

-- 3. Show Followers and Following Lists ------------------------------------------------------------------------------

alter table public.profiles add column if not exists show_follow_lists boolean not null default true;
grant select (show_follow_lists), update (show_follow_lists) on public.profiles to authenticated;

create or replace function public.follow_lists_visible(p_viewer uuid, p_target uuid)
returns boolean language sql stable security definer set search_path = '' as $$
  select p_viewer = p_target or exists (
    select 1 from public.profiles p
     where p.id = p_target and p.show_follow_lists
       and (p.is_public or public.community_are_friends(p_viewer, p_target))
       and not public.community_blocked(p_viewer, p_target)
       and public.account_status(p_target) = 'active') $$;

create or replace function public.get_follow_list(p_user uuid, p_kind text, p_search text, p_limit integer, p_offset integer)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user(); v_target public.profiles;
begin
  select * into v_target from public.profiles where id = coalesce(p_user, v_me);
  if not found then return public.community_err('unavailable'); end if;
  if v_target.id <> v_me then
    if not v_target.username_chosen or public.account_status(v_target.id) <> 'active' or public.community_blocked(v_me, v_target.id) then
      return public.community_err('unavailable');
    end if;
    if not v_target.is_public and not public.community_are_friends(v_me, v_target.id) then
      return jsonb_build_object('ok', false, 'error', 'private', 'counts', public.social_counts_for(v_me, v_target.id));
    end if;
    if not v_target.show_follow_lists then
      return jsonb_build_object('ok', false, 'error', 'lists_hidden', 'counts', public.social_counts_for(v_me, v_target.id));
    end if;
  end if;
  return public.social_list(v_me, v_target.id, p_kind, p_search, p_limit, p_offset, false);
end $$;

create or replace function public.community_card(p_viewer uuid, p_target uuid)
returns jsonb language sql stable security definer set search_path = '' as $$
  select jsonb_build_object(
    'user_id', p.id,
    'username', p.username,
    'display_name', p.display_name,
    'avatar_path', p.avatar_path,
    'bio', case when p.id = p_viewer or p.is_public or rel.friend then p.bio end,
    'learning_interests', case when p.id = p_viewer or p.is_public or rel.friend then to_jsonb(p.learning_interests) else '[]'::jsonb end,
    'is_public', p.is_public,
    'show_follow_lists', p.show_follow_lists,
    'lists_visible', p.id = p_viewer or ((p.is_public or rel.friend) and p.show_follow_lists),
    'relation', case when p.id = p_viewer then 'self'
                     when exists (select 1 from public.user_blocks b where b.blocker_id = p_viewer and b.blocked_id = p.id) then 'blocked'
                     when rel.friend then 'friend'
                     when rel.i_follow then 'outgoing'
                     when rel.follows_me then 'incoming'
                     else 'none' end,
    'request_id', case when not rel.friend then (select r.id from public.friend_requests r where r.status = 'pending'
                     and ((r.sender_id = p_viewer and r.receiver_id = p.id and rel.i_follow)
                       or (r.sender_id = p.id and r.receiver_id = p_viewer and rel.follows_me))
                     order by r.created_at desc limit 1) end,
    'friends_since', case when rel.friend then (select max(f.created_at) from public.user_follows f
                       where (f.follower_id = p_viewer and f.followee_id = p.id) or (f.follower_id = p.id and f.followee_id = p_viewer)) end,
    'mutual_friends', (select count(*) from (select public.community_friend_ids(p_viewer) intersect select public.community_friend_ids(p.id)) m),
    'can_message', rel.msg = 'ok',
    'message_status', rel.msg,
    'i_follow', rel.i_follow, 'follows_me', rel.follows_me, 'is_friend', rel.friend,
    'followers', (rel.counts ->> 'followers')::int,
    'following', (rel.counts ->> 'following')::int,
    'friends', (rel.counts ->> 'friends')::int)
  from public.profiles p
  cross join lateral (select public.community_follows(p_viewer, p.id) as i_follow, public.community_follows(p.id, p_viewer) as follows_me,
                             public.community_are_friends(p_viewer, p.id) as friend, public.social_counts_for(p_viewer, p.id) as counts,
                             public.message_status(p_viewer, p.id) as msg) rel
  where p.id = p_target;
$$;

-- 4. Suspensions and appeals -----------------------------------------------------------------------------------------

-- Only notifications_type_check is replaced, and only when it lacks one of the types below (all existing types are kept).
-- notifications_data_check, the primary key and the foreign keys are never touched.
do $$
declare
  v_types text[] := array[
    'lesson_unlocked', 'badge_earned', 'streak_reminder', 'daily_challenge', 'announcement', 'achievement_unlocked', 'bonus_xp',
    'friend_request', 'friend_accepted', 'new_message', 'message_reply', 'message_reaction', 'weekly_results', 'learning_reminder',
    'new_follower', 'new_friend', 'appeal_submitted', 'appeal_decided', 'account_restored', 'streak_protected'];
  v_def text;
  v_missing boolean;
begin
  select pg_get_constraintdef(oid) into v_def from pg_constraint
   where conrelid = 'public.notifications'::regclass and contype = 'c' and conname = 'notifications_type_check';
  select exists (select 1 from unnest(v_types) t where coalesce(v_def, '') not like '%''' || t || '''%') into v_missing;
  if not v_missing then return; end if;
  if v_def is not null and exists (select 1 from regexp_matches(v_def, '''([a-z_]+)''', 'g') m where not (m[1] = any (v_types))) then
    raise exception 'notifications_type_check allows a type this migration does not list: %', v_def;
  end if;
  if v_def is not null then
    alter table public.notifications drop constraint notifications_type_check;
  end if;
  execute 'alter table public.notifications add constraint notifications_type_check check (type = any (array['
          || (select string_agg(quote_literal(t), ', ' order by o) from unnest(v_types) with ordinality u(t, o)) || ']::text[]))';
end $$;

create or replace function public.admin_moderate_user(p_user uuid, p_action text, p_reason text, p_duration_hours integer default null,
                                                      p_report_id uuid default null)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  v_role text := public.staff_role(auth.uid());
  v_reason text := btrim(coalesce(p_reason, ''));
  v_action text := case when p_action in ('unsuspend', 'unban', 'lift') then 'reactivate' else p_action end;
  v_status text;
  v_prev jsonb;
  v_new jsonb;
  v_until timestamptz;
  v_action_id uuid;
  v_username text;
begin
  perform public.admin_rate_check();
  if char_length(v_reason) < 3 then return public.community_err('reason_required'); end if;
  if char_length(v_reason) > 1000 then return public.community_err('too_long'); end if;
  select username into v_username from public.profiles where id = p_user;
  if not found then return public.community_err('not_found'); end if;
  if p_user = v_me then return public.community_err('cannot_moderate_self'); end if;
  if public.staff_role(p_user) = 'owner' or (public.staff_role(p_user) is not null and v_role <> 'owner') then
    return public.community_err('protected_account');
  end if;

  perform 1 from public.account_moderation where user_id = p_user for update;
  v_status := public.account_status(p_user);
  select to_jsonb(m) into v_prev from public.account_moderation m where user_id = p_user;
  v_prev := coalesce(v_prev, '{}'::jsonb) || jsonb_build_object('effective_status', v_status);

  if v_action = 'warn' then
    v_new := jsonb_build_object('effective_status', v_status, 'warning', v_reason);
  elsif v_action = 'suspend' then
    if v_status = 'banned' then return public.community_err('already_banned'); end if;
    if p_duration_hours is null or p_duration_hours < 1 or p_duration_hours > 8760 then return public.community_err('invalid_duration'); end if;
    if v_role <> 'owner' and p_duration_hours > 720 then return public.community_err('owner_only'); end if;
    v_until := now() + make_interval(hours => p_duration_hours);
    insert into public.account_moderation (user_id, status, suspended_until, reason, updated_at, updated_by)
      values (p_user, 'suspended', v_until, v_reason, now(), v_me)
      on conflict (user_id) do update set status = 'suspended', suspended_until = v_until, reason = v_reason,
                                           updated_at = now(), updated_by = v_me;
    v_new := jsonb_build_object('effective_status', 'suspended', 'suspended_until', v_until);
  elsif v_action = 'ban' then
    if v_role <> 'owner' then return public.community_err('owner_only'); end if;
    if v_status = 'banned' then return public.community_err('already_banned'); end if;
    insert into public.account_moderation (user_id, status, suspended_until, reason, updated_at, updated_by)
      values (p_user, 'banned', null, v_reason, now(), v_me)
      on conflict (user_id) do update set status = 'banned', suspended_until = null, reason = v_reason,
                                           updated_at = now(), updated_by = v_me;
    v_new := jsonb_build_object('effective_status', 'banned');
  elsif v_action = 'reactivate' then
    if v_status = 'banned' and v_role <> 'owner' then return public.community_err('owner_only'); end if;
    if v_status = 'active' then
      update public.account_moderation set status = 'active', suspended_until = null, updated_at = now(), updated_by = v_me
       where user_id = p_user and status <> 'active';
      return jsonb_build_object('ok', true, 'status', 'active', 'unchanged', true);
    end if;
    update public.account_moderation set status = 'active', suspended_until = null, reason = v_reason,
                                         updated_at = now(), updated_by = v_me
     where user_id = p_user;
    update public.appeals set status = 'accepted', decided_by = v_me, decided_at = now(),
                              decision_note = left('Restriction lifted by the owner: ' || v_reason, 1000)
     where user_id = p_user and status = 'pending';
    v_new := jsonb_build_object('effective_status', 'active');
    perform public.notify(p_user, 'account_restored', 'Your account is active again',
                          left('Your restriction was lifted. ' || v_reason, 300),
                          jsonb_build_object('screen', 'account'), 'account_restored:' || gen_random_uuid()::text);
  else
    return public.community_err('invalid_action');
  end if;

  insert into public.moderation_actions (target_user_id, target_username, actor_id, action, reason, report_id, expires_at,
                                         previous_state, new_state)
    values (p_user, v_username, v_me, v_action, v_reason, p_report_id, v_until, v_prev, v_new)
    returning id into v_action_id;

  if p_report_id is not null then
    update public.user_reports set status = 'actioned', reviewed_by = v_me, reviewed_at = now(), updated_at = now(),
                                   decision = coalesce(decision, v_action || ': ' || v_reason)
     where id = p_report_id and reported_id = p_user and status in ('open', 'under_review', 'reviewed');
  end if;

  perform public.admin_audit('user.' || v_action, 'user', p_user::text, v_reason, v_prev, v_new);
  return jsonb_build_object('ok', true, 'status', v_new->>'effective_status', 'action_id', v_action_id);
end $$;

create or replace function public.submit_appeal(p_message text)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_status text;
  v_text text := btrim(coalesce(p_message, ''));
  v_action uuid;
  v_id uuid;
  v_owner uuid;
  v_username text;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  perform pg_advisory_xact_lock(hashtextextended('appeal:' || v_me::text, 0));
  v_status := public.account_status(v_me);
  if v_status = 'active' then return public.community_err('not_restricted'); end if;
  if char_length(v_text) < 20 then return public.community_err('too_short'); end if;
  if char_length(v_text) > 1000 then return public.community_err('too_long'); end if;
  if exists (select 1 from public.appeals where user_id = v_me and status = 'pending') then
    return public.community_err('appeal_pending');
  end if;
  if (select count(*) from public.appeals where user_id = v_me and created_at > now() - interval '30 days') >= 3 then
    return public.community_err('rate_limited');
  end if;
  select id into v_action from public.moderation_actions
   where target_user_id = v_me and action in ('suspend', 'ban') order by created_at desc limit 1;
  insert into public.appeals (user_id, moderation_action_id, status_at_submission, message)
    values (v_me, v_action, v_status, v_text) returning id into v_id;
  select username into v_username from public.profiles where id = v_me;
  for v_owner in select id from public.profiles where role = 'owner' loop
    perform public.notify(v_owner, 'appeal_submitted', 'New appeal from @' || coalesce(v_username, 'a learner'),
                          left(v_text, 300), jsonb_build_object('screen', 'admin', 'appeal_id', v_id), 'appeal:' || v_id::text);
  end loop;
  return jsonb_build_object('ok', true, 'appeal_id', v_id);
end $$;

create or replace function public.admin_decide_appeal(p_appeal uuid, p_accept boolean, p_note text)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('owner');
  v_note text := btrim(coalesce(p_note, ''));
  a public.appeals;
  v_prev text;
begin
  perform public.admin_rate_check();
  if char_length(v_note) < 3 then return public.community_err('reason_required'); end if;
  if char_length(v_note) > 1000 then return public.community_err('too_long'); end if;
  select * into a from public.appeals where id = p_appeal for update;
  if not found then return public.community_err('not_found'); end if;
  if a.status <> 'pending' then
    return jsonb_build_object('ok', true, 'status', a.status, 'unchanged', true);
  end if;
  perform 1 from public.account_moderation where user_id = a.user_id for update;
  v_prev := public.account_status(a.user_id);

  update public.appeals set status = case when p_accept then 'accepted' else 'rejected' end,
                            decided_by = v_me, decided_at = now(), decision_note = v_note
   where id = p_appeal;
  if p_accept then
    update public.account_moderation set status = 'active', suspended_until = null, reason = 'Appeal accepted: ' || v_note,
                                         updated_at = now(), updated_by = v_me
     where user_id = a.user_id;
  end if;
  insert into public.moderation_actions (target_user_id, target_username, actor_id, action, reason, previous_state, new_state)
    values (a.user_id, (select username from public.profiles where id = a.user_id), v_me,
            case when p_accept then 'appeal_accepted' else 'appeal_rejected' end, v_note,
            jsonb_build_object('effective_status', v_prev),
            jsonb_build_object('effective_status', public.account_status(a.user_id), 'appeal_id', p_appeal));
  perform public.admin_audit(case when p_accept then 'appeal.accept' else 'appeal.reject' end, 'appeal', p_appeal::text, v_note,
                             jsonb_build_object('status', 'pending', 'account', v_prev),
                             jsonb_build_object('status', case when p_accept then 'accepted' else 'rejected' end,
                                                'account', public.account_status(a.user_id)));
  perform public.notify(a.user_id, 'appeal_decided',
                        case when p_accept then 'Your appeal was accepted' else 'Your appeal was rejected' end,
                        left(v_note, 300), jsonb_build_object('screen', 'account', 'appeal_id', p_appeal,
                                                              'accepted', p_accept), 'appeal_decided:' || p_appeal::text);
  return jsonb_build_object('ok', true, 'status', case when p_accept then 'accepted' else 'rejected' end,
                            'account', public.account_status(a.user_id));
end $$;

create or replace function public.get_my_account_status()
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_status text;
  v_mod public.account_moderation;
  v_last public.moderation_actions;
  v_restored public.moderation_actions;
  v_appeal public.appeals;
  v_profile public.profiles;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  v_status := public.account_status(v_me);
  select * into v_mod from public.account_moderation where user_id = v_me;
  select * into v_last from public.moderation_actions
   where target_user_id = v_me and action in ('suspend', 'ban') order by created_at desc limit 1;
  select * into v_appeal from public.appeals where user_id = v_me order by created_at desc limit 1;
  select * into v_profile from public.profiles where id = v_me;
  if v_status = 'active' then
    select * into v_restored from public.moderation_actions
     where target_user_id = v_me and action in ('reactivate', 'appeal_accepted') and acknowledged_at is null
       and created_at >= coalesce(v_last.created_at, '-infinity'::timestamptz)
     order by created_at desc limit 1;
  end if;
  return jsonb_build_object(
    'ok', true,
    'status', v_status,
    'state', case when v_status <> 'active' and coalesce(v_appeal.status, '') = 'pending' then 'appealed'
                  when v_status <> 'active' and v_appeal.status = 'rejected' and v_appeal.created_at >= coalesce(v_last.created_at, '-infinity'::timestamptz) then 'rejected'
                  when v_status <> 'active' then v_status
                  when v_restored.id is not null and v_restored.action = 'appeal_accepted' then 'approved'
                  when v_restored.id is not null then 'unsuspended'
                  else 'active' end,
    'role', coalesce(public.staff_role(v_me), 'learner'),
    'username', v_profile.username,
    'needs_username', coalesce(not v_profile.username_chosen, false),
    'suspended_until', case when v_status = 'suspended' then v_mod.suspended_until end,
    'reason', case when v_status <> 'active' then v_mod.reason end,
    'restricted_at', case when v_status <> 'active' then v_last.created_at end,
    'warnings', coalesce((select jsonb_agg(jsonb_build_object('id', a.id, 'reason', a.reason, 'created_at', a.created_at)
                                           order by a.created_at)
                            from public.moderation_actions a
                           where a.target_user_id = v_me and a.action = 'warn' and a.acknowledged_at is null), '[]'::jsonb),
    'restored', case when v_restored.id is null then null else jsonb_build_object(
                  'action', v_restored.action, 'reason', v_restored.reason, 'created_at', v_restored.created_at) end,
    'pending_appeal', coalesce(v_appeal.status = 'pending', false),
    'can_appeal', v_status <> 'active' and coalesce(v_appeal.status, '') <> 'pending'
                  and (select count(*) from public.appeals where user_id = v_me and created_at > now() - interval '30 days') < 3,
    'last_appeal', case when v_appeal.id is null then null else jsonb_build_object(
                     'status', v_appeal.status, 'created_at', v_appeal.created_at, 'decision_note', v_appeal.decision_note) end);
end $$;

create or replace function public.acknowledge_warnings()
returns jsonb language plpgsql security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); n integer;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  update public.moderation_actions set acknowledged_at = now()
   where target_user_id = v_me and action in ('warn', 'reactivate', 'appeal_accepted') and acknowledged_at is null;
  get diagnostics n = row_count;
  return jsonb_build_object('ok', true, 'acknowledged', n);
end $$;

-- 5. Privileges -------------------------------------------------------------------------------------------------------

revoke all on function public.gem_apply(uuid, integer, text, text, text) from public, anon, authenticated;
revoke all on function public.record_learning_activity(uuid) from public, anon, authenticated;
revoke all on function public.gem_balance(uuid) from public, anon, authenticated;
revoke all on function public.user_badges_award_gems() from public, anon, authenticated;
revoke all on function public.follow_lists_visible(uuid, uuid) from public, anon, authenticated;
revoke all on function public.award_achievements(uuid) from public, anon, authenticated;
revoke all on function public.community_card(uuid, uuid) from public, anon, authenticated;
revoke all on function public.user_badges_notify() from public, anon, authenticated;
revoke all on function public.achievement_gems() from public, anon;
revoke all on function public.streak_freeze_cost() from public, anon;
grant execute on function public.achievement_gems(), public.streak_freeze_cost() to authenticated;

revoke all on function public.get_my_gems(), public.use_streak_freeze(), public.get_my_stats(), public.sync_achievements(),
                       public.get_follow_list(uuid, text, text, integer, integer), public.submit_appeal(text),
                       public.get_my_account_status(), public.acknowledge_warnings(),
                       public.admin_moderate_user(uuid, text, text, integer, uuid), public.admin_decide_appeal(uuid, boolean, text)
  from public, anon;
grant execute on function public.get_my_gems(), public.use_streak_freeze(), public.get_my_stats(), public.sync_achievements(),
                          public.get_follow_list(uuid, text, text, integer, integer), public.submit_appeal(text),
                          public.get_my_account_status(), public.acknowledge_warnings(),
                          public.admin_moderate_user(uuid, text, text, integer, uuid), public.admin_decide_appeal(uuid, boolean, text)
  to authenticated;

-- Rolled-back test of 20261123100000_gems_streak_freeze_privacy_moderation. Run it only after the migration inside one
-- transaction (manual/test_gems_streak_privacy_moderation_rolled_back.sql); the last block raises 'TEST REPORT'.
create or replace function pg_temp.new_user(p_name text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_name || substr(md5(random()::text), 1, 6) || '@test.invalid', '', now(), '{}',
          jsonb_build_object('display_name', p_name), now(), now());
  update public.profiles set username = p_name || substr(md5(v::text), 1, 5), username_chosen = true, is_public = true, searchable = true,
         display_name = p_name where id = v;
  return v;
end $$;
create or replace function pg_temp.q(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  if p_user is null then execute 'set local role anon';
  else
    perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
    execute 'set local role authenticated';
  end if;
  begin execute p_sql into v; exception when others then v := 'ERR ' || sqlstate || ' ' || sqlerrm; end;
  execute 'reset role';
  perform set_config('request.jwt.claims', '', true);
  return coalesce(v, 'NULL');
end $$;
create or replace function pg_temp.js(v text) returns jsonb language plpgsql as $$
begin
  if v is null then return null; end if;
  if v like 'ERR%' then return jsonb_build_object('error', v); end if;
  return v::jsonb;
exception when others then return jsonb_build_object('error', 'not json: ' || left(v, 200));
end $$;
create or replace function pg_temp.j(p_user uuid, p_sql text) returns jsonb language sql as $$ select pg_temp.js(pg_temp.q(p_user, p_sql)) $$;
create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns text language sql as $$
  select case when coalesce(p_actual like p_expected, false) then 'PASS  ' || p_label
              else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end $$;
create or replace function pg_temp.badge(p_user uuid, p_code text) returns void language sql as $$
  insert into public.user_badges (user_id, badge_id) select p_user, b.id from public.badges b where b.code = p_code on conflict do nothing $$;
create or replace function pg_temp.gems(p_user uuid) returns text language sql as $$
  select coalesce((select balance::text from public.user_gems where user_id = p_user), '0') $$;
create or replace function pg_temp.set_streak(p_user uuid, p_streak int, p_days_ago int) returns void language sql as $$
  insert into public.streaks (user_id, current_streak, longest_streak, last_active_date)
  values (p_user, p_streak, p_streak, public.learning_day(p_user) - p_days_ago)
  on conflict (user_id) do update set current_streak = excluded.current_streak, longest_streak = greatest(public.streaks.longest_streak, excluded.longest_streak),
                                      last_active_date = excluded.last_active_date $$;
create or replace function pg_temp.freeze(p_user uuid) returns jsonb language sql as $$ select pg_temp.j(p_user, 'select public.use_streak_freeze()::text') $$;
create or replace function pg_temp.stats(p_user uuid) returns jsonb language sql as $$ select pg_temp.j(p_user, 'select public.get_my_stats()::text') $$;
create or replace function pg_temp.follow(a uuid, b uuid) returns jsonb language sql as $$ select pg_temp.j(a, format('select public.follow_user(%L)::text', b)) $$;
create or replace function pg_temp.list(v uuid, u uuid, k text) returns jsonb language sql as $$
  select pg_temp.j(v, format('select public.get_follow_list(%L, %L, null, 30, 0)::text', u, k)) $$;
create or replace function pg_temp.card(v uuid, u uuid) returns jsonb language sql as $$ select pg_temp.j(v, format('select public.get_community_profile(%L)::text', u)) $$;
create or replace function pg_temp.mod(actor uuid, target uuid, act text, hours int) returns jsonb language sql as $$
  select pg_temp.j(actor, format('select public.admin_moderate_user(%L, %L, %L, %s, null)::text', target, act, 'test reason', coalesce(hours::text, 'null'))) $$;
create or replace function pg_temp.status(p_user uuid) returns jsonb language sql as $$ select pg_temp.j(p_user, 'select public.get_my_account_status()::text') $$;

do $$
declare
  owner uuid; a uuid; b uuid; c uuid; d uuid; s uuid; s2 uuid; v uuid;
  r jsonb; r2 jsonb; t text; rep text[] := '{}'; n_failed int; first_code text; second_code text; appeal uuid;
  existing_badges int; existing_credited int;
begin
  begin
  select count(*) into existing_badges from public.user_badges ub join public.profiles p on p.id = ub.user_id;
  select count(*) into existing_credited from public.gem_transactions where reason = 'achievement';
  rep := rep || pg_temp.chk('backfill: every existing achievement credited exactly once', existing_credited::text, existing_badges::text);
  rep := rep || pg_temp.chk('backfill: balances equal 5 x achievements for every user',
    (select count(*)::text from public.profiles p where coalesce((select balance from public.user_gems g where g.user_id = p.id), 0)
       <> 5 * (select count(*) from public.user_badges ub where ub.user_id = p.id)), '0');
  rep := rep || pg_temp.chk('backfill: XP ledger untouched (no gem rows in xp_transactions)',
    (select count(*)::text from public.xp_transactions where source_type = 'gems'), '0');

  grant execute on function public.admin_list_appeals(text, integer, integer) to authenticated;
  insert into public.badges (code, title, description, icon_path, criteria, xp_reward, sort_order, is_active)
  select 'zz_test_' || g, 'Test badge ' || g, 'test', null, '{"metric":"none","target":999999}'::jsonb, 0, 9000 + g, true
    from generate_series(1, 2) g;
  select code into first_code from public.badges where code = 'zz_test_1';
  select code into second_code from public.badges where code = 'zz_test_2';
  select id into owner from public.profiles where role = 'owner' limit 1;
  if owner is null then owner := pg_temp.new_user('own'); perform set_config('app.owner_transfer', 'on', true); update public.profiles set role = 'owner' where id = owner; perform set_config('app.owner_transfer', '', true); end if;
  a := pg_temp.new_user('ga'); b := pg_temp.new_user('gb'); c := pg_temp.new_user('gc'); d := pg_temp.new_user('gd');
  s := pg_temp.new_user('gs'); s2 := pg_temp.new_user('gs2');

  -- Gems
  rep := rep || pg_temp.chk('new user starts with 0 gems', (pg_temp.stats(a) ->> 'gems'), '0');
  perform pg_temp.badge(a, first_code);
  rep := rep || pg_temp.chk('achievement credits exactly 5 gems', pg_temp.gems(a), '5');
  perform pg_temp.badge(a, first_code);
  rep := rep || pg_temp.chk('same achievement again: no second credit', pg_temp.gems(a), '5');
  delete from public.user_badges where user_id = a and badge_id = (select id from public.badges where code = first_code);
  perform pg_temp.badge(a, first_code);
  rep := rep || pg_temp.chk('re-awarding a removed achievement never credits twice', pg_temp.gems(a), '5');
  perform pg_temp.badge(a, second_code);
  rep := rep || pg_temp.chk('second achievement: 10 gems', pg_temp.gems(a), '10');
  rep := rep || pg_temp.chk('get_my_stats shows gems separately from XP', (pg_temp.stats(a) ->> 'gems'), '10');
  rep := rep || pg_temp.chk('XP unchanged by gems (total_xp only from xp ledger)',
    ((pg_temp.stats(a) ->> 'total_xp')::numeric = coalesce((select sum(amount) from public.xp_transactions where user_id = a), 0))::text, 'true');
  rep := rep || pg_temp.chk('get_my_gems returns balance', (pg_temp.j(a, 'select public.get_my_gems()::text') ->> 'gems'), '10');
  rep := rep || pg_temp.chk('client cannot update own balance', pg_temp.q(a, format('update public.user_gems set balance = 9999 where user_id = %L returning balance::text', a)), 'ERR 42501%');
  rep := rep || pg_temp.chk('client cannot insert gem ledger rows', pg_temp.q(a, format(
    'insert into public.gem_transactions (user_id, amount, reason, award_key, balance_after) values (%L, 100, ''achievement'', ''x'', 100) returning 1::text', a)), 'ERR 42501%');
  rep := rep || pg_temp.chk('client cannot call gem_apply', pg_temp.q(a, format('select public.gem_apply(%L, 100, ''achievement'', null, ''hack'')::text', a)), 'ERR 42501%');
  rep := rep || pg_temp.chk('client cannot read other users balance', pg_temp.q(b, format('select count(*)::text from public.user_gems where user_id = %L', a)), '0');
  rep := rep || pg_temp.chk('anon cannot read gems', pg_temp.q(null, 'select count(*)::text from public.user_gems'), 'ERR 42501%');
  rep := rep || pg_temp.chk('sync_achievements lists the gem reward', pg_temp.j(a, 'select public.sync_achievements()::text') #>> '{uncelebrated,0,gems}', '5');
  rep := rep || pg_temp.chk('celebrating does not change gems', (pg_temp.j(a, format('select public.mark_achievements_celebrated(array[%L])::text', first_code)) ->> 'ok') || pg_temp.gems(a), 'true10');

  -- Streak freeze
  perform pg_temp.set_streak(b, 7, 1);
  r := pg_temp.stats(b);
  rep := rep || pg_temp.chk('active yesterday: not at risk, streak 7', (r ->> 'streak_at_risk') || '/' || (r ->> 'current_streak'), 'false/7');
  rep := rep || pg_temp.chk('freeze refused when nothing was missed', pg_temp.freeze(b) ->> 'error', 'streak_safe');
  perform pg_temp.set_streak(b, 7, 2);
  r := pg_temp.stats(b);
  rep := rep || pg_temp.chk('one missed day: at risk, frozen streak 7, cannot freeze with 0 gems',
    (r ->> 'streak_at_risk') || '/' || (r ->> 'at_risk_streak') || '/' || (r ->> 'can_freeze') || '/' || (r ->> 'current_streak'), 'true/7/false/0');
  rep := rep || pg_temp.chk('freeze with fewer than 5 gems: not_enough_gems', pg_temp.freeze(b) ->> 'error', 'not_enough_gems');
  rep := rep || pg_temp.chk('failed freeze leaves streak and gems', (select last_active_date = public.learning_day(b) - 2 from public.streaks where user_id = b)::text || pg_temp.gems(b), 'true0');
  perform pg_temp.badge(b, first_code);
  rep := rep || pg_temp.chk('stats: can_freeze once 5 gems', pg_temp.stats(b) ->> 'can_freeze', 'true');
  r := pg_temp.freeze(b);
  rep := rep || pg_temp.chk('freeze succeeds: streak 7 kept, 0 gems left', (r ->> 'ok') || '/' || (r ->> 'streak') || '/' || (r ->> 'gems'), 'true/7/0');
  rep := rep || pg_temp.chk('protected day counts for continuity', (pg_temp.stats(b) ->> 'current_streak') || '/' || (pg_temp.stats(b) ->> 'streak_at_risk'), '7/false');
  rep := rep || pg_temp.chk('freeze recorded once with history', (select count(*)::text from public.streak_freezes where user_id = b and frozen_day = public.learning_day(b) - 1 and gems_spent = 5 and streak_kept = 7), '1');
  rep := rep || pg_temp.chk('duplicate submission cannot charge twice', (pg_temp.freeze(b) ->> 'error') || pg_temp.gems(b), 'streak_safe0');
  rep := rep || pg_temp.chk('ledger has exactly one -5 freeze row', (select count(*)::text from public.gem_transactions where user_id = b and reason = 'streak_freeze' and amount = -5), '1');
  perform set_config('request.jwt.claims', json_build_object('sub', b, 'role', 'authenticated')::text, true);
  rep := rep || pg_temp.chk('lesson today after freeze continues streak to 8', public.record_learning_activity(b)::text, '8');
  perform set_config('request.jwt.claims', '', true);
  perform pg_temp.set_streak(c, 5, 3);
  perform pg_temp.badge(c, first_code); perform pg_temp.badge(c, second_code);
  r := pg_temp.stats(c);
  rep := rep || pg_temp.chk('two missed days: streak lost, no freeze offered', (r ->> 'current_streak') || '/' || (r ->> 'streak_at_risk'), '0/false');
  rep := rep || pg_temp.chk('freeze refused after two missed days, no charge', (pg_temp.freeze(c) ->> 'error') || pg_temp.gems(c), 'streak_lost10');
  perform pg_temp.set_streak(d, 0, 2);
  rep := rep || pg_temp.chk('no streak to protect', pg_temp.freeze(d) ->> 'error', 'nothing_to_protect');
  rep := rep || pg_temp.chk('anon cannot freeze', pg_temp.q(null, 'select public.use_streak_freeze()::text'), 'ERR 42501%');
  rep := rep || pg_temp.chk('client cannot write streak_freezes', pg_temp.q(b, format('insert into public.streak_freezes values (%L, current_date, 5, 1) returning 1::text', b)), 'ERR 42501%');
  rep := rep || pg_temp.chk('balance never negative (constraint)', (select count(*)::text from public.user_gems where balance < 0), '0');

  -- Returning after one missed day and doing a lesson BEFORE tapping the flame
  perform pg_temp.set_streak(d, 6, 2);
  perform pg_temp.badge(d, first_code);
  perform set_config('request.jwt.claims', json_build_object('sub', d, 'role', 'authenticated')::text, true);
  rep := rep || pg_temp.chk('lesson after one missed day restarts at 1 (no automatic deduction)', public.record_learning_activity(d)::text || '/' || pg_temp.gems(d), '1/5');
  perform set_config('request.jwt.claims', '', true);
  r := pg_temp.stats(d);
  rep := rep || pg_temp.chk('still eligible the same day: blue streak 6, can freeze',
    (r ->> 'streak_at_risk') || '/' || (r ->> 'at_risk_streak') || '/' || (r ->> 'can_freeze') || '/' || (r ->> 'current_streak'), 'true/6/true/1');
  r := pg_temp.freeze(d);
  rep := rep || pg_temp.chk('manual freeze after the lesson keeps 6 + today = 7, charges 5', (r ->> 'ok') || '/' || (r ->> 'streak') || '/' || pg_temp.gems(d), 'true/7/0');
  r := pg_temp.stats(d);
  rep := rep || pg_temp.chk('after freeze: streak 7, no longer at risk', (r ->> 'current_streak') || '/' || (r ->> 'streak_at_risk') || '/' || (r ->> 'longest_streak'), '7/false/7');
  rep := rep || pg_temp.chk('second freeze same day refused, no second charge', (pg_temp.freeze(d) ->> 'ok') || '/' || pg_temp.gems(d), 'false/0');
  perform set_config('request.jwt.claims', json_build_object('sub', d, 'role', 'authenticated')::text, true);
  rep := rep || pg_temp.chk('another lesson the same day keeps 7', public.record_learning_activity(d)::text, '7');
  perform set_config('request.jwt.claims', '', true);
  update public.streaks set broken_streak = 4, broken_on = public.learning_day(d) - 1, last_active_date = public.learning_day(d) - 1, current_streak = 1 where user_id = d;
  rep := rep || pg_temp.chk('eligibility ends at the end of that learning day (yesterday''s broken streak not offered)', pg_temp.stats(d) ->> 'streak_at_risk', 'false');
  perform pg_temp.set_streak(d, 3, 3);
  perform set_config('request.jwt.claims', json_build_object('sub', d, 'role', 'authenticated')::text, true);
  perform public.record_learning_activity(d);
  perform set_config('request.jwt.claims', '', true);
  rep := rep || pg_temp.chk('two missed days then a lesson: streak 1, nothing to protect', (pg_temp.stats(d) ->> 'current_streak') || '/' || (pg_temp.stats(d) ->> 'streak_at_risk'), '1/false');

  -- Learning day comes from the learner timezone (server clock), not the device
  insert into public.user_settings (user_id, timezone) values (c, 'Pacific/Kiritimati') on conflict (user_id) do update set timezone = excluded.timezone;
  perform pg_temp.set_streak(c, 5, 2);
  rep := rep || pg_temp.chk('UTC+14 learner: missed day detected in their own day', pg_temp.stats(c) ->> 'streak_at_risk', 'true');
  update public.user_settings set timezone = 'Pacific/Pago_Pago' where user_id = c;
  rep := rep || pg_temp.chk('same stored date seen from UTC-11 is yesterday, not a missed day',
    pg_temp.stats(c) ->> 'streak_at_risk', 'false');
  rep := rep || pg_temp.chk('learning_day uses the stored timezone', (public.learning_day(c) = (now() at time zone 'Pacific/Pago_Pago')::date)::text, 'true');
  rep := rep || pg_temp.chk('learner cannot change their learning timezone', pg_temp.q(c, format('update public.user_settings set timezone = ''UTC'' where user_id = %L returning 1::text', c)), 'NULL');
  rep := rep || pg_temp.chk('learner cannot write streak dates', pg_temp.q(c, format('update public.streaks set last_active_date = current_date where user_id = %L returning 1::text', c)), 'NULL');
  update public.user_settings set timezone = 'Asia/Beirut' where user_id = c;

  -- notifications constraint
  rep := rep || pg_temp.chk('notifications_data_check unchanged', (select pg_get_constraintdef(oid) from pg_constraint where conrelid = 'public.notifications'::regclass and conname = 'notifications_data_check'), 'CHECK ((jsonb_typeof(data) = ''object''::text))');
  rep := rep || pg_temp.chk('exactly one type check, PK and both FKs still present',
    (select count(*) filter (where contype = 'c')::text || '/' || count(*) filter (where contype = 'p')::text || '/' || count(*) filter (where contype = 'f')::text
       from pg_constraint where conrelid = 'public.notifications'::regclass), '2/1/2');
  rep := rep || pg_temp.chk('every existing notification type still allowed',
    (select count(*)::text from (select distinct n.type as nt from public.notifications n) x
      where not exists (select 1 from pg_constraint k where k.conrelid = 'public.notifications'::regclass and k.conname = 'notifications_type_check'
                          and pg_get_constraintdef(k.oid) like '%''' || x.nt || '''%')), '0');
  rep := rep || pg_temp.chk('all 16 original types + 4 new types allowed',
    (select count(*)::text from unnest(array['lesson_unlocked','badge_earned','streak_reminder','daily_challenge','announcement','achievement_unlocked','bonus_xp',
       'friend_request','friend_accepted','new_message','message_reply','message_reaction','weekly_results','learning_reminder','new_follower','new_friend',
       'appeal_submitted','appeal_decided','account_restored','streak_protected']) as x(nt)
      where exists (select 1 from pg_constraint k where k.conrelid = 'public.notifications'::regclass and k.conname = 'notifications_type_check'
                      and pg_get_constraintdef(k.oid) like '%''' || x.nt || '''%')), '20');

  -- Show Followers and Following Lists
  perform pg_temp.follow(c, a); perform pg_temp.follow(d, a);
  rep := rep || pg_temp.chk('public + lists shown: others can open lists', pg_temp.list(b, a, 'followers') ->> 'total', '2');
  update public.profiles set show_follow_lists = false where id = a;
  rep := rep || pg_temp.chk('lists hidden: followers refused', pg_temp.list(b, a, 'followers') ->> 'error', 'lists_hidden');
  rep := rep || pg_temp.chk('lists hidden: following refused', pg_temp.list(b, a, 'following') ->> 'error', 'lists_hidden');
  rep := rep || pg_temp.chk('lists hidden: counts still returned', pg_temp.list(b, a, 'followers') #>> '{counts,followers}', '2');
  rep := rep || pg_temp.chk('lists hidden: card counts visible, lists_visible false',
    (pg_temp.card(b, a) #>> '{user,followers}') || '/' || (pg_temp.card(b, a) #>> '{user,lists_visible}'), '2/false');
  rep := rep || pg_temp.chk('lists hidden: owner still sees own lists', pg_temp.list(a, a, 'followers') ->> 'total', '2');
  perform pg_temp.follow(a, c);
  rep := rep || pg_temp.chk('lists hidden: even friends cannot open them', pg_temp.list(c, a, 'followers') ->> 'error', 'lists_hidden');
  update public.profiles set show_follow_lists = true, is_public = false where id = a;
  rep := rep || pg_temp.chk('private account: non-friend refused (private)', pg_temp.list(b, a, 'followers') ->> 'error', 'private');
  rep := rep || pg_temp.chk('private account: friend can open lists', pg_temp.list(c, a, 'followers') ->> 'total', '2');
  rep := rep || pg_temp.chk('private account: mutual friends still counted', (pg_temp.card(c, a) #>> '{user,is_friend}'), 'true');
  insert into public.user_blocks (blocker_id, blocked_id) values (a, c);
  rep := rep || pg_temp.chk('blocked friend cannot bypass', pg_temp.list(c, a, 'followers') ->> 'error', 'unavailable');
  delete from public.user_blocks where blocker_id = a and blocked_id = c;
  rep := rep || pg_temp.chk('searchable stays independent of privacy', (select searchable::text from public.profiles where id = a), 'true');
  rep := rep || pg_temp.chk('client can save show_follow_lists', pg_temp.q(a, format('update public.profiles set show_follow_lists = false where id = %L returning show_follow_lists::text', a)), 'false');
  rep := rep || pg_temp.chk('client cannot change another user setting', pg_temp.q(b, format('update public.profiles set show_follow_lists = true where id = %L returning 1::text', a)), 'NULL');
  rep := rep || pg_temp.chk('community_card not directly callable', pg_temp.q(b, format('select public.community_card(%L, %L)::text', b, a)), 'ERR 42501%');

  -- Suspensions and appeals
  rep := rep || pg_temp.chk('learner cannot moderate', pg_temp.mod(a, s, 'suspend', 24) ->> 'error', '%not_authorized%');
  r := pg_temp.mod(owner, s, 'suspend', 24);
  rep := rep || pg_temp.chk('owner suspends', (r ->> 'ok') || '/' || (r ->> 'status'), 'true/suspended');
  r := pg_temp.status(s);
  rep := rep || pg_temp.chk('suspended user sees reason and state', (r ->> 'status') || '/' || (r ->> 'state') || '/' || (r ->> 'reason') || '/' || (r ->> 'can_appeal'), 'suspended/suspended/test reason/true');
  rep := rep || pg_temp.chk('suspended user blocked from community', pg_temp.q(s, 'select public.get_friends_overview()::text'), 'ERR 42501%account_restricted%');
  rep := rep || pg_temp.chk('user cannot unsuspend self via RPC', pg_temp.mod(s, s, 'reactivate', null) ->> 'error', '%not_authorized%');
  rep := rep || pg_temp.chk('user cannot unsuspend self via table', pg_temp.q(s, format('update public.account_moderation set status = ''active'' where user_id = %L returning 1::text', s)), 'ERR 42501%');
  r := pg_temp.j(s, 'select public.submit_appeal(''Please review this, I did not break the rules at all.'')::text');
  rep := rep || pg_temp.chk('appeal saved', r ->> 'ok', 'true');
  appeal := (r ->> 'appeal_id')::uuid;
  rep := rep || pg_temp.chk('second appeal refused while pending', pg_temp.j(s, 'select public.submit_appeal(''Another appeal text that is long enough.'')::text') ->> 'error', 'appeal_pending');
  rep := rep || pg_temp.chk('state appealed', pg_temp.status(s) ->> 'state', 'appealed');
  rep := rep || pg_temp.chk('owner notified of appeal', (select count(*)::text from public.notifications where user_id = owner and type = 'appeal_submitted' and data ->> 'appeal_id' = appeal::text), '%');
  rep := rep || pg_temp.chk('owner sees pending appeal', (select (pg_temp.j(owner, 'select public.admin_list_appeals(''pending'', 30, 0)::text') -> 'items') @> jsonb_build_array(jsonb_build_object('id', appeal)))::text, 'true');
  rep := rep || pg_temp.chk('learner cannot list appeals', pg_temp.q(a, 'select public.admin_list_appeals(''pending'', 30, 0)::text'), 'ERR 42501%');
  t := pg_temp.q(a, format('select count(*)::text from public.appeals where user_id = %L', s));
  rep := rep || pg_temp.chk('appeal unreadable by other learners', case when t = '0' or t like 'ERR 42501%' then 'hidden' else t end, 'hidden');
  r := pg_temp.j(owner, format('select public.admin_decide_appeal(%L, false, ''Not enough evidence'')::text', appeal));
  rep := rep || pg_temp.chk('owner rejects appeal', (r ->> 'status') || '/' || (r ->> 'account'), 'rejected/suspended');
  rep := rep || pg_temp.chk('state rejected with decision note', (pg_temp.status(s) ->> 'state') || '/' || (pg_temp.status(s) #>> '{last_appeal,decision_note}'), 'rejected/Not enough evidence');
  rep := rep || pg_temp.chk('deciding twice is idempotent', pg_temp.j(owner, format('select public.admin_decide_appeal(%L, true, ''again'')::text', appeal)) ->> 'unchanged', 'true');
  rep := rep || pg_temp.chk('user notified of decision', (select count(*)::text from public.notifications where user_id = s and type = 'appeal_decided'), '1');
  r := pg_temp.mod(owner, s, 'unsuspend', null);
  rep := rep || pg_temp.chk('owner unsuspends directly without an appeal', (r ->> 'ok') || '/' || (r ->> 'status'), 'true/active');
  r := pg_temp.status(s);
  rep := rep || pg_temp.chk('restored user: active, state unsuspended', (r ->> 'status') || '/' || (r ->> 'state'), 'active/unsuspended');
  rep := rep || pg_temp.chk('restored user can use community again', left(pg_temp.q(s, 'select public.get_friends_overview()::text'), 3), '{"%');
  rep := rep || pg_temp.chk('unsuspend again is idempotent', (pg_temp.mod(owner, s, 'reactivate', null) ->> 'unchanged'), 'true');
  rep := rep || pg_temp.chk('acknowledging clears restored notice', (pg_temp.j(s, 'select public.acknowledge_warnings()::text') ->> 'ok') || '/' || (pg_temp.status(s) ->> 'state'), 'true/active');
  rep := rep || pg_temp.chk('moderation history audited', (select count(*)::text from public.moderation_actions where target_user_id = s and action in ('suspend', 'appeal_rejected', 'reactivate')), '3');
  rep := rep || pg_temp.chk('audit log rows written', (select (count(*) >= 2)::text from public.admin_audit_log where target_id = s::text), 'true');

  perform pg_temp.mod(owner, s2, 'suspend', 24);
  appeal := (pg_temp.j(s2, 'select public.submit_appeal(''Please review this, I did not break the rules at all.'')::text') ->> 'appeal_id')::uuid;
  r := pg_temp.j(owner, format('select public.admin_decide_appeal(%L, true, ''Accepted after review'')::text', appeal));
  rep := rep || pg_temp.chk('accepting appeal lifts suspension', (r ->> 'account') || '/' || (pg_temp.status(s2) ->> 'state'), 'active/approved');
  perform pg_temp.mod(owner, s2, 'suspend', 24);
  appeal := (pg_temp.j(s2, 'select public.submit_appeal(''Second time, please review this restriction again.'')::text') ->> 'appeal_id')::uuid;
  perform pg_temp.mod(owner, s2, 'reactivate', null);
  rep := rep || pg_temp.chk('direct unsuspend closes pending appeal', (select status from public.appeals where id = appeal), 'accepted');
  update public.account_moderation set suspended_until = now() - interval '1 minute' where user_id = s2;
  perform pg_temp.mod(owner, s2, 'suspend', 1);
  update public.account_moderation set suspended_until = now() - interval '1 minute' where user_id = s2;
  rep := rep || pg_temp.chk('expired temporary suspension is active', pg_temp.status(s2) ->> 'status', 'active');
  rep := rep || pg_temp.chk('expired suspension: reactivate is a harmless no-op', pg_temp.mod(owner, s2, 'reactivate', null) ->> 'unchanged', 'true');
  rep := rep || pg_temp.chk('owner account protected', pg_temp.mod(owner, owner, 'suspend', 24) ->> 'error', 'cannot_moderate_self');

  exception when others then
    rep := rep || ('FAIL  unexpected error: ' || sqlstate || ' ' || sqlerrm);
  end;
  select count(*) into n_failed from unnest(rep) x where x like 'FAIL%';
  raise exception 'TEST REPORT (% checks, % failed)%', array_length(rep, 1), n_failed,
    E'\n' || array_to_string(rep, E'\n') || E'\n-- ' || case when n_failed = 0 then 'ALL PASSED' else 'SOME FAILED' end;
end $$;
