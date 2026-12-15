-- Rolled-back test of 20261122100000_community_privacy_messages_suggestions. Run it only through
-- manual/test_community_privacy_messages_rolled_back.sql (one transaction, ends with the error 'TEST REPORT').
create temp table if not exists t_before as
  select (select count(*) from public.profiles) profiles,
         (select md5(coalesce(string_agg(pr.id::text || pr.is_public || pr.show_in_suggestions || pr.allow_messages_from
                    || coalesce(array_to_string(pr.learning_interests, ','), ''), ',' order by pr.id), '')) from public.profiles pr) settings_md5,
         (select count(*) from public.messages) messages,
         (select count(*) from public.conversations) conversations,
         (select count(*) from public.user_follows) follows,
         (select count(*) from public.notifications) notifications;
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
