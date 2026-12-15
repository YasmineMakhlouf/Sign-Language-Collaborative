-- Rolled-back test of 20261121230000_follows_and_admin_users. Run it only through
-- manual/test_follows_and_admin_users_rolled_back_v3.sql, which wraps the migration and this test in one transaction.
-- Temporary users only. Ends with the error 'TEST REPORT', which rolls everything back.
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
