-- SAFE ROLLED-BACK TEST of migrations/20261122100000_community_privacy_messages_suggestions.sql.
-- Paste this whole file into the Supabase SQL Editor and press Run once, then run:  rollback;
-- BEGIN opens one transaction; the migration and tests/community_privacy_messages_test.sql run inside it with temporary
-- users; the last block raises "TEST REPORT ...", which aborts the transaction, so nothing is kept. This file has no COMMIT.
-- Expected: an error panel whose message starts with "TEST REPORT" and ends with "-- ALL PASSED".
begin;

create temp table if not exists t_before as
  select (select count(*) from public.profiles) profiles,
         (select md5(coalesce(string_agg(pr.id::text || pr.is_public || pr.show_in_suggestions || pr.allow_messages_from
                    || coalesce(array_to_string(pr.learning_interests, ','), ''), ',' order by pr.id), '')) from public.profiles pr) settings_md5,
         (select count(*) from public.messages) messages,
         (select count(*) from public.conversations) conversations,
         (select count(*) from public.user_follows) follows,
         (select count(*) from public.notifications) notifications;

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

create or replace function pg_temp.new_user(p_name text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_name || substr(md5(random()::text), 1, 6) || '@test.invalid', '', now(), '{}',
          jsonb_build_object('display_name', p_name), now(), now());
  update public.profiles set username = p_name || substr(md5(v::text), 1, 5), username_chosen = true, is_public = true, searchable = true,
         display_name = p_name, bio = 'bio of ' || p_name where id = v;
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
create or replace function pg_temp.card(v uuid, u uuid) returns jsonb language sql as $$ select pg_temp.j(v, format('select public.get_community_profile(%L)::text', u)) $$;
create or replace function pg_temp.list(v uuid, u uuid, k text) returns jsonb language sql as $$
  select pg_temp.j(v, format('select public.get_follow_list(%L, %L, null, 30, 0)::text', u, k)) $$;
create or replace function pg_temp.found(v uuid, q text, target uuid) returns text language sql as $$
  select (exists (select 1 from jsonb_array_elements(pg_temp.j(v, format('select public.search_users(%L, 30)::text', q)) -> 'items') i
                   where (i ->> 'user_id')::uuid = target))::text $$;
create or replace function pg_temp.sugg(v uuid, ex uuid[], lim int default 20) returns jsonb language sql as $$
  select pg_temp.j(v, format('select public.suggest_users_refresh(%s, %L::uuid[])::text', lim, ex)) $$;
create or replace function pg_temp.ids(r jsonb, p_only uuid[]) returns text language sql as $$
  select coalesce(string_agg(i ->> 'display_name', ',' order by ord), '') from jsonb_array_elements(r -> 'items') with ordinality t(i, ord)
   where (i ->> 'user_id')::uuid = any (p_only) $$;
create or replace function pg_temp.conv(v uuid, u uuid) returns jsonb language sql as $$ select pg_temp.j(v, format('select public.get_or_create_conversation(%L)::text', u)) $$;
create or replace function pg_temp.send(v uuid, c uuid) returns jsonb language sql as $$
  select pg_temp.j(v, format('select public.send_message_v2(%L, %L, ''hello'')::text', c, gen_random_uuid())) $$;

do $$
declare
  a uuid; b uuid; c uuid; d uuid; e uuid; f uuid; g uuid; h uuid; m uuid; x uuid; n uuid; s1 uuid; s2 uuid; s3 uuid;
  r jsonb; t text; cid uuid; cid2 uuid; seen uuid[]; first_ids uuid[]; rep text[] := '{}'; n_failed int; uname text; test_users uuid[];
begin
  begin
  rep := rep || pg_temp.chk('migration: searchable starts equal to is_public for every existing profile',
    (select count(*)::text from public.profiles where searchable is distinct from is_public), '0');
  rep := rep || pg_temp.chk('migration: no profile setting, interest, follow, message or notification changed',
    (select (profiles = (select count(*) from public.profiles)
       and settings_md5 = (select md5(coalesce(string_agg(pr.id::text || pr.is_public || pr.show_in_suggestions || pr.allow_messages_from
                    || coalesce(array_to_string(pr.learning_interests, ','), ''), ',' order by pr.id), '')) from public.profiles pr)
       and messages = (select count(*) from public.messages) and conversations = (select count(*) from public.conversations)
       and follows = (select count(*) from public.user_follows) and notifications = (select count(*) from public.notifications))::text from t_before), 'true');
  rep := rep || pg_temp.chk('learning_interests column kept', (select count(*)::text from information_schema.columns
    where table_schema = 'public' and table_name = 'profiles' and column_name = 'learning_interests'), '1');

  a := pg_temp.new_user('pa'); b := pg_temp.new_user('pb'); c := pg_temp.new_user('pc'); d := pg_temp.new_user('pd');
  e := pg_temp.new_user('pe'); f := pg_temp.new_user('pf'); g := pg_temp.new_user('pg'); h := pg_temp.new_user('ph');
  m := pg_temp.new_user('pm'); x := pg_temp.new_user('px'); n := pg_temp.new_user('pn');

  -- Settings are saved by the user (column grants + RLS), not by anyone else.
  rep := rep || pg_temp.chk('user can save their own Searchable / Public / Suggestions / Messages settings',
    pg_temp.q(a, format('update public.profiles set searchable = false, is_public = false, show_in_suggestions = false, allow_messages_from = ''nobody'' where id = %L returning ''saved''', a)), 'saved');
  rep := rep || pg_temp.chk('saved values read back', pg_temp.q(a, format('select searchable || '' '' || is_public || '' '' || show_in_suggestions || '' '' || allow_messages_from from public.profiles where id = %L', a)),
    'false false false nobody');
  rep := rep || pg_temp.chk('nobody else can change my settings', pg_temp.q(b, format('update public.profiles set is_public = true where id = %L returning ''changed''', a)), 'NULL');
  update public.profiles set searchable = true, is_public = true, show_in_suggestions = true, allow_messages_from = 'friends' where id = a;

  -- Searchable profile (search only).
  uname := (select username from public.profiles where id = b);
  update public.profiles set searchable = false, is_public = true where id = b;
  rep := rep || pg_temp.chk('searchable off: part of the username does not find them', pg_temp.found(a, left(uname, 4), b), 'false');
  rep := rep || pg_temp.chk('searchable off: exact username still finds them', pg_temp.found(a, uname, b), 'true');
  update public.profiles set searchable = true, is_public = false where id = b;
  rep := rep || pg_temp.chk('searchable on + private: part of the username finds them (search is separate from privacy)', pg_temp.found(a, left(uname, 4), b), 'true');
  update public.profiles set is_public = true where id = b;
  insert into public.account_moderation (user_id, status, suspended_until, reason) values (x, 'suspended', now() + interval '1 day', 'test');
  rep := rep || pg_temp.chk('suspended account never found, not even by exact username', pg_temp.found(a, (select username from public.profiles where id = x), x), 'false');

  -- Private profiles.
  update public.profiles set is_public = false where id = d;
  perform pg_temp.follow(c, d); perform pg_temp.follow(d, c);
  r := pg_temp.card(a, d);
  rep := rep || pg_temp.chk('private: name and counts visible, bio hidden, lists not visible',
    (r -> 'user' ->> 'username' is not null)::text || ' ' || (r -> 'user' ->> 'followers') || ' ' || coalesce(r -> 'user' ->> 'bio', 'hidden') || ' ' || (r -> 'user' ->> 'lists_visible'),
    'true 1 hidden false');
  rep := rep || pg_temp.chk('private: lists refused for others (counts still returned)', (pg_temp.list(a, d, 'followers') ->> 'error') || ' ' || (pg_temp.list(a, d, 'followers') -> 'counts' ->> 'followers'), 'private 1');
  rep := rep || pg_temp.chk('private: the owner sees their own lists', pg_temp.list(d, d, 'followers') ->> 'total', '1');
  rep := rep || pg_temp.chk('private: a friend (mutual follow) sees lists and bio',
    (pg_temp.list(c, d, 'following') ->> 'total') || ' ' || (pg_temp.card(c, d) -> 'user' ->> 'bio'), '1 bio of pd');
  rep := rep || pg_temp.chk('private: row not readable directly from the table by others', pg_temp.q(a, format('select count(*)::text from public.profiles where id = %L', d)), '0');
  perform pg_temp.follow(a, d);
  rep := rep || pg_temp.chk('following a private profile does not make it public or open its lists',
    (select is_public::text from public.profiles where id = d) || ' ' || (pg_temp.list(a, d, 'followers') ->> 'error') || ' ' || coalesce(pg_temp.card(a, d) -> 'user' ->> 'bio', 'hidden'),
    'false private hidden');
  update public.profiles set is_public = true where id = d;
  rep := rep || pg_temp.chk('private -> public: lists and bio open at once', (pg_temp.list(a, d, 'followers') ->> 'ok') || ' ' || (pg_temp.card(a, d) -> 'user' ->> 'bio'), 'true bio of pd');
  update public.profiles set is_public = false where id = d;
  rep := rep || pg_temp.chk('public -> private: closed again at once', pg_temp.list(a, d, 'followers') ->> 'error', 'private');
  update public.profiles set is_public = true where id = d;
  perform pg_temp.unfollow(a, d);

  -- Blocking and moderation override visibility.
  perform pg_temp.q(c, format('select public.block_user(%L)::text', a));
  rep := rep || pg_temp.chk('blocked: blocker''s public profile card not found', pg_temp.card(a, c) ->> 'error', 'not_found');
  rep := rep || pg_temp.chk('blocked: blocker''s public row not readable from the table', pg_temp.q(a, format('select count(*)::text from public.profiles where id = %L', c)), '0');
  rep := rep || pg_temp.chk('blocked: not found by exact username', pg_temp.found(a, (select username from public.profiles where id = c), c), 'false');
  rep := rep || pg_temp.chk('other users still read the public row', pg_temp.q(b, format('select count(*)::text from public.profiles where id = %L', c)), '1');
  rep := rep || pg_temp.chk('suspended: profile card not found', pg_temp.card(a, x) ->> 'error', 'not_found');
  rep := rep || pg_temp.chk('suspended: row not readable from the table', pg_temp.q(a, format('select count(*)::text from public.profiles where id = %L', x)), '0');
  rep := rep || pg_temp.chk('own row always readable (even private)', pg_temp.q(d, format('select count(*)::text from public.profiles where id = %L', d)), '1');
  perform pg_temp.q(c, format('select public.unblock_user(%L)::text', a));

  -- Suggestions (only test users are compared; real accounts may also appear).
  test_users := array[a, b, c, d, e, f, g, h, m, x, n];
  update public.profiles set is_public = false where id = f;
  update public.profiles set show_in_suggestions = false where id = g;
  update public.profiles set username_chosen = false where id = n;
  perform pg_temp.q(h, format('select public.block_user(%L)::text', a));
  perform pg_temp.follow(a, b);
  perform pg_temp.follow(a, m); perform pg_temp.follow(m, a); perform pg_temp.follow(m, e); perform pg_temp.follow(e, m);
  r := pg_temp.sugg(a, '{}');
  rep := rep || pg_temp.chk('suggestions: mutual friend first; no self, followed, private, opted out, blocked, suspended or unnamed users',
    pg_temp.ids(r, test_users), 'pe,%');
  rep := rep || pg_temp.chk('suggestions: excluded users never appear', (pg_temp.ids(r, array[a, b, f, g, h, x, n, m]) = '')::text, 'true');
  rep := rep || pg_temp.chk('suggestions: c and d are eligible', (pg_temp.ids(r, array[c, d]) in ('pc,pd', 'pd,pc'))::text, 'true');
  rep := rep || pg_temp.chk('suggestions: no duplicates', (select (count(*) = count(distinct i ->> 'user_id'))::text from jsonb_array_elements(r -> 'items') i), 'true');
  rep := rep || pg_temp.chk('suggestions: relation state shown (c follows nobody here: none)',
    (select i ->> 'relation' from jsonb_array_elements(r -> 'items') i where (i ->> 'user_id')::uuid = c), 'none');
  perform pg_temp.follow(d, a);
  rep := rep || pg_temp.chk('suggestions: someone who follows me is suggested as Follow back (incoming)',
    (select i ->> 'relation' from jsonb_array_elements(pg_temp.sugg(a, '{}') -> 'items') i where (i ->> 'user_id')::uuid = d), 'incoming');
  rep := rep || pg_temp.chk('suggestions: learning interests are not needed (no test user has any)',
    (select count(*)::text from public.profiles where id = any (test_users) and cardinality(learning_interests) > 0), '0');

  r := pg_temp.sugg(a, '{}', 1);
  s1 := (r -> 'items' -> 0 ->> 'user_id')::uuid;
  rep := rep || pg_temp.chk('refresh: page of 1 says more are available', (r ->> 'has_more'), 'true');
  r := pg_temp.sugg(a, array[s1], 1);
  s2 := (r -> 'items' -> 0 ->> 'user_id')::uuid;
  rep := rep || pg_temp.chk('refresh: excluding what was shown gives someone different', (s2 is not null and s2 <> s1)::text, 'true');
  seen := (select array_agg((i ->> 'user_id')::uuid) from jsonb_array_elements(pg_temp.sugg(a, '{}', 20) -> 'items') i);
  r := pg_temp.sugg(a, seen, 20);
  rep := rep || pg_temp.chk('refresh: when everyone was shown, nothing is invented', jsonb_array_length(r -> 'items')::text || ' ' || (r ->> 'has_more'), '0 false');
  rep := rep || pg_temp.chk('refresh: still never returns excluded users', (pg_temp.ids(pg_temp.sugg(a, array[s1]), array[a, b, f, g, h, x, n, m, s1]) = '')::text, 'true');
  perform pg_temp.follow(a, c);
  rep := rep || pg_temp.chk('after following, they leave suggestions', (pg_temp.ids(pg_temp.sugg(a, '{}'), array[c]) = '')::text, 'true');
  perform pg_temp.q(a, format('select public.block_user(%L)::text', d));
  rep := rep || pg_temp.chk('after blocking, they leave suggestions', (pg_temp.ids(pg_temp.sugg(a, '{}'), array[d]) = '')::text, 'true');
  perform pg_temp.q(a, format('select public.unblock_user(%L)::text', d));
  perform pg_temp.q(a, format('select public.dismiss_suggestion(%L)::text', e));
  rep := rep || pg_temp.chk('dismissed users leave suggestions', (pg_temp.ids(pg_temp.sugg(a, '{}'), array[e]) = '')::text, 'true');
  rep := rep || pg_temp.chk('anon cannot ask for suggestions', pg_temp.q(null, 'select public.suggest_users_refresh(5, null)::text'), 'ERR 42501%');
  rep := rep || pg_temp.chk('old suggest_users still works', pg_temp.j(a, 'select public.suggest_users(10, 0)::text') ->> 'ok', 'true');

  -- Messaging: friends only, both must allow messages, blocks and moderation override.
  perform pg_temp.follow(b, a);
  r := pg_temp.card(a, b);
  rep := rep || pg_temp.chk('friends with messages on: can_message, status ok', (r -> 'user' ->> 'can_message') || ' ' || (r -> 'user' ->> 'message_status'), 'true ok');
  cid := (pg_temp.conv(a, b) ->> 'conversation_id')::uuid;
  rep := rep || pg_temp.chk('friends can start a chat and send', (cid is not null)::text || ' ' || (pg_temp.send(a, cid) ->> 'ok'), 'true true');
  update public.profiles set allow_messages_from = 'nobody' where id = b;
  rep := rep || pg_temp.chk('recipient turned messages off: sender sees they_off', (pg_temp.card(a, b) -> 'user' ->> 'message_status') || ' ' || (pg_temp.card(a, b) -> 'user' ->> 'can_message'), 'they_off false');
  rep := rep || pg_temp.chk('recipient off: sending in the existing chat is refused', pg_temp.send(a, cid) ->> 'error', 'messages_off');
  rep := rep || pg_temp.chk('own setting off: they see you_off and cannot send either', (pg_temp.card(b, a) -> 'user' ->> 'message_status') || ' ' || (pg_temp.send(b, cid) ->> 'error'), 'you_off messages_off');
  rep := rep || pg_temp.chk('messages off: reactions refused too',
    pg_temp.j(a, format('select public.toggle_reaction(%L, ''like'')::text', (select id from public.messages where conversation_id = cid limit 1))) ->> 'error', 'messages_off');
  perform pg_temp.follow(b, m); perform pg_temp.follow(m, b);
  rep := rep || pg_temp.chk('messages off: no new chat can be started with them', pg_temp.conv(m, b) ->> 'error', 'messages_off');
  rep := rep || pg_temp.chk('existing chat still opens to read history', (pg_temp.conv(a, b) ->> 'conversation_id')::uuid::text, cid::text);
  rep := rep || pg_temp.chk('direct insert into messages is denied', pg_temp.q(a, format('insert into public.messages (conversation_id, sender_id, client_id, body) values (%L, %L, gen_random_uuid(), ''x'') returning ''sent''', cid, a)), 'ERR 42501%');
  rep := rep || pg_temp.chk('the old send_message function is refused too', pg_temp.j(a, format('select public.send_message(%L, %L, ''x'')::text', cid, gen_random_uuid())) ->> 'error', 'messages_off');
  update public.profiles set allow_messages_from = 'friends' where id = b;
  rep := rep || pg_temp.chk('messages back on: sending works again at once', (pg_temp.card(a, b) -> 'user' ->> 'message_status') || ' ' || (pg_temp.send(a, cid) ->> 'ok'), 'ok true');
  perform pg_temp.unfollow(b, a);
  rep := rep || pg_temp.chk('not friends any more: not_friends, send refused', (pg_temp.card(a, b) -> 'user' ->> 'message_status') || ' ' || (pg_temp.send(a, cid) ->> 'error'), 'not_friends not_friends');
  rep := rep || pg_temp.chk('not friends: a new chat cannot be started', pg_temp.conv(a, d) ->> 'error', 'not_friends');
  perform pg_temp.follow(b, a);
  perform pg_temp.q(b, format('select public.block_user(%L)::text', a));
  rep := rep || pg_temp.chk('blocked: send refused both ways', (pg_temp.send(a, cid) ->> 'error') || ' ' || (pg_temp.send(b, cid) ->> 'error'), 'unavailable unavailable');
  perform pg_temp.q(b, format('select public.unblock_user(%L)::text', a));
  perform pg_temp.follow(a, b); perform pg_temp.follow(b, a);
  rep := rep || pg_temp.chk('unblocked and following each other again: chat works', pg_temp.send(a, cid) ->> 'ok', 'true');
  update public.account_moderation set suspended_until = now() - interval '1 minute' where user_id = x;
  perform pg_temp.follow(a, x); perform pg_temp.follow(x, a);
  cid2 := (pg_temp.conv(a, x) ->> 'conversation_id')::uuid;
  update public.account_moderation set suspended_until = now() + interval '1 day' where user_id = x;
  rep := rep || pg_temp.chk('suspended friend: cannot be messaged', (pg_temp.card(a, x) ->> 'error') || ' ' || (pg_temp.send(a, cid2) ->> 'error'), 'not_found unavailable');
  rep := rep || pg_temp.chk('suspended user cannot send', pg_temp.send(x, cid2) ->> 'error', 'ERR 42501 account_restricted');
  update public.account_moderation set status = 'banned', suspended_until = null where user_id = x;
  rep := rep || pg_temp.chk('banned friend: cannot be messaged', pg_temp.send(a, cid2) ->> 'error', 'unavailable');
  rep := rep || pg_temp.chk('anon cannot open chats', pg_temp.q(null, format('select public.get_or_create_conversation(%L)::text', a)), 'ERR 42501%');
  rep := rep || pg_temp.chk('internal message_status not callable by users', pg_temp.q(a, format('select public.message_status(%L, %L)', a, b)), 'ERR 42501%');
  exception when others then
    rep := rep || ('FAIL  the test stopped early: ' || sqlstate || ' ' || sqlerrm);
  end;
  select count(*) filter (where y like 'FAIL%') into n_failed from unnest(rep) y;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', array_to_string(rep, E'\n'), cardinality(rep), n_failed,
    case when n_failed = 0 then ' -- ALL PASSED' else '' end;
end $$;

rollback;
