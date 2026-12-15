-- SAFE ROLLED-BACK TEST. Paste this whole file into the Supabase SQL Editor and press Run once.
-- 1. BEGIN opens one transaction.
-- 2. The current data is fingerprinted, then migrations/20261121230000_follows_and_admin_users.sql runs, then
--    tests/follows_admin_test.sql runs with temporary users.
-- 3. The last block raises the error "TEST REPORT ...". The error aborts the transaction, so every table, index,
--    function, trigger, grant, policy and test row is rolled back. This file contains no COMMIT.
-- 4. Afterwards run:  rollback;
-- Expected: an error panel whose message starts with "TEST REPORT" and ends with "-- ALL PASSED".
begin;

create temp table if not exists t_before as
  select (select count(*) from public.friendships) friendships,
         (select md5(coalesce(string_agg(fs::text, ',' order by fs.user_low, fs.user_high), '')) from public.friendships fs) friendships_md5,
         (select md5(coalesce(string_agg(fr::text, ',' order by fr.id), '')) from public.friend_requests fr) requests_md5,
         (select count(*) from public.messages) messages,
         (select md5(coalesce(string_agg(ms.id::text || ms.body, ',' order by ms.id), '')) from public.messages ms) messages_md5,
         (select count(*) from public.notifications) notifications,
         (select count(*) from public.user_blocks) blocks,
         (select count(*) from public.xp_transactions) xp_rows,
         (select coalesce(sum(amount), 0) from public.xp_transactions) xp_sum,
         (select count(*) from public.user_badges) badges,
         (select md5(coalesce(string_agg(pr::text, ',' order by pr.id), '')) from public.profiles pr) profiles_md5;

-- Followers / Following / Friends (friends = mutual follows) and admin user management (2026-11-21).
-- ADDITIVE: no table, column or row is dropped or deleted. public.friendships and public.friend_requests are kept as
-- they are (history); friendship is now DERIVED from public.user_follows (A follows B and B follows A), so there is
-- one source of truth. Existing friendships become two follows (idempotent); pending requests become a follow by the
-- sender. Chat, leaderboard and community functions use community_are_friends / community_friend_ids, which now read
-- the follows, so messaging between friends keeps working with the same rules.

create extension if not exists pg_trgm with schema extensions;

create table if not exists public.user_follows (
  follower_id uuid not null references public.profiles(id) on delete cascade,
  followee_id uuid not null references public.profiles(id) on delete cascade,
  created_at timestamptz not null default now(),
  primary key (follower_id, followee_id),
  constraint user_follows_not_self check (follower_id <> followee_id)
);
create index if not exists user_follows_followee_idx on public.user_follows (followee_id, created_at desc);
create index if not exists user_follows_follower_idx on public.user_follows (follower_id, created_at desc);
create index if not exists profiles_username_trgm on public.profiles using gin (lower(username) extensions.gin_trgm_ops);
create index if not exists profiles_display_name_trgm on public.profiles using gin (lower(display_name) extensions.gin_trgm_ops);

alter table public.user_follows enable row level security;
revoke all on public.user_follows from anon, authenticated;
grant select on public.user_follows to authenticated;
do $$
begin
  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'user_follows' and policyname = 'user_follows_read_own') then
    create policy user_follows_read_own on public.user_follows for select to authenticated
      using (follower_id = (select auth.uid()) or followee_id = (select auth.uid()));
  end if;
end $$;

-- Existing relationships (before the notification trigger exists, so nobody is notified about the migration).
insert into public.user_follows (follower_id, followee_id, created_at)
select f.user_low, f.user_high, f.created_at from public.friendships f
union all
select f.user_high, f.user_low, f.created_at from public.friendships f
on conflict do nothing;
insert into public.user_follows (follower_id, followee_id, created_at)
select r.sender_id, r.receiver_id, r.created_at from public.friend_requests r
 where r.status = 'pending' and r.sender_id <> r.receiver_id
   and not exists (select 1 from public.user_blocks b where (b.blocker_id = r.sender_id and b.blocked_id = r.receiver_id)
                                                      or (b.blocker_id = r.receiver_id and b.blocked_id = r.sender_id))
on conflict do nothing;

create or replace function public.community_follows(p_a uuid, p_b uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select exists (select 1 from public.user_follows f where f.follower_id = p_a and f.followee_id = p_b) $$;

create or replace function public.community_are_friends(p_a uuid, p_b uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select p_a <> p_b
     and exists (select 1 from public.user_follows f where f.follower_id = p_a and f.followee_id = p_b)
     and exists (select 1 from public.user_follows f where f.follower_id = p_b and f.followee_id = p_a);
$$;

create or replace function public.community_friend_ids(p_user uuid) returns setof uuid
language sql stable security definer set search_path = '' as $$
  select f.followee_id from public.user_follows f
    join public.user_follows r on r.follower_id = f.followee_id and r.followee_id = f.follower_id
   where f.follower_id = p_user;
$$;

-- Counts as p_viewer sees them, matching the totals of the lists p_viewer can open: only active accounts with a
-- username, never accounts blocked by or blocking p_viewer. p_viewer null: no block filter (the user's own and staff view).
create or replace function public.social_counts_for(p_viewer uuid, p_user uuid) returns jsonb
language sql stable security definer set search_path = '' as $$
  select jsonb_build_object(
    'followers', (select count(*) from public.user_follows f join public.profiles p on p.id = f.follower_id
                   where f.followee_id = p_user and p.username_chosen and public.account_status(p.id) = 'active'
                     and (p_viewer is null or p.id = p_viewer or not public.community_blocked(p_viewer, p.id))),
    'following', (select count(*) from public.user_follows f join public.profiles p on p.id = f.followee_id
                   where f.follower_id = p_user and p.username_chosen and public.account_status(p.id) = 'active'
                     and (p_viewer is null or p.id = p_viewer or not public.community_blocked(p_viewer, p.id))),
    'friends', (select count(*) from public.user_follows f
                  join public.user_follows r on r.follower_id = f.followee_id and r.followee_id = f.follower_id
                  join public.profiles p on p.id = f.followee_id
                 where f.follower_id = p_user and p.username_chosen and public.account_status(p.id) = 'active'
                   and (p_viewer is null or p.id = p_viewer or not public.community_blocked(p_viewer, p.id)))) $$;

create or replace function public.social_counts(p_user uuid) returns jsonb
language sql stable security definer set search_path = '' as $$ select public.social_counts_for(null, p_user) $$;

create or replace function public.relationship_state(p_viewer uuid, p_target uuid) returns jsonb
language sql stable security definer set search_path = '' as $$
  select jsonb_build_object('ok', true, 'user_id', p_target,
    'i_follow', public.community_follows(p_viewer, p_target),
    'follows_me', public.community_follows(p_target, p_viewer),
    'is_friend', public.community_are_friends(p_viewer, p_target),
    'status', case when public.community_are_friends(p_viewer, p_target) then 'friends'
                   when public.community_follows(p_viewer, p_target) then 'following' else 'none' end,
    'counts', public.social_counts_for(p_viewer, p_target), 'my_counts', public.social_counts(p_viewer)) $$;

create or replace function public.notification_category(p_type text) returns text
language sql immutable set search_path = '' as $$
  select case
    when p_type in ('achievement_unlocked', 'bonus_xp', 'badge_earned') then 'achievements'
    when p_type in ('friend_request', 'friend_accepted', 'new_follower', 'new_friend') then 'friends'
    when p_type in ('new_message', 'message_reply') then 'messages'
    when p_type = 'message_reaction' then 'reactions'
    when p_type = 'weekly_results' then 'leaderboard'
    when p_type in ('learning_reminder', 'streak_reminder', 'daily_challenge') then 'reminders'
    else 'system' end;
$$;

alter table public.notifications drop constraint if exists notifications_type_check;
alter table public.notifications add constraint notifications_type_check check (type = any (array[
  'lesson_unlocked', 'badge_earned', 'streak_reminder', 'daily_challenge', 'announcement', 'achievement_unlocked', 'bonus_xp',
  'friend_request', 'friend_accepted', 'new_message', 'message_reply', 'message_reaction', 'weekly_results', 'learning_reminder',
  'new_follower', 'new_friend']));

-- One notification per direction, ever (dedupe keys): unfollow + follow again does not notify again.
create or replace function public.user_follows_notify() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if exists (select 1 from public.user_follows r where r.follower_id = new.followee_id and r.followee_id = new.follower_id) then
    perform public.notify(new.followee_id, 'new_friend', public.notification_name(new.follower_id),
      'followed you back. You are now friends', jsonb_build_object('screen', 'profile', 'user_id', new.follower_id),
      'friend:' || new.follower_id::text || ':' || new.followee_id::text, new.follower_id);
  else
    perform public.notify(new.followee_id, 'new_follower', public.notification_name(new.follower_id),
      'started following you', jsonb_build_object('screen', 'profile', 'user_id', new.follower_id),
      'follow:' || new.follower_id::text || ':' || new.followee_id::text, new.follower_id);
  end if;
  return null;
end $$;
do $$
begin
  if not exists (select 1 from pg_trigger where tgname = 'user_follows_notify' and tgrelid = 'public.user_follows'::regclass) then
    create trigger user_follows_notify after insert on public.user_follows for each row execute function public.user_follows_notify();
  end if;
end $$;

create or replace function public.follow_user(p_user uuid) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_user is null or p_user = v_me then return public.community_err('invalid_user'); end if;
  if not exists (select 1 from public.profiles where id = p_user and username is not null and username_chosen)
     or public.account_status(p_user) <> 'active' or public.community_blocked(v_me, p_user) then
    return public.community_err('unavailable');
  end if;
  perform pg_advisory_xact_lock(hashtextextended('follow:' || least(v_me, p_user)::text || greatest(v_me, p_user)::text, 0));
  if not public.community_follows(v_me, p_user)
     and (select count(*) from public.user_follows where follower_id = v_me and created_at > now() - interval '1 hour') >= 100 then
    return public.community_err('rate_limited');
  end if;
  insert into public.user_follows (follower_id, followee_id) values (v_me, p_user) on conflict do nothing;
  return public.relationship_state(v_me, p_user);
end $$;

create or replace function public.unfollow_user(p_user uuid) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_user is null or p_user = v_me then return public.community_err('invalid_user'); end if;
  perform pg_advisory_xact_lock(hashtextextended('follow:' || least(v_me, p_user)::text || greatest(v_me, p_user)::text, 0));
  delete from public.user_follows where follower_id = v_me and followee_id = p_user;
  return public.relationship_state(v_me, p_user);
end $$;

-- Followers / following / friends of p_user, newest first, searchable, paged. p_admin: staff view (every account,
-- with its status); otherwise only active accounts with a username, never accounts blocked by or blocking the viewer.
create or replace function public.social_list(p_viewer uuid, p_user uuid, p_kind text, p_search text, p_limit int, p_offset int, p_admin boolean)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare
  q text := nullif(lower(btrim(coalesce(p_search, ''))), '');
  v_like text;
  v_limit int := least(greatest(coalesce(p_limit, 30), 1), 50);
  v_offset int := least(greatest(coalesce(p_offset, 0), 0), 100000);
  v_total int; v_items jsonb;
begin
  if p_kind not in ('followers', 'following', 'friends') then return public.community_err('invalid_kind'); end if;
  if left(q, 1) = '@' then q := nullif(substr(q, 2), ''); end if;
  v_like := case when q is null then null else '%' || replace(replace(replace(q, '\', '\\'), '%', '\%'), '_', '\_') || '%' end;
  with rel as (
    select f.follower_id as uid, f.created_at as since from public.user_follows f where p_kind = 'followers' and f.followee_id = p_user
    union all
    select f.followee_id, f.created_at from public.user_follows f where p_kind = 'following' and f.follower_id = p_user
    union all
    select f.followee_id, greatest(f.created_at, r.created_at) from public.user_follows f
      join public.user_follows r on r.follower_id = f.followee_id and r.followee_id = f.follower_id
     where p_kind = 'friends' and f.follower_id = p_user),
  vis as (
    select rel.uid, rel.since, p.username, p.display_name, p.avatar_path, public.account_status(p.id) as status
      from rel join public.profiles p on p.id = rel.uid
     where (p_admin or (p.username_chosen and public.account_status(p.id) = 'active'
                        and (rel.uid = p_viewer or not public.community_blocked(p_viewer, rel.uid))))
       and (v_like is null or lower(p.username) like v_like or lower(p.display_name) like v_like))
  select (select count(*) from vis),
         coalesce((select jsonb_agg(jsonb_build_object(
            'user_id', v.uid, 'username', v.username, 'display_name', v.display_name, 'avatar_path', v.avatar_path,
            'since', v.since, 'is_self', v.uid = p_viewer,
            'i_follow', public.community_follows(p_viewer, v.uid), 'follows_me', public.community_follows(v.uid, p_viewer),
            'is_friend', public.community_are_friends(p_viewer, v.uid),
            'status', case when p_admin then v.status end) order by v.since desc, v.uid)
           from (select * from vis order by since desc, uid limit v_limit offset v_offset) v), '[]'::jsonb)
    into v_total, v_items;
  return jsonb_build_object('ok', true, 'kind', p_kind, 'user_id', p_user, 'total', v_total, 'items', v_items,
                            'has_more', v_total > v_offset + v_limit, 'next_offset', v_offset + v_limit,
                            'counts', case when p_admin then public.social_counts(p_user) else public.social_counts_for(p_viewer, p_user) end);
end $$;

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
  end if;
  return public.social_list(v_me, v_target.id, p_kind, p_search, p_limit, p_offset, false);
end $$;

create or replace function public.community_card(p_viewer uuid, p_target uuid) returns jsonb
language sql stable security definer set search_path = '' as $$
  select jsonb_build_object(
    'user_id', p.id,
    'username', p.username,
    'display_name', p.display_name,
    'avatar_path', p.avatar_path,
    'bio', case when p.id = p_viewer or p.is_public or rel.friend then p.bio end,
    'learning_interests', case when p.id = p_viewer or p.is_public or rel.friend then to_jsonb(p.learning_interests) else '[]'::jsonb end,
    'is_public', p.is_public,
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
    'can_message', rel.friend and p.allow_messages_from = 'friends'
                   and coalesce((select v.allow_messages_from = 'friends' from public.profiles v where v.id = p_viewer), false)
                   and not public.community_blocked(p_viewer, p.id),
    'i_follow', rel.i_follow, 'follows_me', rel.follows_me, 'is_friend', rel.friend,
    'followers', (rel.counts ->> 'followers')::int,
    'following', (rel.counts ->> 'following')::int,
    'friends', (rel.counts ->> 'friends')::int)
  from public.profiles p
  cross join lateral (select public.community_follows(p_viewer, p.id) as i_follow, public.community_follows(p.id, p_viewer) as follows_me,
                             public.community_are_friends(p_viewer, p.id) as friend, public.social_counts_for(p_viewer, p.id) as counts) rel
  where p.id = p_target;
$$;

-- Older app builds: the friend-request functions now act on follows (same names, arguments and result shape).
-- A pending request is live only while its sender still follows the receiver and they are not yet friends. A stale
-- request (sender unfollowed, or already friends) is left as it is and can neither recreate nor remove a follow.
create or replace function public.friend_request_live(p_sender uuid, p_receiver uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select public.community_follows(p_sender, p_receiver) and not public.community_follows(p_receiver, p_sender) $$;

-- Accepting creates the receiver's follow and user_follows_notify then sends the sender 'new_friend', so a
-- 'friend_accepted' notification for the same event would be a duplicate.
create or replace function public.friend_requests_notify() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if tg_op = 'INSERT' and new.status = 'pending' then
    perform public.notify(new.receiver_id, 'friend_request', public.notification_name(new.sender_id),
      'sent you a friend request', jsonb_build_object('screen', 'community', 'tab', 'requests', 'user_id', new.sender_id,
      'request_id', new.id), 'friend_request:' || new.id, new.sender_id);
  end if;
  return null;
end $$;

create or replace function public.send_friend_request(p_user uuid) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v jsonb := public.follow_user(p_user);
begin
  if not coalesce((v ->> 'ok')::boolean, false) then return v; end if;
  return jsonb_build_object('ok', true, 'status', case when (v ->> 'is_friend')::boolean then 'friends' else 'pending' end);
end $$;

create or replace function public.respond_friend_request(p_request_id uuid, p_accept boolean) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user(); v_req public.friend_requests;
begin
  select * into v_req from public.friend_requests where id = p_request_id and receiver_id = v_me for update;
  if not found or v_req.status <> 'pending' then return public.community_err('not_found'); end if;
  perform pg_advisory_xact_lock(hashtextextended('follow:' || least(v_me, v_req.sender_id)::text || greatest(v_me, v_req.sender_id)::text, 0));
  if not public.friend_request_live(v_req.sender_id, v_me) then
    if coalesce(p_accept, false) and public.community_are_friends(v_me, v_req.sender_id) then
      return jsonb_build_object('ok', true, 'status', 'friends', 'user_id', v_req.sender_id);
    end if;
    return public.community_err('not_found');
  end if;
  if not coalesce(p_accept, false) then
    update public.friend_requests set status = 'declined', responded_at = now() where id = v_req.id;
    return jsonb_build_object('ok', true, 'status', 'declined');
  end if;
  if public.community_blocked(v_me, v_req.sender_id) then
    update public.friend_requests set status = 'declined', responded_at = now() where id = v_req.id;
    return public.community_err('unavailable');
  end if;
  update public.friend_requests set status = 'accepted', responded_at = now() where id = v_req.id;
  insert into public.user_follows (follower_id, followee_id) values (v_me, v_req.sender_id) on conflict do nothing;
  return jsonb_build_object('ok', true, 'status', 'friends', 'user_id', v_req.sender_id);
end $$;

create or replace function public.cancel_friend_request(p_request_id uuid) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user(); v_req public.friend_requests;
begin
  select * into v_req from public.friend_requests where id = p_request_id and sender_id = v_me for update;
  if not found or v_req.status <> 'pending' then return public.community_err('not_found'); end if;
  perform pg_advisory_xact_lock(hashtextextended('follow:' || least(v_me, v_req.receiver_id)::text || greatest(v_me, v_req.receiver_id)::text, 0));
  if public.community_are_friends(v_me, v_req.receiver_id) then return public.community_err('already_friends'); end if;
  if not public.friend_request_live(v_me, v_req.receiver_id) then return public.community_err('not_found'); end if;
  update public.friend_requests set status = 'cancelled', responded_at = now() where id = v_req.id;
  delete from public.user_follows where follower_id = v_me and followee_id = v_req.receiver_id;
  return jsonb_build_object('ok', true, 'status', 'cancelled');
end $$;

create or replace function public.remove_friend(p_user uuid) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if not public.community_are_friends(v_me, p_user) then return public.community_err('not_friends'); end if;
  delete from public.user_follows where follower_id = v_me and followee_id = p_user;
  return jsonb_build_object('ok', true, 'status', 'none');
end $$;

create or replace function public.block_user(p_user uuid) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_user is null or p_user = v_me or not exists (select 1 from public.profiles where id = p_user) then
    return public.community_err('invalid_user');
  end if;
  perform pg_advisory_xact_lock(hashtextextended('follow:' || least(v_me, p_user)::text || greatest(v_me, p_user)::text, 0));
  insert into public.user_blocks (blocker_id, blocked_id) values (v_me, p_user) on conflict do nothing;
  delete from public.user_follows where (follower_id = v_me and followee_id = p_user) or (follower_id = p_user and followee_id = v_me);
  update public.friend_requests
     set status = case when sender_id = v_me then 'cancelled' else 'declined' end, responded_at = now()
   where status = 'pending' and ((sender_id = v_me and receiver_id = p_user) or (sender_id = p_user and receiver_id = v_me));
  return jsonb_build_object('ok', true, 'status', 'blocked');
end $$;

create or replace function public.get_community_badges() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  return jsonb_build_object(
    'ok', true,
    'unread_messages', (select count(*) from public.conversation_participants mp
                          join public.messages u on u.conversation_id = mp.conversation_id
                         where mp.user_id = v_me and u.sender_id <> v_me and u.created_at > mp.last_read_at
                           and u.deleted_at is null
                           and not exists (select 1 from public.message_hidden_for h where h.message_id = u.id and h.user_id = v_me)
                           and not public.community_blocked(v_me, u.sender_id)),
    'incoming_requests', (select count(*) from public.friend_requests r
                           where r.receiver_id = v_me and r.status = 'pending'
                             and not public.community_blocked(v_me, r.sender_id)
                             and public.friend_request_live(r.sender_id, v_me)));
end $$;

-- Community "Friends" tab: friends (mutual), incoming = follows you (not back), outgoing = you follow (not back).
create or replace function public.get_friends_overview() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  return jsonb_build_object(
    'ok', true,
    'friends', coalesce((select jsonb_agg(public.community_card(v_me, x.id) order by lower(p.username))
                           from public.community_friend_ids(v_me) x(id) join public.profiles p on p.id = x.id
                          where p.username_chosen and public.account_status(p.id) = 'active'), '[]'::jsonb),
    'incoming', coalesce((select jsonb_agg(public.community_card(v_me, f.follower_id) || jsonb_build_object('requested_at', f.created_at)
                                           order by f.created_at desc)
                            from public.user_follows f join public.profiles p on p.id = f.follower_id
                           where f.followee_id = v_me and not public.community_follows(v_me, f.follower_id)
                             and p.username_chosen and public.account_status(p.id) = 'active'
                             and not public.community_blocked(v_me, f.follower_id)), '[]'::jsonb),
    'outgoing', coalesce((select jsonb_agg(public.community_card(v_me, f.followee_id) || jsonb_build_object('requested_at', f.created_at)
                                           order by f.created_at desc)
                            from public.user_follows f join public.profiles p on p.id = f.followee_id
                           where f.follower_id = v_me and not public.community_follows(f.followee_id, v_me)
                             and p.username_chosen and public.account_status(p.id) = 'active'), '[]'::jsonb),
    'blocked', coalesce((select jsonb_agg(public.community_card(v_me, b.blocked_id) order by b.created_at desc)
                           from public.user_blocks b where b.blocker_id = v_me), '[]'::jsonb),
    'counts', public.social_counts(v_me));
end $$;

create or replace function public.suggest_users(p_limit integer default 10, p_offset integer default 0) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_limit int := least(greatest(coalesce(p_limit, 10), 1), 20);
  v_offset int := least(greatest(coalesce(p_offset, 0), 0), 1000);
  v_ids uuid[];
  v_items jsonb;
begin
  with mine as (select x.id from public.community_friend_ids(v_me) x(id)),
  mutual as (select g.id as other, count(*) as n from mine m cross join lateral public.community_friend_ids(m.id) g(id) group by 1),
  cand as (
    select p.id, coalesce(mu.n, 0) as mutual, md5(p.id::text || v_me::text || current_date::text) as rotation
      from public.profiles p
      left join mutual mu on mu.other = p.id
     where p.id <> v_me and p.username is not null and p.username_chosen and p.is_public and p.show_in_suggestions
       and public.account_status(p.id) = 'active'
       and not public.community_follows(v_me, p.id)
       and not public.community_blocked(v_me, p.id)
       and not exists (select 1 from public.suggestion_dismissals d where d.user_id = v_me and d.dismissed_id = p.id)
     order by mutual desc, rotation
     limit v_limit + 1 offset v_offset)
  select array_agg(c.id order by c.mutual desc, c.rotation) into v_ids from cand c;

  select coalesce(jsonb_agg(public.community_card(v_me, x.id) order by x.ord), '[]'::jsonb) into v_items
    from unnest(coalesce(v_ids[1:v_limit], '{}'::uuid[])) with ordinality as x(id, ord);

  return jsonb_build_object('ok', true, 'items', v_items,
                            'has_more', coalesce(array_length(v_ids, 1), 0) > v_limit, 'next_offset', v_offset + v_limit);
end $$;

create or replace function public.get_leaderboard(period text default 'weekly', friends_only boolean default false, max_results integer default 50)
returns table (user_id uuid, username text, display_name text, avatar_path text, earned_xp bigint, rank_position bigint)
language sql stable security definer set search_path = '' as $$
 with eligible as (
  select p.id, p.username, p.display_name, p.avatar_path
  from public.profiles p
  where auth.uid() is not null and p.is_public and p.username is not null and p.username_chosen
    and (p.show_on_leaderboard or p.id = auth.uid())
    and public.account_status(p.id) = 'active'
    and (p.id = auth.uid() or not public.community_blocked(auth.uid(), p.id))
    and (not friends_only or p.id = auth.uid() or public.community_are_friends(p.id, auth.uid()))
 ), totals as (
  select e.id, e.username, e.display_name, e.avatar_path,
  coalesce(sum(x.amount) filter (where x.amount > 0 and
   (case when period = 'weekly' then x.created_at >= date_trunc('week', now() at time zone 'UTC') at time zone 'UTC'
         when period = 'all_time' then true else false end)), 0)::bigint as xp
  from eligible e left join public.xp_transactions x on x.user_id = e.id group by e.id, e.username, e.display_name, e.avatar_path
 )
 select t.id, t.username, t.display_name, t.avatar_path, t.xp, rank() over (order by t.xp desc)::bigint
 from totals t where period in ('weekly', 'all_time')
 order by t.xp desc, t.username limit least(greatest(coalesce(max_results, 50), 1), 100);
$$;

create or replace function public.admin_overview(p_days integer default 30) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_days integer := public.admin_clamp(p_days, 30, 1, 365);
  v_since timestamptz := now() - make_interval(days => public.admin_clamp(p_days, 30, 1, 365));
begin
  perform public.require_staff('admin');
  return jsonb_build_object(
    'ok', true, 'days', v_days,
    'total_users', (select count(*) from public.profiles),
    'new_users', (select count(*) from auth.users where created_at >= v_since),
    'active_users', (select count(*) from (
        select id as uid from auth.users where last_sign_in_at >= v_since
        union select user_id from public.lesson_sessions where started_at >= v_since
        union select sender_id from public.messages where created_at >= v_since) a),
    'suspended_users', (select count(*) from public.account_moderation where status = 'suspended' and suspended_until > now()),
    'banned_users', (select count(*) from public.account_moderation where status = 'banned'),
    'staff', (select count(*) from public.profiles where role in ('owner', 'admin')),
    'friendships', (select count(*) from public.user_follows f
                      join public.user_follows r on r.follower_id = f.followee_id and r.followee_id = f.follower_id
                     where f.follower_id < f.followee_id),
    'follows', (select count(*) from public.user_follows),
    'conversations', (select count(*) from public.conversations),
    'active_conversations', (select count(distinct conversation_id) from public.messages where created_at >= v_since),
    'messages_total', (select count(*) from public.messages),
    'messages_period', (select count(*) from public.messages where created_at >= v_since),
    'reports_pending', (select count(*) from public.user_reports where status in ('open', 'under_review')),
    'reports_resolved', (select count(*) from public.user_reports where status in ('resolved', 'reviewed', 'actioned', 'dismissed')),
    'reports_period', (select count(*) from public.user_reports where created_at >= v_since),
    'appeals_pending', (select count(*) from public.appeals where status = 'pending'),
    'lessons_completed', (select count(*) from public.lesson_sessions where status = 'completed'),
    'lessons_completed_period', (select count(*) from public.lesson_sessions where status = 'completed' and completed_at >= v_since),
    'lesson_sessions_period', (select count(*) from public.lesson_sessions where started_at >= v_since),
    'xp_period', (select coalesce(sum(amount), 0) from public.xp_transactions where amount > 0 and created_at >= v_since));
end $$;

-- Admin user management: server-side search, filters, sorting and paging. Staff only (require_staff); the email is
-- searched and returned only for the owner, as in admin_list_users.
--   filters: search, status (active | suspended | banned), role (learner | admin | owner),
--            joined (today | last_7 | last_30 | custom + joined_from / joined_to as yyyy-mm-dd, the admin's day),
--            activity (recent: learned in the last 7 learning days | inactive: learned before | never: never learned),
--            xp_min, xp_max, followers_min, following_min, friends_min
--   sort:    joined_desc | joined_asc | username_asc | username_desc | xp_desc | xp_asc | followers_desc | followers_asc |
--            following_desc | following_asc | friends_desc | friends_asc | activity_desc | activity_asc (ties: user id)
create or replace function public.admin_list_users_v2(p_filters jsonb, p_sort text, p_limit integer, p_offset integer)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  v_owner boolean := public.staff_role(auth.uid()) = 'owner';
  f jsonb := coalesce(p_filters, '{}'::jsonb);
  q text; v_like text; v_id uuid;
  v_status text; v_role text; v_activity text; v_joined text; v_from timestamptz; v_to timestamptz; v_tz text;
  v_xp_min bigint; v_xp_max bigint; v_followers int; v_following int; v_friends int;
  v_sort text := coalesce(nullif(p_sort, ''), 'joined_desc');
  v_limit int := public.admin_clamp(p_limit, 25, 1, 100);
  v_offset int := public.admin_clamp(p_offset, 0, 0, 1000000);
  v_total int; v_items jsonb;
begin
  if jsonb_typeof(f) <> 'object' then return public.community_err('invalid_filters'); end if;
  q := nullif(lower(btrim(coalesce(f ->> 'search', ''))), '');
  if left(q, 1) = '@' then q := nullif(substr(q, 2), ''); end if;
  if q ~ '^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$' then v_id := q::uuid; end if;
  v_like := case when q is null then null else '%' || replace(replace(replace(q, '\', '\\'), '%', '\%'), '_', '\_') || '%' end;
  v_status := nullif(coalesce(f ->> 'status', 'all'), 'all');
  v_role := nullif(coalesce(f ->> 'role', 'all'), 'all');
  v_activity := nullif(coalesce(f ->> 'activity', 'all'), 'all');
  v_joined := nullif(coalesce(f ->> 'joined', 'all'), 'all');
  if v_status is not null and v_status not in ('active', 'suspended', 'banned') then return public.community_err('invalid_status'); end if;
  if v_role is not null and v_role not in ('learner', 'admin', 'owner') then return public.community_err('invalid_role'); end if;
  if v_activity is not null and v_activity not in ('recent', 'inactive', 'never') then return public.community_err('invalid_activity'); end if;
  if v_sort not in ('joined_desc', 'joined_asc', 'username_asc', 'username_desc', 'xp_desc', 'xp_asc', 'followers_desc', 'followers_asc',
                    'following_desc', 'following_asc', 'friends_desc', 'friends_asc', 'activity_desc', 'activity_asc') then
    return public.community_err('invalid_sort');
  end if;
  v_tz := public.learning_timezone(v_me);
  if v_joined = 'today' then v_from := public.learning_day_start(v_me);
  elsif v_joined = 'last_7' then v_from := now() - interval '7 days';
  elsif v_joined = 'last_30' then v_from := now() - interval '30 days';
  elsif v_joined = 'custom' then
    if coalesce(f ->> 'joined_from', '') ~ '^\d{4}-\d{2}-\d{2}$' then v_from := ((f ->> 'joined_from')::date)::timestamp at time zone v_tz; end if;
    if coalesce(f ->> 'joined_to', '') ~ '^\d{4}-\d{2}-\d{2}$' then v_to := (((f ->> 'joined_to')::date) + 1)::timestamp at time zone v_tz; end if;
  elsif v_joined is not null then return public.community_err('invalid_joined');
  end if;
  v_xp_min := case when coalesce(f ->> 'xp_min', '') ~ '^-?\d{1,12}$' then (f ->> 'xp_min')::bigint end;
  v_xp_max := case when coalesce(f ->> 'xp_max', '') ~ '^-?\d{1,12}$' then (f ->> 'xp_max')::bigint end;
  v_followers := case when coalesce(f ->> 'followers_min', '') ~ '^\d{1,9}$' then (f ->> 'followers_min')::int end;
  v_following := case when coalesce(f ->> 'following_min', '') ~ '^\d{1,9}$' then (f ->> 'following_min')::int end;
  v_friends := case when coalesce(f ->> 'friends_min', '') ~ '^\d{1,9}$' then (f ->> 'friends_min')::int end;

  with base as (
    select p.id, p.username, p.display_name, p.avatar_path, p.role, u.email, u.created_at, u.last_sign_in_at,
           public.account_status(p.id) as status, s.last_active_date
      from public.profiles p join auth.users u on u.id = p.id left join public.streaks s on s.user_id = p.id
     where (q is null or p.id = v_id
            or (v_id is null and (lower(p.username) like v_like or lower(p.display_name) like v_like
                                  or (v_owner and lower(u.email) like v_like))))
       and (v_role is null or p.role = v_role)
       and (v_from is null or u.created_at >= v_from)
       and (v_to is null or u.created_at < v_to)),
  agg as (
    select b.*,
      coalesce((select sum(x.amount) from public.xp_transactions x where x.user_id = b.id), 0)::bigint as xp,
      public.social_counts(b.id) as social,
      greatest(b.last_sign_in_at,
               (select max(ls.started_at) from public.lesson_sessions ls where ls.user_id = b.id),
               (select max(gs.submitted_at) from public.game_sessions gs where gs.user_id = b.id),
               (select max(m.created_at) from public.messages m where m.sender_id = b.id)) as last_activity,
      (b.last_active_date is not null
       or exists (select 1 from public.lesson_sessions ls where ls.user_id = b.id)
       or exists (select 1 from public.game_sessions gs where gs.user_id = b.id and gs.status = 'submitted')) as learned
      from base b
     where v_status is null or b.status = v_status),
  filtered as (
    select a.*, (a.social ->> 'followers')::int as followers, (a.social ->> 'following')::int as following,
           (a.social ->> 'friends')::int as friends
      from agg a
     where (v_xp_min is null or a.xp >= v_xp_min) and (v_xp_max is null or a.xp <= v_xp_max)
       and (v_activity is null
            or (v_activity = 'recent' and a.last_active_date >= public.learning_day(a.id) - 6)
            or (v_activity = 'inactive' and a.learned and (a.last_active_date is null or a.last_active_date < public.learning_day(a.id) - 6))
            or (v_activity = 'never' and not a.learned))),
  final as (
    select * from filtered
     where (v_followers is null or followers >= v_followers) and (v_following is null or following >= v_following)
       and (v_friends is null or friends >= v_friends)),
  ranked as (
    select fi.*, row_number() over (order by
       case when v_sort = 'joined_desc' then created_at end desc nulls last,
       case when v_sort = 'joined_asc' then created_at end asc nulls last,
       case when v_sort = 'username_asc' then lower(username) end asc nulls last,
       case when v_sort = 'username_desc' then lower(username) end desc nulls last,
       case when v_sort = 'xp_desc' then xp end desc nulls last,
       case when v_sort = 'xp_asc' then xp end asc nulls last,
       case when v_sort = 'followers_desc' then followers end desc nulls last,
       case when v_sort = 'followers_asc' then followers end asc nulls last,
       case when v_sort = 'following_desc' then following end desc nulls last,
       case when v_sort = 'following_asc' then following end asc nulls last,
       case when v_sort = 'friends_desc' then friends end desc nulls last,
       case when v_sort = 'friends_asc' then friends end asc nulls last,
       case when v_sort = 'activity_desc' then last_activity end desc nulls last,
       case when v_sort = 'activity_asc' then last_activity end asc nulls last,
       id) as ord from final fi),
  page as (select * from ranked where ord > v_offset and ord <= v_offset + v_limit)
  select (select count(*) from final),
         coalesce((select jsonb_agg(jsonb_build_object(
            'user_id', pg.id, 'username', pg.username, 'display_name', pg.display_name, 'avatar_path', pg.avatar_path,
            'role', pg.role, 'status', pg.status, 'email', case when v_owner then pg.email end,
            'created_at', pg.created_at, 'last_sign_in_at', pg.last_sign_in_at, 'last_activity', pg.last_activity,
            'last_learning_day', pg.last_active_date, 'xp', pg.xp,
            'followers', pg.followers, 'following', pg.following, 'friends', pg.friends,
            'violations', public.admin_violation_count(pg.id),
            'reports_against', (select count(*) from public.user_reports r where r.reported_id = pg.id)) order by pg.ord)
           from page pg), '[]'::jsonb)
    into v_total, v_items;
  return jsonb_build_object('ok', true, 'total', v_total, 'items', v_items, 'limit', v_limit, 'offset', v_offset,
                            'has_more', v_total > v_offset + v_limit, 'sort', v_sort);
end $$;

create or replace function public.admin_get_follow_list(p_user uuid, p_kind text, p_search text, p_limit integer, p_offset integer)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.require_staff('admin');
begin
  if not exists (select 1 from public.profiles where id = p_user) then return public.community_err('not_found'); end if;
  return public.social_list(v_me, p_user, p_kind, p_search, p_limit, p_offset, true);
end $$;

-- admin_get_user: unchanged fields plus social counts, games played and the last learning day.
create or replace function public.admin_get_user(p_user uuid) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  v_owner boolean := public.staff_role(auth.uid()) = 'owner';
  v_profile public.profiles;
  v_auth record;
  v_mod public.account_moderation;
begin
  select * into v_profile from public.profiles where id = p_user;
  if not found then return public.community_err('not_found'); end if;
  select u.email, u.created_at, u.last_sign_in_at, u.email_confirmed_at into v_auth from auth.users u where u.id = p_user;
  select * into v_mod from public.account_moderation where user_id = p_user;
  return jsonb_build_object(
    'ok', true,
    'user', jsonb_build_object(
      'user_id', v_profile.id, 'username', v_profile.username, 'display_name', v_profile.display_name,
      'avatar_path', v_profile.avatar_path, 'bio', v_profile.bio, 'role', v_profile.role, 'is_public', v_profile.is_public,
      'age_group', case when v_owner then v_profile.age_group end,
      'email', case when v_owner then v_auth.email end,
      'created_at', v_auth.created_at, 'last_sign_in_at', v_auth.last_sign_in_at, 'email_confirmed', v_auth.email_confirmed_at is not null,
      'status', public.account_status(p_user),
      'suspended_until', case when public.account_status(p_user) = 'suspended' then v_mod.suspended_until end,
      'status_reason', case when public.account_status(p_user) <> 'active' then v_mod.reason end,
      'last_activity', greatest(v_auth.last_sign_in_at,
                                (select max(s.started_at) from public.lesson_sessions s where s.user_id = p_user),
                                (select max(g.submitted_at) from public.game_sessions g where g.user_id = p_user),
                                (select max(m.created_at) from public.messages m where m.sender_id = p_user))),
    'learning', jsonb_build_object(
      'lessons_completed', (select count(*) from public.user_progress where user_id = p_user and status = 'completed'),
      'lessons_published', (select count(*) from public.lessons l join public.units u on u.id = l.unit_id where l.is_published and u.is_published),
      'sessions', (select count(*) from public.lesson_sessions where user_id = p_user),
      'sessions_completed', (select count(*) from public.lesson_sessions where user_id = p_user and status = 'completed'),
      'xp_total', (select coalesce(sum(amount), 0) from public.xp_transactions where user_id = p_user),
      'current_streak', (select current_streak from public.streaks where user_id = p_user),
      'longest_streak', (select longest_streak from public.streaks where user_id = p_user),
      'last_learning_day', (select last_active_date from public.streaks where user_id = p_user),
      'last_lesson_at', (select max(started_at) from public.lesson_sessions where user_id = p_user),
      'games_played', (select count(*) from public.game_sessions where user_id = p_user and status = 'submitted'),
      'games_completed', (select count(*) from public.game_sessions where user_id = p_user and status = 'submitted' and completed),
      'missing_letter_levels', (select count(*) from public.game_level_progress where user_id = p_user and status = 'completed')),
    'community', jsonb_build_object(
      'friends', (public.social_counts(p_user) ->> 'friends')::int,
      'followers', (public.social_counts(p_user) ->> 'followers')::int,
      'following', (public.social_counts(p_user) ->> 'following')::int,
      'conversations', (select count(*) from public.conversations where user_low = p_user or user_high = p_user),
      'messages_sent', (select count(*) from public.messages where sender_id = p_user),
      'reports_submitted', (select count(*) from public.user_reports where reporter_id = p_user),
      'reports_against', (select count(*) from public.user_reports where reported_id = p_user),
      'blocked_by', (select count(*) from public.user_blocks where blocked_id = p_user)),
    'history', coalesce((select jsonb_agg(jsonb_build_object(
        'id', a.id, 'action', a.action, 'reason', a.reason, 'created_at', a.created_at, 'expires_at', a.expires_at,
        'actor', (select username from public.profiles where id = a.actor_id), 'report_id', a.report_id,
        'acknowledged_at', a.acknowledged_at) order by a.created_at desc)
        from (select * from public.moderation_actions where target_user_id = p_user order by created_at desc limit 50) a), '[]'::jsonb),
    'appeals', coalesce((select jsonb_agg(jsonb_build_object('id', ap.id, 'status', ap.status, 'message', ap.message,
        'created_at', ap.created_at, 'decision_note', ap.decision_note) order by ap.created_at desc)
        from public.appeals ap where ap.user_id = p_user), '[]'::jsonb));
end $$;

revoke all on function public.community_follows(uuid, uuid), public.social_counts(uuid), public.social_counts_for(uuid, uuid),
                        public.relationship_state(uuid, uuid), public.friend_request_live(uuid, uuid),
                        public.user_follows_notify(), public.social_list(uuid, uuid, text, text, int, int, boolean)
  from public, anon, authenticated;
revoke all on function public.follow_user(uuid), public.unfollow_user(uuid), public.get_follow_list(uuid, text, text, integer, integer),
                        public.admin_list_users_v2(jsonb, text, integer, integer), public.admin_get_follow_list(uuid, text, text, integer, integer)
  from public, anon;
grant execute on function public.follow_user(uuid), public.unfollow_user(uuid), public.get_follow_list(uuid, text, text, integer, integer),
                          public.admin_list_users_v2(jsonb, text, integer, integer), public.admin_get_follow_list(uuid, text, text, integer, integer)
  to authenticated;

insert into public.push_texts (key, locale, text) values
  ('new_follower.title', 'en', 'New Follower'),
  ('new_follower.body', 'en', '{name} started following you.'),
  ('new_follower.title', 'ar', 'متابِع جديد'),
  ('new_follower.body', 'ar', 'بدأ {name} بمتابعتك.'),
  ('new_friend.title', 'en', 'New Friend'),
  ('new_friend.body', 'en', '{name} followed you back. You are now friends!'),
  ('new_friend.title', 'ar', 'صديق جديد'),
  ('new_friend.body', 'ar', 'تابعك {name} بالمثل. أنتما صديقان الآن!')
on conflict (key, locale) do nothing;

create or replace function public.push_channel(p_type text) returns text
language sql immutable set search_path = '' as $$
  select case
    when p_type in ('new_message', 'message_reply', 'message_reaction') then 'messages'
    when p_type in ('friend_request', 'friend_accepted', 'new_follower', 'new_friend') then 'social'
    when p_type in ('achievement_unlocked', 'bonus_xp', 'badge_earned') then 'achievements'
    when p_type in ('learning_reminder', 'streak_reminder', 'daily_challenge', 'weekly_results') then 'reminders'
    else 'general' end;
$$;

create or replace function pg_temp.new_user(p_name text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_name || substr(md5(random()::text), 1, 6) || '@test.invalid', '', now(), '{}',
          jsonb_build_object('display_name', p_name), now(), now());
  update public.profiles set username = p_name || substr(md5(v::text), 1, 5), username_chosen = true, is_public = true, display_name = p_name where id = v;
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
create or replace function pg_temp.follow(a uuid, b uuid) returns jsonb language sql as $$ select pg_temp.j(a, format('select public.follow_user(%L)::text', b)) $$;
create or replace function pg_temp.unfollow(a uuid, b uuid) returns jsonb language sql as $$ select pg_temp.j(a, format('select public.unfollow_user(%L)::text', b)) $$;
create or replace function pg_temp.list(v uuid, u uuid, k text, s text default null, l int default 30, o int default 0) returns jsonb language sql as $$
  select pg_temp.j(v, format('select public.get_follow_list(%L, %L, %L, %s, %s)::text', u, k, s, l, o)) $$;
create or replace function pg_temp.admin(v uuid, f jsonb, s text, l int default 25, o int default 0) returns jsonb language sql as $$
  select pg_temp.j(v, format('select public.admin_list_users_v2(%L::jsonb, %L, %s, %s)::text', f, s, l, o)) $$;
create or replace function pg_temp.ids(r jsonb) returns text language sql as $$
  select coalesce(string_agg(i ->> 'username', ',' order by ord), '') from jsonb_array_elements(r -> 'items') with ordinality t(i, ord) $$;

do $$
declare a uuid; b uuid; c uuid; d uuid; adm uuid; r jsonb; t text; rep text[] := '{}'; n_failed int;
  u_e uuid; u_g uuid; u_h uuid; u_k uuid; rq uuid; rq2 uuid; rq3 uuid; rq4 uuid;
  l_v uuid; l_ok uuid; l_hide uuid; l_sus uuid; l_blk uuid; l_rev uuid; l_noname uuid; l_priv uuid; l_ids text;
begin
  begin
  -- Existing data and the converted friendship.
  rep := rep || pg_temp.chk('existing friendships unchanged (rows kept as history)',
    (select (friendships = (select count(*) from public.friendships)
      and friendships_md5 = (select md5(coalesce(string_agg(fs::text, ',' order by fs.user_low, fs.user_high), '')) from public.friendships fs))::text from t_before), 'true');
  rep := rep || pg_temp.chk('friend requests unchanged (none deleted or re-labelled)',
    (select (requests_md5 = (select md5(coalesce(string_agg(fr::text, ',' order by fr.id), '')) from public.friend_requests fr))::text from t_before), 'true');
  rep := rep || pg_temp.chk('messages unchanged',
    (select (messages = (select count(*) from public.messages)
      and messages_md5 = (select md5(coalesce(string_agg(ms.id::text || ms.body, ',' order by ms.id), '')) from public.messages ms))::text from t_before), 'true');
  rep := rep || pg_temp.chk('notifications, blocks, XP and achievements unchanged',
    (select (notifications = (select count(*) from public.notifications) and blocks = (select count(*) from public.user_blocks)
      and xp_rows = (select count(*) from public.xp_transactions) and xp_sum = (select coalesce(sum(amount), 0) from public.xp_transactions)
      and badges = (select count(*) from public.user_badges))::text from t_before), 'true');
  rep := rep || pg_temp.chk('profiles unchanged', (select (profiles_md5 = (select md5(coalesce(string_agg(pr::text, ',' order by pr.id), '')) from public.profiles pr))::text from t_before), 'true');
  rep := rep || pg_temp.chk('replaced functions keep their parameter defaults',
    (select string_agg(p.proname || '=' || p.pronargdefaults, ',' order by p.proname) from pg_proc p
      where p.pronamespace = 'public'::regnamespace and p.proname in ('admin_overview', 'get_leaderboard', 'suggest_users')),
    'admin_overview=1,get_leaderboard=3,suggest_users=2');
  rep := rep || pg_temp.chk('every existing friendship is now a mutual follow (friends)',
    (select count(*)::text from public.friendships f where not public.community_are_friends(f.user_low, f.user_high)), '0');
  rep := rep || pg_temp.chk('every pending request (not blocked) is now a follow by its sender',
    (select count(*)::text from public.friend_requests r where r.status = 'pending' and not public.community_blocked(r.sender_id, r.receiver_id)
       and not public.community_follows(r.sender_id, r.receiver_id)), '0');
  rep := rep || pg_temp.chk('no notification created by the migration', (select count(*)::text from public.notifications where type in ('new_follower', 'new_friend')), '0');

  a := pg_temp.new_user('fa'); b := pg_temp.new_user('fb'); c := pg_temp.new_user('fc'); d := pg_temp.new_user('fd'); adm := pg_temp.new_user('fadm');
  update public.profiles set role = 'admin' where id = adm;

  -- Follow / unfollow / friends.
  r := pg_temp.follow(a, b);
  rep := rep || pg_temp.chk('A follows B: following, not friends', (r ->> 'status') || ' ' || (r ->> 'i_follow') || ' ' || (r ->> 'is_friend'), 'following true false');
  r := pg_temp.follow(a, b);
  rep := rep || pg_temp.chk('following twice keeps one row', (select count(*)::text from public.user_follows where follower_id = a and followee_id = b), '1');
  rep := rep || pg_temp.chk('self-follow refused by the function', pg_temp.follow(a, a) ->> 'error', 'invalid_user');
  begin insert into public.user_follows values (a, a); rep := rep || pg_temp.chk('self-follow refused by the table', 'inserted', 'check');
  exception when check_violation then rep := rep || pg_temp.chk('self-follow refused by the table', 'check', 'check'); end;
  rep := rep || pg_temp.chk('B notified once: new_follower', (select count(*)::text || ' ' || max(type) from public.notifications where user_id = b and actor_id = a), '1 new_follower');
  r := pg_temp.follow(b, a);
  rep := rep || pg_temp.chk('B follows A back: friends', (r ->> 'status') || ' ' || (r ->> 'is_friend'), 'friends true');
  rep := rep || pg_temp.chk('A notified: new_friend', (select max(type) from public.notifications where user_id = a and actor_id = b), 'new_friend');
  rep := rep || pg_temp.chk('counts for A: 1 follower, 1 following, 1 friend', (select (public.social_counts(a))::text), '{"friends": 1, "followers": 1, "following": 1}');
  rep := rep || pg_temp.chk('chat allowed for friends', (select (public.community_card(a, b) ->> 'can_message')), 'true');
  t := pg_temp.q(a, format('select public.get_or_create_conversation(%L)::text', b));
  rep := rep || pg_temp.chk('friends can open a conversation', (pg_temp.js(t) ->> 'ok'), 'true');
  r := pg_temp.unfollow(a, b);
  rep := rep || pg_temp.chk('A unfollows B: not friends, B still follows A', (r ->> 'is_friend') || ' ' || (r ->> 'i_follow') || ' ' || (r ->> 'follows_me'), 'false false true');
  rep := rep || pg_temp.chk('chat no longer allowed', (select (public.community_card(a, b) ->> 'can_message')), 'false');
  rep := rep || pg_temp.chk('relation as A sees B: incoming (B follows A)', public.community_card(a, b) ->> 'relation', 'incoming');
  r := pg_temp.follow(a, b);
  rep := rep || pg_temp.chk('follow again: friends again, no duplicate notification', (r ->> 'is_friend') || ' ' ||
    (select count(*) from public.notifications where user_id = b and actor_id = a), 'true 2');
  r := pg_temp.unfollow(a, b); r := pg_temp.unfollow(b, a);
  rep := rep || pg_temp.chk('both unfollow: nobody follows anybody', (select count(*)::text from public.user_follows where follower_id in (a, b) and followee_id in (a, b)), '0');

  -- Lists, search, paging, privacy.
  perform pg_temp.follow(b, a); perform pg_temp.follow(c, a); perform pg_temp.follow(d, a); perform pg_temp.follow(a, c);
  update public.user_follows set created_at = created_at + interval '1 second' where follower_id = d and followee_id = a;
  r := pg_temp.list(a, a, 'followers');
  rep := rep || pg_temp.chk('A followers: 3, newest first', (((r ->> 'total') || ' ' || pg_temp.ids(r)) like '3 fd%')::text, 'true');
  rep := rep || pg_temp.chk('friends list = followers ∩ following (only C)', pg_temp.list(a, a, 'friends') ->> 'total', '1');
  rep := rep || pg_temp.chk('row flags for C in A''s followers: i_follow, follows_me, is_friend',
    (select (i ->> 'i_follow') || (i ->> 'follows_me') || (i ->> 'is_friend') from jsonb_array_elements(pg_temp.list(a, a, 'followers') -> 'items') i
      where (i ->> 'user_id')::uuid = c), 'truetruetrue');
  rep := rep || pg_temp.chk('search by display name', pg_temp.list(a, a, 'followers', 'fb') ->> 'total', '1');
  rep := rep || pg_temp.chk('search with no result', pg_temp.list(a, a, 'followers', 'zzzz') ->> 'total', '0');
  r := pg_temp.list(a, a, 'followers', null, 2, 0);
  rep := rep || pg_temp.chk('paging: 2 + 1, no duplicates', (jsonb_array_length(r -> 'items') + jsonb_array_length(pg_temp.list(a, a, 'followers', null, 2, 2) -> 'items'))::text
    || ' ' || (r ->> 'has_more'), '3 true');
  update public.profiles set is_public = false where id = a;
  rep := rep || pg_temp.chk('private profile: lists hidden from non-friends', pg_temp.list(d, a, 'followers') ->> 'error', 'private');
  rep := rep || pg_temp.chk('private profile: friends still see lists', pg_temp.list(c, a, 'followers') ->> 'ok', 'true');
  update public.profiles set is_public = true where id = a;

  -- Blocking and suspension.
  t := pg_temp.q(a, format('select public.block_user(%L)::text', c));
  rep := rep || pg_temp.chk('block removes follows both ways', (select count(*)::text from public.user_follows where (follower_id = a and followee_id = c) or (follower_id = c and followee_id = a)), '0');
  perform pg_temp.follow(c, b);
  rep := rep || pg_temp.chk('A blocked C, C follows B: A sees the same number in B''s count and B''s list (C hidden)',
    (pg_temp.list(a, b, 'followers') ->> 'total') || ' ' || (pg_temp.list(a, b, 'followers') -> 'counts' ->> 'followers')
      || ' ' || (public.community_card(a, b) ->> 'followers') || ' ' || (public.relationship_state(a, b) -> 'counts' ->> 'followers'), '0 0 0 0');
  rep := rep || pg_temp.chk('other viewers still see C in B''s count and list',
    (pg_temp.list(d, b, 'followers') ->> 'total') || ' ' || (public.community_card(d, b) ->> 'followers') || ' ' || (public.social_counts(b) ->> 'followers'), '1 1 1');
  rep := rep || pg_temp.chk('staff view of B counts C', pg_temp.j(adm, format('select public.admin_get_follow_list(%L, ''followers'', null, 50, 0)::text', b)) ->> 'total', '1');
  perform pg_temp.unfollow(c, b);
  rep := rep || pg_temp.chk('blocked user cannot follow', pg_temp.follow(c, a) ->> 'error', 'unavailable');
  rep := rep || pg_temp.chk('blocker cannot follow the blocked user', pg_temp.follow(a, c) ->> 'error', 'unavailable');
  rep := rep || pg_temp.chk('blocked user cannot read the blocker''s lists', pg_temp.list(c, a, 'followers') ->> 'error', 'unavailable');
  insert into public.account_moderation (user_id, status, suspended_until, reason) values (d, 'suspended', now() + interval '1 day', 'test');
  rep := rep || pg_temp.chk('suspended follower hidden from lists and counts', (pg_temp.list(a, a, 'followers') ->> 'total') || ' ' || (public.social_counts(a) ->> 'followers'), '1 1');
  rep := rep || pg_temp.chk('cannot follow a suspended account', pg_temp.follow(b, d) ->> 'error', 'unavailable');
  rep := rep || pg_temp.chk('suspended account cannot follow', pg_temp.follow(d, b) ->> 'error', 'ERR 42501 account_restricted');

  -- Old app builds: friend-request functions now act on follows.
  t := pg_temp.q(b, format('select public.remove_friend(%L)::text', a));
  rep := rep || pg_temp.chk('remove_friend when not friends', (pg_temp.js(t) ->> 'error'), 'not_friends');
  t := pg_temp.q(a, format('select public.send_friend_request(%L)::text', b));
  rep := rep || pg_temp.chk('send_friend_request = follow (B already follows A -> friends)', (pg_temp.js(t) ->> 'status'), 'friends');
  rep := rep || pg_temp.chk('send_friend_request creates no friend_requests row', (select count(*)::text from public.friend_requests where sender_id = a), '0');
  t := pg_temp.q(a, format('select public.remove_friend(%L)::text', b));
  rep := rep || pg_temp.chk('remove_friend = unfollow', (pg_temp.js(t) ->> 'status') || ' ' || public.community_are_friends(a, b), 'none false');
  rep := rep || pg_temp.chk('friends overview: incoming = follows you', jsonb_array_length(pg_temp.j(a, 'select public.get_friends_overview()::text') -> 'incoming')::text, '1');

  -- Security.
  rep := rep || pg_temp.chk('learner cannot write follows directly', pg_temp.q(a, format('insert into public.user_follows values (%L, %L) returning 1', b, c)), 'ERR 42501%');
  rep := rep || pg_temp.chk('learner cannot read other people''s follow rows', pg_temp.q(d, format('select count(*)::text from public.user_follows where follower_id = %L', b)), '0');
  rep := rep || pg_temp.chk('learner cannot call the internal list', pg_temp.q(a, format('select public.social_list(%L, %L, ''followers'', null, 10, 0, true)::text', a, a)), 'ERR 42501%');
  rep := rep || pg_temp.chk('learner cannot use admin user search', pg_temp.admin(a, '{}', 'joined_desc') ->> 'error', 'ERR 42501 not_authorized');
  rep := rep || pg_temp.chk('anon cannot follow', pg_temp.q(null, format('select public.follow_user(%L)::text', a)), 'ERR 42501%');

  -- Admin user management.
  update public.account_moderation set suspended_until = now() - interval '1 minute' where user_id = d;
  insert into public.xp_transactions (user_id, source_type, amount, award_key) values (a, 'adjustment', 600, 'ft:' || a), (b, 'adjustment', 200, 'ft:' || b);
  r := pg_temp.admin(adm, jsonb_build_object('search', (select username from public.profiles where id = a)), 'joined_desc');
  rep := rep || pg_temp.chk('admin search by username', (r ->> 'total') || ' ' || (r -> 'items' -> 0 ->> 'xp'), '1 600');
  rep := rep || pg_temp.chk('admin search by exact user id', pg_temp.admin(adm, jsonb_build_object('search', b::text), 'joined_desc') -> 'items' -> 0 ->> 'user_id', b::text);
  rep := rep || pg_temp.chk('admin search, no result', pg_temp.admin(adm, '{"search": "nobody-at-all-xyz"}', 'joined_desc') ->> 'total', '0');
  r := pg_temp.admin(adm, '{"search": "f", "joined": "today", "xp_min": 500, "status": "active"}', 'xp_desc');
  rep := rep || pg_temp.chk('combined filters: active, joined today, XP >= 500', (r ->> 'total') || ' ' || (r -> 'items' -> 0 ->> 'user_id'), '1 ' || a::text);
  rep := rep || pg_temp.chk('role filter', pg_temp.admin(adm, '{"role": "admin", "joined": "today"}', 'joined_desc') -> 'items' -> 0 ->> 'user_id', adm::text);
  rep := rep || pg_temp.chk('followers_min filter', (select bool_and((i ->> 'followers')::int >= 1)::text from jsonb_array_elements(pg_temp.admin(adm, '{"followers_min": 1, "joined": "today"}', 'followers_desc', 100) -> 'items') i), 'true');
  rep := rep || pg_temp.chk('activity "never": new accounts that never learned', (select bool_and((i ->> 'last_learning_day') is null)::text
    from jsonb_array_elements(pg_temp.admin(adm, '{"activity": "never", "joined": "today"}', 'joined_desc', 100) -> 'items') i), 'true');
  update public.account_moderation set suspended_until = now() + interval '1 day' where user_id = d;
  rep := rep || pg_temp.chk('status filter: suspended', pg_temp.admin(adm, '{"status": "suspended", "joined": "today"}', 'joined_desc') -> 'items' -> 0 ->> 'user_id', d::text);
  rep := rep || pg_temp.chk('admin follow list includes the suspended account with its status',
    (select string_agg(i ->> 'status', ',') from jsonb_array_elements(pg_temp.j(adm, format('select public.admin_get_follow_list(%L, ''followers'', null, 50, 0)::text', a)) -> 'items') i
      where (i ->> 'user_id')::uuid = d), 'suspended');
  r := pg_temp.admin(adm, '{"joined": "today"}', 'xp_desc', 2, 0);
  t := pg_temp.ids(r) || ',' || pg_temp.ids(pg_temp.admin(adm, '{"joined": "today"}', 'xp_desc', 2, 2)) || ',' || pg_temp.ids(pg_temp.admin(adm, '{"joined": "today"}', 'xp_desc', 2, 4));
  rep := rep || pg_temp.chk('pages 2+2+1 cover the 5 test users once, XP order kept', (r ->> 'total') || ' ' ||
    (select count(distinct x)::text from unnest(string_to_array(t, ',')) x where x <> '') || ' ' || split_part(t, ',', 1),
    '5 5 ' || (select username from public.profiles where id = a));
  rep := rep || pg_temp.chk('sorting is deterministic (same call, same order)', (pg_temp.ids(pg_temp.admin(adm, '{"joined": "today"}', 'friends_desc', 100))
    = pg_temp.ids(pg_temp.admin(adm, '{"joined": "today"}', 'friends_desc', 100)))::text, 'true');
  rep := rep || pg_temp.chk('username sort A-Z', (select bool_and(x.ok)::text from (select lower(i ->> 'username') >= lag(lower(i ->> 'username')) over (order by ord) ok
     from jsonb_array_elements(pg_temp.admin(adm, '{"joined": "today"}', 'username_asc', 100) -> 'items') with ordinality t(i, ord)) x where x.ok is not null), 'true');
  rep := rep || pg_temp.chk('invalid sort refused', pg_temp.admin(adm, '{}', 'drop_table') ->> 'error', 'invalid_sort');
  r := pg_temp.j(adm, format('select public.admin_get_user(%L)::text', a));
  rep := rep || pg_temp.chk('admin user details: XP, social counts, games played',
    (r -> 'learning' ->> 'xp_total') || ' ' || (r -> 'community' ->> 'followers') || ' ' || (r -> 'learning' ->> 'games_played'), '600 1 0');
  rep := rep || pg_temp.chk('admins see no email (owner only)', coalesce(r -> 'user' ->> 'email', 'hidden'), 'hidden');
  rep := rep || pg_temp.chk('push channel for follow notifications', public.push_channel('new_follower') || ' ' || public.push_channel('new_friend'), 'social social');
  rep := rep || pg_temp.chk('Arabic push text for a new follower',
    ((select p.body from public.push_render((select n.id from public.notifications n where n.type = 'new_follower' order by n.created_at limit 1), 'ar') p) like '%بمتابعتك%')::text, 'true');
  rep := rep || pg_temp.chk('English push text for a new friend',
    ((select p.title from public.push_render((select n.id from public.notifications n where n.type = 'new_friend' order by n.created_at limit 1), 'en') p))::text, 'New Friend');

  -- Legacy pending requests (as the migration leaves them: request kept, sender follows the receiver).
  u_e := pg_temp.new_user('le'); u_g := pg_temp.new_user('lg'); u_h := pg_temp.new_user('lh'); u_k := pg_temp.new_user('lk');
  insert into public.friend_requests (sender_id, receiver_id) values (u_e, u_g) returning id into rq;
  insert into public.user_follows (follower_id, followee_id) values (u_e, u_g);
  rep := rep || pg_temp.chk('live request: shown to the receiver and counted in the badge',
    ((public.community_card(u_g, u_e) ->> 'request_id') = rq::text)::text || ' ' || (pg_temp.j(u_g, 'select public.get_community_badges()::text') ->> 'incoming_requests'), 'true 1');
  perform pg_temp.unfollow(u_e, u_g);
  rep := rep || pg_temp.chk('sender unfollowed: request hidden from the card and the badge',
    coalesce(public.community_card(u_g, u_e) ->> 'request_id', 'null') || ' ' || (pg_temp.j(u_g, 'select public.get_community_badges()::text') ->> 'incoming_requests'), 'null 0');
  t := pg_temp.q(u_g, format('select public.respond_friend_request(%L, true)::text', rq));
  rep := rep || pg_temp.chk('accepting a stale request does not recreate any follow',
    (pg_temp.js(t) ->> 'error') || ' ' || (select count(*) from public.user_follows where follower_id in (u_e, u_g) and followee_id in (u_e, u_g)), 'not_found 0');
  t := pg_temp.q(u_g, format('select public.respond_friend_request(%L, false)::text', rq));
  rep := rep || pg_temp.chk('declining a stale request is refused', pg_temp.js(t) ->> 'error', 'not_found');
  t := pg_temp.q(u_e, format('select public.cancel_friend_request(%L)::text', rq));
  rep := rep || pg_temp.chk('cancelling a stale request is refused', pg_temp.js(t) ->> 'error', 'not_found');
  rep := rep || pg_temp.chk('stale request row kept unchanged (still pending, never responded)',
    (select status || ' ' || coalesce(responded_at::text, 'null') from public.friend_requests where id = rq), 'pending null');
  perform pg_temp.follow(u_e, u_g);
  rep := rep || pg_temp.chk('sender follows again: the request is live again', ((public.community_card(u_g, u_e) ->> 'request_id') = rq::text)::text, 'true');
  perform pg_temp.unfollow(u_e, u_g);

  insert into public.friend_requests (sender_id, receiver_id) values (u_h, u_g) returning id into rq2;
  insert into public.user_follows (follower_id, followee_id) values (u_h, u_g);
  t := pg_temp.q(u_g, format('select public.respond_friend_request(%L, true)::text', rq2));
  rep := rep || pg_temp.chk('accepting a live request: friends, request accepted',
    (pg_temp.js(t) ->> 'status') || ' ' || public.community_are_friends(u_g, u_h) || ' ' || (select status from public.friend_requests where id = rq2), 'friends true accepted');
  rep := rep || pg_temp.chk('accept notifies the sender once (new_friend, no friend_accepted duplicate)',
    (select count(*)::text || ' ' || string_agg(type, ',') from public.notifications where user_id = u_h and actor_id = u_g), '1 new_friend');
  perform pg_temp.unfollow(u_h, u_g);
  t := pg_temp.q(u_g, format('select public.respond_friend_request(%L, true)::text', rq2));
  rep := rep || pg_temp.chk('after the sender unfollows, the old request cannot restore the follow',
    (pg_temp.js(t) ->> 'error') || ' ' || public.community_follows(u_h, u_g) || ' ' || public.community_follows(u_g, u_h), 'not_found false true');

  insert into public.friend_requests (sender_id, receiver_id) values (u_k, u_g) returning id into rq3;
  insert into public.user_follows (follower_id, followee_id) values (u_k, u_g);
  perform pg_temp.follow(u_g, u_k);
  rep := rep || pg_temp.chk('already friends: request id no longer shown', coalesce(public.community_card(u_g, u_k) ->> 'request_id', 'null'), 'null');
  t := pg_temp.q(u_k, format('select public.cancel_friend_request(%L)::text', rq3));
  rep := rep || pg_temp.chk('cancelling an old request does not break a friendship', (pg_temp.js(t) ->> 'error') || ' ' || public.community_are_friends(u_g, u_k), 'already_friends true');
  t := pg_temp.q(u_g, format('select public.respond_friend_request(%L, true)::text', rq3));
  rep := rep || pg_temp.chk('accepting when already friends: ok, nothing changed', (pg_temp.js(t) ->> 'status') || ' ' || (select status from public.friend_requests where id = rq3), 'friends pending');

  insert into public.friend_requests (sender_id, receiver_id) values (u_e, u_h) returning id into rq4;
  insert into public.user_follows (follower_id, followee_id) values (u_e, u_h);
  t := pg_temp.q(u_e, format('select public.cancel_friend_request(%L)::text', rq4));
  rep := rep || pg_temp.chk('cancelling a live request: cancelled and the follow removed',
    (pg_temp.js(t) ->> 'status') || ' ' || public.community_follows(u_e, u_h) || ' ' || (select status from public.friend_requests where id = rq4), 'cancelled false cancelled');
  rep := rep || pg_temp.chk('stranger cannot answer someone else''s request', pg_temp.j(u_k, format('select public.respond_friend_request(%L, true)::text', rq)) ->> 'error', 'not_found');

  -- Leaderboard (get_leaderboard) eligibility.
  l_v := pg_temp.new_user('lbv'); l_ok := pg_temp.new_user('lbok'); l_hide := pg_temp.new_user('lbhide'); l_sus := pg_temp.new_user('lbsus');
  l_blk := pg_temp.new_user('lbblk'); l_rev := pg_temp.new_user('lbrev'); l_noname := pg_temp.new_user('lbnoname'); l_priv := pg_temp.new_user('lbpriv');
  insert into public.xp_transactions (user_id, source_type, amount, award_key)
    select x, 'adjustment', 40, 'lb:' || x from unnest(array[l_v, l_ok, l_hide, l_sus, l_blk, l_rev, l_noname, l_priv]) x;
  update public.profiles set show_on_leaderboard = false where id = l_hide;
  update public.profiles set username_chosen = false where id = l_noname;
  update public.profiles set is_public = false where id = l_priv;
  insert into public.account_moderation (user_id, status, suspended_until, reason) values (l_sus, 'suspended', now() + interval '1 day', 'test');
  perform pg_temp.q(l_v, format('select public.block_user(%L)::text', l_blk));
  perform pg_temp.q(l_rev, format('select public.block_user(%L)::text', l_v));
  l_ids := array_to_string(array[l_v, l_ok, l_hide, l_sus, l_blk, l_rev, l_noname, l_priv]::text[], ',');
  rep := rep || pg_temp.chk('weekly: hidden, suspended, blocked (both ways), no-username and private users excluded',
    pg_temp.q(l_v, format('select string_agg(display_name || '':'' || earned_xp, '','' order by display_name) from public.get_leaderboard(''weekly'', false, 100) where user_id = any(string_to_array(%L, '','')::uuid[])', l_ids)), 'lbok:40,lbv:40');
  rep := rep || pg_temp.chk('all-time: same eligibility',
    pg_temp.q(l_v, format('select string_agg(display_name || '':'' || earned_xp, '','' order by display_name) from public.get_leaderboard(''all_time'', false, 100) where user_id = any(string_to_array(%L, '','')::uuid[])', l_ids)), 'lbok:40,lbv:40');
  rep := rep || pg_temp.chk('blocked users still appear for people they did not block',
    pg_temp.q(l_ok, format('select string_agg(display_name, '','' order by display_name) from public.get_leaderboard(''weekly'', false, 100) where user_id = any(string_to_array(%L, '','')::uuid[])', l_ids)), 'lbblk,lbok,lbrev,lbv');
  update public.profiles set show_on_leaderboard = false where id = l_v;
  rep := rep || pg_temp.chk('opted-out user still sees their own row',
    pg_temp.q(l_v, format('select string_agg(display_name, '','' order by display_name) from public.get_leaderboard(''weekly'', false, 100) where user_id = any(string_to_array(%L, '','')::uuid[])', l_ids)), 'lbok,lbv');
  rep := rep || pg_temp.chk('opted-out user hidden from others',
    pg_temp.q(l_ok, format('select count(*)::text from public.get_leaderboard(''weekly'', false, 100) where user_id = %L', l_v)), '0');
  update public.profiles set show_on_leaderboard = true where id = l_v;
  perform pg_temp.follow(l_v, l_ok); perform pg_temp.follow(l_ok, l_v); perform pg_temp.follow(l_v, l_hide); perform pg_temp.follow(l_hide, l_v);
  rep := rep || pg_temp.chk('friends only: friends and self, opted-out friend still hidden',
    pg_temp.q(l_v, format('select string_agg(display_name, '','' order by display_name) from public.get_leaderboard(''weekly'', true, 100) where user_id = any(string_to_array(%L, '','')::uuid[])', l_ids)), 'lbok,lbv');
  rep := rep || pg_temp.chk('ranks are computed over eligible users only (no gaps from hidden users)',
    pg_temp.q(l_v, 'select string_agg(rank_position::text, '','' order by rank_position) from public.get_leaderboard(''weekly'', true, 100)'), '1,1');
  rep := rep || pg_temp.chk('old call with no arguments still works', pg_temp.q(l_v, 'select (count(*) >= 2)::text from public.get_leaderboard()'), 'true');
  t := pg_temp.q(null, 'select count(*)::text from public.get_leaderboard()');
  rep := rep || pg_temp.chk('anon cannot read the leaderboard', case when t = '0' or t like 'ERR 42501%' then 'no rows' else t end, 'no rows');

  -- Notification rules, privacy, owner-only email search, unblock.
  insert into public.user_settings (user_id, notify_friends) values (u_h, false)
    on conflict (user_id) do update set notify_friends = false;
  perform pg_temp.follow(u_k, u_h);
  rep := rep || pg_temp.chk('follow notifications respect the Friends setting (off: none sent)',
    (select count(*)::text from public.notifications where user_id = u_h and actor_id = u_k), '0');
  rep := rep || pg_temp.chk('follow notifications open the follower''s profile',
    (select string_agg(distinct (n.data ->> 'screen') || ':' || ((n.data ->> 'user_id') = a::text)::text, ',') from public.notifications n
      where n.user_id = b and n.actor_id = a and n.type in ('new_follower', 'new_friend')), 'profile:true');
  t := (select u.email from auth.users u where u.id = u_e);
  r := pg_temp.j((select id from public.profiles where role = 'owner'), format('select public.admin_list_users_v2(%L::jsonb, ''joined_desc'', 10, 0)::text', jsonb_build_object('search', t)));
  rep := rep || pg_temp.chk('owner can search by email (and sees it)',
    case when (select id from public.profiles where role = 'owner') is null then 'no owner account' else (r ->> 'total') || ' ' || ((r -> 'items' -> 0 ->> 'email') = t)::text end, '1 true');
  rep := rep || pg_temp.chk('admin cannot search by email',
    pg_temp.admin(adm, jsonb_build_object('search', t), 'joined_desc') ->> 'total', '0');
  update public.profiles set is_public = false where id = u_g;
  r := pg_temp.list(l_ok, u_g, 'followers');
  rep := rep || pg_temp.chk('private profile: counts still shown, people hidden',
    (r ->> 'error') || ' ' || (r -> 'counts' ->> 'followers') || ' ' || coalesce(r ->> 'items', 'none'), 'private 1 none');
  update public.profiles set is_public = true where id = u_g;
  t := pg_temp.q(a, format('select public.unblock_user(%L)::text', c));
  rep := rep || pg_temp.chk('after unblocking, following works again', (pg_temp.follow(c, a) ->> 'status'), 'following');
  exception when others then
    rep := rep || ('FAIL  the test stopped early: ' || sqlstate || ' ' || sqlerrm);
  end;
  select count(*) filter (where x like 'FAIL%') into n_failed from unnest(rep) x;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', array_to_string(rep, E'\n'), cardinality(rep), n_failed,
    case when n_failed = 0 then ' -- ALL PASSED' else '' end;
end $$;

rollback;
