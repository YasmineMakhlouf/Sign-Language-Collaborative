-- Community 2b/3: friend, block, report, search and suggestion functions.
-- All writes go through these SECURITY DEFINER functions, which check auth.uid() and every rule on the server.
-- Results are jsonb objects: {"ok": true, ...} or {"ok": false, "error": "<code>"}.
-- remove_friend / block_user / unblock_user are in 2b2 (report_user calls block_user only when asked to block).

-- 4. Internal helpers (not callable by app users).
create or replace function public.community_err(p_code text) returns jsonb
language sql immutable set search_path = '' as $$ select jsonb_build_object('ok', false, 'error', p_code) $$;

create or replace function public.community_blocked(p_a uuid, p_b uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select exists (select 1 from public.user_blocks b
                  where (b.blocker_id = p_a and b.blocked_id = p_b) or (b.blocker_id = p_b and b.blocked_id = p_a));
$$;

create or replace function public.community_are_friends(p_a uuid, p_b uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select exists (select 1 from public.friendships f where f.user_low = least(p_a, p_b) and f.user_high = greatest(p_a, p_b));
$$;

create or replace function public.community_friend_ids(p_user uuid) returns setof uuid
language sql stable security definer set search_path = '' as $$
  select case when f.user_low = p_user then f.user_high else f.user_low end
    from public.friendships f where f.user_low = p_user or f.user_high = p_user;
$$;

-- What one user may see about another. Never includes email, age group or role.
-- Bio and interests are shown only to the user themself, friends, or when the profile is public.
create or replace function public.community_card(p_viewer uuid, p_target uuid) returns jsonb
language sql stable security definer set search_path = '' as $$
  select jsonb_build_object(
    'user_id', p.id,
    'username', p.username,
    'display_name', p.display_name,
    'avatar_path', p.avatar_path,
    'bio', case when p.id = p_viewer or p.is_public or f.user_low is not null then p.bio end,
    'learning_interests', case when p.id = p_viewer or p.is_public or f.user_low is not null
                               then to_jsonb(p.learning_interests) else '[]'::jsonb end,
    'is_public', p.is_public,
    'relation', case when p.id = p_viewer then 'self'
                     when exists (select 1 from public.user_blocks b where b.blocker_id = p_viewer and b.blocked_id = p.id) then 'blocked'
                     when f.user_low is not null then 'friend'
                     when o.id is not null then 'outgoing'
                     when i.id is not null then 'incoming'
                     else 'none' end,
    'request_id', coalesce(o.id, i.id),
    'friends_since', f.created_at,
    'mutual_friends', (select count(*) from (select public.community_friend_ids(p_viewer)
                                             intersect select public.community_friend_ids(p.id)) m),
    'can_message', f.user_low is not null and p.allow_messages_from = 'friends'
                   and coalesce((select v.allow_messages_from = 'friends' from public.profiles v where v.id = p_viewer), false)
                   and not public.community_blocked(p_viewer, p.id))
  from public.profiles p
  left join public.friendships f on f.user_low = least(p.id, p_viewer) and f.user_high = greatest(p.id, p_viewer)
  left join public.friend_requests o on o.sender_id = p_viewer and o.receiver_id = p.id and o.status = 'pending'
  left join public.friend_requests i on i.sender_id = p.id and i.receiver_id = p_viewer and i.status = 'pending'
  where p.id = p_target;
$$;

create or replace function public.community_require_user() returns uuid
language plpgsql stable security definer set search_path = '' as $$
begin
  if auth.uid() is null then
    raise exception 'not_authenticated' using errcode = '42501';
  end if;
  return auth.uid();
end;
$$;

revoke execute on function public.community_err(text), public.community_blocked(uuid, uuid),
  public.community_are_friends(uuid, uuid), public.community_friend_ids(uuid), public.community_card(uuid, uuid),
  public.community_require_user() from public, anon, authenticated;

-- 5. Search by username. Exact username (any case) finds anyone with a username;
--    partial matches only find public profiles. Blocked users (either way) never appear.
create or replace function public.search_users(p_query text, p_limit integer default 20) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  q text := btrim(coalesce(p_query, ''));
  v_items jsonb;
begin
  if left(q, 1) = '@' then q := substr(q, 2); end if;
  q := lower(q);
  if char_length(q) < 2 or char_length(q) > 20 or q !~ '^[a-z0-9_]+$' then
    return jsonb_build_object('ok', true, 'items', '[]'::jsonb);
  end if;
  select coalesce(jsonb_agg(public.community_card(v_me, s.id) order by s.rank, s.uname), '[]'::jsonb) into v_items
  from (select p.id, lower(p.username) as uname,
               case when lower(p.username) = q then 0 when lower(p.username) like q || '%' then 1 else 2 end as rank
          from public.profiles p
         where p.username is not null and p.id <> v_me
           and (lower(p.username) = q or (p.is_public and position(q in lower(p.username)) > 0))
           and not public.community_blocked(v_me, p.id)
         order by 3, 2
         limit least(greatest(coalesce(p_limit, 20), 1), 30)) s;
  return jsonb_build_object('ok', true, 'items', v_items);
end;
$$;

-- 6. One profile (for the profile preview). Hidden when the other user blocked the viewer.
create or replace function public.get_community_profile(p_user uuid) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_user is null or not exists (select 1 from public.profiles p where p.id = p_user and (p.username is not null or p.id = v_me))
     or exists (select 1 from public.user_blocks b where b.blocker_id = p_user and b.blocked_id = v_me) then
    return public.community_err('not_found');
  end if;
  return jsonb_build_object('ok', true, 'user', public.community_card(v_me, p_user));
end;
$$;

-- 7. Friend requests. One pending request per pair (existing unique index), no self requests,
--    20 requests per hour, at most 50 waiting, and 24 hours before asking again after a decline.
--    If the other user already asked you, sending a request accepts theirs.
create or replace function public.send_friend_request(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_req public.friend_requests;
  v_id uuid;
begin
  if not exists (select 1 from public.profiles where id = v_me and username is not null) then
    return public.community_err('username_required');
  end if;
  if p_user is null or p_user = v_me then return public.community_err('invalid_user'); end if;
  if not exists (select 1 from public.profiles where id = p_user and username is not null)
     or public.community_blocked(v_me, p_user) then
    return public.community_err('unavailable');
  end if;

  -- Serialize everything about this pair so two taps (or both users at once) can't race.
  perform pg_advisory_xact_lock(hashtextextended(least(v_me, p_user)::text || greatest(v_me, p_user)::text, 0));

  if public.community_are_friends(v_me, p_user) then return public.community_err('already_friends'); end if;

  select * into v_req from public.friend_requests
   where sender_id = p_user and receiver_id = v_me and status = 'pending' for update;
  if found then
    update public.friend_requests set status = 'accepted', responded_at = now() where id = v_req.id;
    insert into public.friendships (user_low, user_high) values (least(v_me, p_user), greatest(v_me, p_user))
      on conflict do nothing;
    return jsonb_build_object('ok', true, 'status', 'friends', 'request_id', v_req.id);
  end if;

  select id into v_id from public.friend_requests where sender_id = v_me and receiver_id = p_user and status = 'pending';
  if found then
    return jsonb_build_object('ok', true, 'status', 'pending', 'request_id', v_id, 'duplicate', true);
  end if;

  if exists (select 1 from public.friend_requests where sender_id = v_me and receiver_id = p_user
               and status = 'declined' and responded_at > now() - interval '24 hours') then
    return public.community_err('cooldown');
  end if;
  if (select count(*) from public.friend_requests where sender_id = v_me and created_at > now() - interval '1 hour') >= 20 then
    return public.community_err('rate_limited');
  end if;
  if (select count(*) from public.friend_requests where sender_id = v_me and status = 'pending') >= 50 then
    return public.community_err('too_many_pending');
  end if;

  insert into public.friend_requests (sender_id, receiver_id, status) values (v_me, p_user, 'pending') returning id into v_id;
  return jsonb_build_object('ok', true, 'status', 'pending', 'request_id', v_id);
end;
$$;

create or replace function public.respond_friend_request(p_request_id uuid, p_accept boolean) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_req public.friend_requests;
begin
  select * into v_req from public.friend_requests where id = p_request_id and receiver_id = v_me for update;
  if not found or v_req.status <> 'pending' then return public.community_err('not_found'); end if;

  if not coalesce(p_accept, false) then
    update public.friend_requests set status = 'declined', responded_at = now() where id = v_req.id;
    return jsonb_build_object('ok', true, 'status', 'declined');
  end if;
  if public.community_blocked(v_me, v_req.sender_id) then
    update public.friend_requests set status = 'declined', responded_at = now() where id = v_req.id;
    return public.community_err('unavailable');
  end if;

  update public.friend_requests set status = 'accepted', responded_at = now() where id = v_req.id;
  insert into public.friendships (user_low, user_high)
    values (least(v_me, v_req.sender_id), greatest(v_me, v_req.sender_id)) on conflict do nothing;
  return jsonb_build_object('ok', true, 'status', 'friends', 'user_id', v_req.sender_id);
end;
$$;

create or replace function public.cancel_friend_request(p_request_id uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  update public.friend_requests set status = 'cancelled', responded_at = now()
   where id = p_request_id and sender_id = v_me and status = 'pending';
  if not found then return public.community_err('not_found'); end if;
  return jsonb_build_object('ok', true, 'status', 'cancelled');
end;
$$;

-- 9. Reports: at most 10 per day; the same open report within a day is not repeated. Optional block.
create or replace function public.report_user(p_user uuid, p_reason text, p_details text default null,
                                              p_block boolean default false) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_details text := nullif(btrim(coalesce(p_details, '')), '');
  v_id uuid;
begin
  if p_user is null or p_user = v_me or not exists (select 1 from public.profiles where id = p_user) then
    return public.community_err('invalid_user');
  end if;
  if p_reason is null or p_reason not in ('spam', 'harassment', 'inappropriate', 'impersonation', 'safety', 'other') then
    return public.community_err('invalid_reason');
  end if;
  if char_length(coalesce(v_details, '')) > 500 then return public.community_err('too_long'); end if;

  select id into v_id from public.user_reports
   where reporter_id = v_me and reported_id = p_user and status = 'open' and created_at > now() - interval '24 hours'
   limit 1;
  if v_id is null then
    if (select count(*) from public.user_reports where reporter_id = v_me and created_at > now() - interval '24 hours') >= 10 then
      return public.community_err('rate_limited');
    end if;
    insert into public.user_reports (reporter_id, reported_id, reason, details)
      values (v_me, p_user, p_reason, v_details) returning id into v_id;
  end if;
  if coalesce(p_block, false) then perform public.block_user(p_user); end if;
  return jsonb_build_object('ok', true, 'report_id', v_id, 'blocked', coalesce(p_block, false));
end;
$$;

-- 10. Friends, requests and blocked users in one call.
create or replace function public.get_friends_overview() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  return jsonb_build_object(
    'ok', true,
    'friends', coalesce((select jsonb_agg(public.community_card(v_me, x.id) order by lower(p.username))
                           from public.community_friend_ids(v_me) x(id) join public.profiles p on p.id = x.id), '[]'::jsonb),
    'incoming', coalesce((select jsonb_agg(public.community_card(v_me, r.sender_id)
                                           || jsonb_build_object('requested_at', r.created_at) order by r.created_at desc)
                            from public.friend_requests r
                           where r.receiver_id = v_me and r.status = 'pending'
                             and not public.community_blocked(v_me, r.sender_id)), '[]'::jsonb),
    'outgoing', coalesce((select jsonb_agg(public.community_card(v_me, r.receiver_id)
                                           || jsonb_build_object('requested_at', r.created_at) order by r.created_at desc)
                            from public.friend_requests r
                           where r.sender_id = v_me and r.status = 'pending'), '[]'::jsonb),
    'blocked', coalesce((select jsonb_agg(public.community_card(v_me, b.blocked_id) order by b.created_at desc)
                           from public.user_blocks b where b.blocker_id = v_me), '[]'::jsonb));
end;
$$;

-- 11. Suggestions: public profiles that opted in, scored by mutual friends (x3) and shared interests (x2).
--     Users with nothing in common are not suggested. No location, no AI.
create or replace function public.suggest_users(p_limit integer default 10) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_interests text[] := coalesce((select learning_interests from public.profiles where id = v_me), '{}');
  v_items jsonb;
begin
  with mine as (select x.id from public.community_friend_ids(v_me) x(id)),
  cand as (
    select p.id, lower(p.username) as uname,
           (select count(*) from public.community_friend_ids(p.id) y(id) where y.id in (select id from mine)) as mutual,
           (select coalesce(jsonb_agg(i order by i), '[]'::jsonb) from unnest(p.learning_interests) i where i = any (v_interests)) as shared
      from public.profiles p
     where p.id <> v_me and p.username is not null and p.is_public and p.show_in_suggestions
       and p.id not in (select id from mine)
       and not public.community_blocked(v_me, p.id)
       and not exists (select 1 from public.friend_requests r where r.status = 'pending'
                         and ((r.sender_id = v_me and r.receiver_id = p.id) or (r.sender_id = p.id and r.receiver_id = v_me)))
  ),
  scored as (
    select c.*, c.mutual * 3 + jsonb_array_length(c.shared) * 2 as score from cand c
     where c.mutual > 0 or jsonb_array_length(c.shared) > 0
     order by score desc, c.uname
     limit least(greatest(coalesce(p_limit, 10), 1), 20)
  )
  select coalesce(jsonb_agg(public.community_card(v_me, s.id) || jsonb_build_object('shared_interests', s.shared)
                            order by s.score desc, s.uname), '[]'::jsonb)
    into v_items from scored s;
  return jsonb_build_object('ok', true, 'items', v_items);
end;
$$;

revoke execute on function public.search_users(text, integer), public.get_community_profile(uuid),
  public.send_friend_request(uuid), public.respond_friend_request(uuid, boolean), public.cancel_friend_request(uuid),
  public.report_user(uuid, text, text, boolean), public.get_friends_overview(), public.suggest_users(integer)
  from public, anon;
grant execute on function public.search_users(text, integer), public.get_community_profile(uuid),
  public.send_friend_request(uuid), public.respond_friend_request(uuid, boolean), public.cancel_friend_request(uuid),
  public.report_user(uuid, text, text, boolean), public.get_friends_overview(), public.suggest_users(integer)
  to authenticated;
