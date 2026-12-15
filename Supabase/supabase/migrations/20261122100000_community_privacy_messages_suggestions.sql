-- Community privacy, messaging and suggestions (2026-11-22). Incremental; 20261121230000 is not changed.
-- ADDITIVE: one new column (profiles.searchable). No row, table or column is deleted. learning_interests is kept.
-- Settings, each enforced here:
--   is_public            Public profile: bio and the Followers / Following lists are visible to everyone. Private: only to
--                        the owner and friends (mutual follows). Name, avatar and counts stay visible.
--   searchable           Searchable profile: part of the username finds you in search. Off: only the exact username does.
--                        Starts equal to is_public, because the old "Searchable profile" switch wrote is_public.
--   show_in_suggestions  Show in suggestions: recommended to others (public profiles only, as before).
--   allow_messages_from  'friends' or 'nobody': chats need friends who both allow messages.
-- Blocks (either direction) and suspended / banned accounts override all of these.

do $$
begin
  if not exists (select 1 from information_schema.columns
                  where table_schema = 'public' and table_name = 'profiles' and column_name = 'searchable') then
    alter table public.profiles add column searchable boolean not null default false;
    alter table public.profiles disable trigger set_updated_at;
    update public.profiles set searchable = true where is_public;
    alter table public.profiles enable trigger set_updated_at;
  end if;
end $$;
grant select (searchable) on public.profiles to anon, authenticated;
grant update (searchable) on public.profiles to authenticated;

-- Public profile rows (direct table reads) are hidden from blocked users and when the account is suspended or banned.
create or replace function public.profile_publicly_readable(p_target uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select public.account_status(p_target) = 'active' and not public.community_blocked(auth.uid(), p_target) $$;
revoke all on function public.profile_publicly_readable(uuid) from public, anon;
grant execute on function public.profile_publicly_readable(uuid) to authenticated;

drop policy if exists profiles_read_public on public.profiles;
create policy profiles_read_public on public.profiles for select to authenticated
  using (is_public is true and public.profile_publicly_readable(id));

create or replace function public.message_status(p_viewer uuid, p_target uuid) returns text
language sql stable security definer set search_path = '' as $$
  select case
    when p_viewer is null or p_target is null then 'unavailable'
    when p_viewer = p_target then 'self'
    when public.community_blocked(p_viewer, p_target) then 'unavailable'
    when public.account_status(p_target) <> 'active' or public.account_status(p_viewer) <> 'active' then 'unavailable'
    when not public.community_are_friends(p_viewer, p_target) then 'not_friends'
    when coalesce((select v.allow_messages_from from public.profiles v where v.id = p_viewer), 'nobody') <> 'friends' then 'you_off'
    when coalesce((select t.allow_messages_from from public.profiles t where t.id = p_target), 'nobody') <> 'friends' then 'they_off'
    else 'ok' end $$;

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
    'lists_visible', p.id = p_viewer or p.is_public or rel.friend,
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

create or replace function public.get_community_profile(p_user uuid)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_user is null or not exists (select 1 from public.profiles p where p.id = p_user and (p.username is not null or p.id = v_me))
     or exists (select 1 from public.user_blocks b where b.blocker_id = p_user and b.blocked_id = v_me)
     or (p_user <> v_me and public.account_status(p_user) <> 'active') then
    return public.community_err('not_found');
  end if;
  return jsonb_build_object('ok', true, 'user', public.community_card(v_me, p_user));
end;
$$;

create or replace function public.search_users(p_query text, p_limit integer default 20)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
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
           and (lower(p.username) = q or (p.searchable and position(q in lower(p.username)) > 0))
           and public.account_status(p.id) = 'active'
           and not public.community_blocked(v_me, p.id)
         order by 3, 2
         limit least(greatest(coalesce(p_limit, 20), 1), 30)) s;
  return jsonb_build_object('ok', true, 'items', v_items);
end;
$$;

create or replace function public.browse_public_profiles(search_text text default null, max_results integer default 20)
returns table(user_id uuid, username text, display_name text, avatar_path text, bio text)
language sql stable security definer set search_path = '' as $$
  select p.id, p.username, p.display_name, p.avatar_path, p.bio
    from public.profiles p
   where auth.uid() is not null and p.is_public and p.searchable and p.username is not null and p.username_chosen
     and public.account_status(p.id) = 'active' and not public.community_blocked(auth.uid(), p.id)
     and (search_text is null or p.username ilike '%' || replace(replace(search_text, '%', '\%'), '_', '\_') || '%' escape '\')
   order by p.username limit least(greatest(coalesce(max_results, 20), 1), 50);
$$;

-- Suggestions without a fixed page order: p_exclude holds the people already shown in this round, so Refresh returns the
-- next best eligible learners (mutual friends first, then a daily rotation). Empty items + has_more false: nobody else.
create or replace function public.suggest_users_refresh(p_limit integer default 10, p_exclude uuid[] default null) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_limit int := least(greatest(coalesce(p_limit, 10), 1), 20);
  v_exclude uuid[] := coalesce(p_exclude[1:300], '{}'::uuid[]);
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
       and not (p.id = any (v_exclude))
       and public.account_status(p.id) = 'active'
       and not public.community_follows(v_me, p.id)
       and not public.community_blocked(v_me, p.id)
       and not exists (select 1 from public.suggestion_dismissals d where d.user_id = v_me and d.dismissed_id = p.id)
     order by mutual desc, rotation
     limit v_limit + 1)
  select array_agg(c.id order by c.mutual desc, c.rotation) into v_ids from cand c;

  select coalesce(jsonb_agg(public.community_card(v_me, x.id) order by x.ord), '[]'::jsonb) into v_items
    from unnest(coalesce(v_ids[1:v_limit], '{}'::uuid[])) with ordinality as x(id, ord);

  return jsonb_build_object('ok', true, 'items', v_items, 'has_more', coalesce(array_length(v_ids, 1), 0) > v_limit,
                            'next_offset', 0, 'excluded', cardinality(v_exclude));
end $$;

create or replace function public.get_or_create_conversation(p_user uuid)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_id uuid;
  v_status text;
begin
  if p_user is null or p_user = v_me then return public.community_err('invalid_user'); end if;
  if not exists (select 1 from public.profiles where id = p_user) or public.community_blocked(v_me, p_user) then
    return public.community_err('unavailable');
  end if;
  select id into v_id from public.conversations where user_low = least(v_me, p_user) and user_high = greatest(v_me, p_user);
  if v_id is null then
    v_status := public.message_status(v_me, p_user);
    if v_status = 'not_friends' then return public.community_err('not_friends'); end if;
    if v_status in ('you_off', 'they_off') then return public.community_err('messages_off'); end if;
    if v_status <> 'ok' then return public.community_err('unavailable'); end if;
    insert into public.conversations (user_low, user_high) values (least(v_me, p_user), greatest(v_me, p_user))
      on conflict (user_low, user_high) do nothing returning id into v_id;
    if v_id is null then
      select id into v_id from public.conversations where user_low = least(v_me, p_user) and user_high = greatest(v_me, p_user);
    end if;
    insert into public.conversation_participants (conversation_id, user_id) values (v_id, v_me), (v_id, p_user)
      on conflict do nothing;
  end if;
  return jsonb_build_object('ok', true, 'conversation_id', v_id, 'other', public.community_card(v_me, p_user),
    'other_last_read_at', (select last_read_at from public.conversation_participants where conversation_id = v_id and user_id = p_user));
end;
$$;

create or replace function public.send_message(p_conversation_id uuid, p_client_id uuid, p_body text)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_conv public.conversations;
  v_other uuid;
  v_body text := btrim(coalesce(p_body, ''));
  v_msg public.messages;
begin
  select * into v_conv from public.conversations where id = p_conversation_id;
  if not found or v_me not in (v_conv.user_low, v_conv.user_high) then return public.community_err('not_found'); end if;
  if p_client_id is null then return public.community_err('invalid_client_id'); end if;

  select * into v_msg from public.messages where sender_id = v_me and client_id = p_client_id;
  if found then
    if v_msg.conversation_id <> p_conversation_id then return public.community_err('invalid_client_id'); end if;
    return jsonb_build_object('ok', true, 'message', to_jsonb(v_msg), 'duplicate', true);
  end if;

  v_other := case when v_conv.user_low = v_me then v_conv.user_high else v_conv.user_low end;
  if v_body = '' then return public.community_err('empty'); end if;
  if char_length(v_body) > 1000 then return public.community_err('too_long'); end if;
  if public.community_blocked(v_me, v_other) or public.account_status(v_other) <> 'active' then return public.community_err('unavailable'); end if;
  if not public.community_are_friends(v_me, v_other) then return public.community_err('not_friends'); end if;
  if exists (select 1 from public.profiles where id in (v_me, v_other) and allow_messages_from <> 'friends') then
    return public.community_err('messages_off');
  end if;
  if (select count(*) from public.messages where sender_id = v_me and created_at > clock_timestamp() - interval '1 minute') >= 30 then
    return public.community_err('rate_limited');
  end if;
  if (select count(*) from public.messages where sender_id = v_me and created_at > clock_timestamp() - interval '1 day') >= 1000 then
    return public.community_err('rate_limited');
  end if;

  insert into public.messages (conversation_id, sender_id, client_id, body)
    values (p_conversation_id, v_me, p_client_id, v_body)
    on conflict (sender_id, client_id) do nothing
    returning * into v_msg;
  if v_msg.id is null then
    select * into v_msg from public.messages where sender_id = v_me and client_id = p_client_id;
    return jsonb_build_object('ok', true, 'message', to_jsonb(v_msg), 'duplicate', true);
  end if;

  update public.conversations set last_message_at = v_msg.created_at, last_message_id = v_msg.id where id = p_conversation_id;
  update public.conversation_participants set last_read_at = greatest(last_read_at, v_msg.created_at)
   where conversation_id = p_conversation_id and user_id = v_me;
  return jsonb_build_object('ok', true, 'message', to_jsonb(v_msg), 'duplicate', false);
end;
$$;

create or replace function public.send_message_v2(p_conversation_id uuid, p_client_id uuid, p_body text, p_reply_to uuid default null)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_conv public.conversations;
  v_other uuid;
  v_body text := btrim(coalesce(p_body, ''));
  v_msg public.messages;
  v_orig public.messages;
  v_preview jsonb;
begin
  select * into v_conv from public.conversations where id = p_conversation_id;
  if not found or v_me not in (v_conv.user_low, v_conv.user_high) then return public.community_err('not_found'); end if;
  if p_client_id is null then return public.community_err('invalid_client_id'); end if;

  select * into v_msg from public.messages where sender_id = v_me and client_id = p_client_id;
  if found then
    if v_msg.conversation_id <> p_conversation_id then return public.community_err('invalid_client_id'); end if;
    return jsonb_build_object('ok', true, 'message', to_jsonb(v_msg), 'duplicate', true);
  end if;

  v_other := case when v_conv.user_low = v_me then v_conv.user_high else v_conv.user_low end;
  if v_body = '' then return public.community_err('empty'); end if;
  if char_length(v_body) > 1000 then return public.community_err('too_long'); end if;
  if public.community_blocked(v_me, v_other) or public.account_status(v_other) <> 'active' then return public.community_err('unavailable'); end if;
  if not public.community_are_friends(v_me, v_other) then return public.community_err('not_friends'); end if;
  if exists (select 1 from public.profiles where id in (v_me, v_other) and allow_messages_from <> 'friends') then
    return public.community_err('messages_off');
  end if;
  if (select count(*) from public.messages where sender_id = v_me and created_at > clock_timestamp() - interval '1 minute') >= 30 then
    return public.community_err('rate_limited');
  end if;
  if (select count(*) from public.messages where sender_id = v_me and created_at > clock_timestamp() - interval '1 day') >= 1000 then
    return public.community_err('rate_limited');
  end if;

  if p_reply_to is not null then
    select * into v_orig from public.messages where id = p_reply_to and conversation_id = p_conversation_id;
    if not found or v_orig.deleted_at is not null or v_orig.hidden_at is not null
       or exists (select 1 from public.message_hidden_for h where h.message_id = v_orig.id and h.user_id = v_me) then
      return public.community_err('reply_unavailable');
    end if;
    v_preview := jsonb_build_object('id', v_orig.id, 'sender_id', v_orig.sender_id, 'body', left(v_orig.body, 140));
  end if;

  insert into public.messages (conversation_id, sender_id, client_id, body, reply_to_id, reply_preview)
    values (p_conversation_id, v_me, p_client_id, v_body, p_reply_to, v_preview)
    on conflict (sender_id, client_id) do nothing
    returning * into v_msg;
  if v_msg.id is null then
    select * into v_msg from public.messages where sender_id = v_me and client_id = p_client_id;
    return jsonb_build_object('ok', true, 'message', to_jsonb(v_msg), 'duplicate', true);
  end if;

  update public.conversations set last_message_at = v_msg.created_at, last_message_id = v_msg.id where id = p_conversation_id;
  update public.conversation_participants set last_read_at = greatest(last_read_at, v_msg.created_at)
   where conversation_id = p_conversation_id and user_id = v_me;
  return jsonb_build_object('ok', true, 'message', to_jsonb(v_msg), 'duplicate', false);
end;
$$;

create or replace function public.toggle_reaction(p_message_id uuid, p_reaction text)
returns jsonb language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_msg public.messages;
  v_conv public.conversations;
  v_other uuid;
  v_active boolean;
  v_summary jsonb;
begin
  if p_reaction is null or p_reaction not in ('like', 'love', 'laugh', 'wow', 'sad', 'clap') then
    return public.community_err('invalid_reaction');
  end if;
  select m.* into v_msg from public.messages m join public.conversations c on c.id = m.conversation_id
   where m.id = p_message_id and v_me in (c.user_low, c.user_high)
   for update of m;
  if not found or exists (select 1 from public.message_hidden_for h where h.message_id = p_message_id and h.user_id = v_me) then
    return public.community_err('not_found');
  end if;
  if v_msg.deleted_at is not null or v_msg.hidden_at is not null then return public.community_err('message_unavailable'); end if;

  select * into v_conv from public.conversations where id = v_msg.conversation_id;
  v_other := case when v_conv.user_low = v_me then v_conv.user_high else v_conv.user_low end;
  if public.community_blocked(v_me, v_other) or public.account_status(v_other) <> 'active' then return public.community_err('unavailable'); end if;
  if not public.community_are_friends(v_me, v_other) then return public.community_err('not_friends'); end if;
  if exists (select 1 from public.profiles where id in (v_me, v_other) and allow_messages_from <> 'friends') then
    return public.community_err('messages_off');
  end if;
  if (select count(*) from public.message_reactions where user_id = v_me and updated_at > clock_timestamp() - interval '1 minute') >= 60 then
    return public.community_err('rate_limited');
  end if;

  insert into public.message_reactions as r (message_id, user_id, reaction) values (p_message_id, v_me, p_reaction)
    on conflict (message_id, user_id, reaction) do update set active = not r.active, updated_at = clock_timestamp()
    returning active into v_active;
  if v_active then
    update public.message_reactions set active = false, updated_at = clock_timestamp()
     where message_id = p_message_id and user_id = v_me and reaction <> p_reaction and active;
  end if;

  select coalesce(jsonb_agg(jsonb_build_object('r', x.reaction, 'n', x.n, 'u', x.u) order by x.first_at, x.reaction), '[]'::jsonb)
    into v_summary
    from (select reaction, count(*) as n, jsonb_agg(user_id order by updated_at) as u, min(updated_at) as first_at
            from public.message_reactions where message_id = p_message_id and active group by reaction) x;
  update public.messages set reactions = v_summary where id = p_message_id returning * into v_msg;
  return jsonb_build_object('ok', true, 'active', v_active, 'reaction', p_reaction, 'message', to_jsonb(v_msg));
end $$;

revoke all on function public.message_status(uuid, uuid) from public, anon, authenticated;
revoke all on function public.suggest_users_refresh(integer, uuid[]) from public, anon;
grant execute on function public.suggest_users_refresh(integer, uuid[]) to authenticated;
