-- Usernames 2: new accounts that haven't chosen their username yet (still on the user_12345 placeholder) can't be
-- found in search or suggestions and can't receive friend requests. Accounts that already exist are unaffected
-- (their username_chosen is true). Only the visibility conditions change.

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
         where p.username is not null and p.username_chosen and p.id <> v_me
           and (lower(p.username) = q or (p.is_public and position(q in lower(p.username)) > 0))
           and not public.community_blocked(v_me, p.id)
         order by 3, 2
         limit least(greatest(coalesce(p_limit, 20), 1), 30)) s;
  return jsonb_build_object('ok', true, 'items', v_items);
end;
$$;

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
  if not exists (select 1 from public.profiles where id = p_user and username is not null and username_chosen)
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
     where p.id <> v_me and p.username is not null and p.username_chosen and p.is_public and p.show_in_suggestions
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
