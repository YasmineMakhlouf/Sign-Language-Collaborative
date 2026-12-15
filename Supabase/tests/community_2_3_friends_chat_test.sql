-- Rolled-back test of Community migrations 2 (friends / discovery / blocks / reports) and 3 (chat).
-- SAFE TO RUN: creates temporary auth users inside the transaction and ends by raising 'TEST REPORT',
-- which rolls everything back. Real accounts and learning data are never touched.
-- Every check runs as a real signed-in user (role authenticated, auth.uid() set), so RLS and grants apply.
-- Expected result: an error whose message starts with "TEST REPORT" and ends with "ALL PASSED".

create temp table if not exists t_report (n serial, ok boolean, line text);

create or replace function pg_temp.new_user(p_email text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at,
                          raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '',
          now(), '{}', jsonb_build_object('display_name', split_part(p_email, '@', 1)), now(), now());
  return v;
end $$;

-- Runs p_sql as the user and returns its single text result ('ERR <sqlstate>' on error).
create or replace function pg_temp.q(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  if p_user is null then
    execute 'set local role anon';
    perform set_config('request.jwt.claims', '{"role":"anon"}', true);
  else
    perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
    execute 'set local role authenticated';
  end if;
  begin
    execute p_sql into v;
  exception when others then
    v := 'ERR ' || sqlstate;
  end;
  execute 'reset role';
  return coalesce(v, 'NULL');
end $$;

create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns void language plpgsql as $$
begin
  insert into t_report (ok, line) values (p_actual = p_expected,
    case when p_actual = p_expected then 'PASS  ' || p_label
         else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end);
end $$;

do $$
declare
  a uuid; b uuid; c uuid; d uuid;
  learning_before text;
  req uuid; conv uuid; conv2 text; msg uuid; r text;
  i int; seen text[] := '{}'; page jsonb; cur_t text; cur_id text; pages int := 0; ordered boolean := true; prev text;
  report text;
begin
  learning_before := (select concat_ws('/', (select count(*) from public.lessons), (select count(*) from public.exercises),
                        (select count(*) from public.user_progress), (select count(*) from public.lesson_sessions),
                        (select count(*) from public.xp_transactions), (select count(*) from public.streaks)));
  a := pg_temp.new_user('ctest_a@example.invalid');
  b := pg_temp.new_user('ctest_b@example.invalid');
  c := pg_temp.new_user('ctest_c@example.invalid');
  d := pg_temp.new_user('ctest_d@example.invalid'); -- keeps its sign-up placeholder (username not chosen)
  update public.profiles set username = 'Alpha_Test', is_public = true, learning_interests = '{numbers,alphabet}' where id = a;
  update public.profiles set username = 'Bravo_Test', is_public = true, learning_interests = '{numbers}' where id = b;
  update public.profiles set username = 'Charlie_Test', is_public = false, learning_interests = '{numbers,colors}' where id = c;

  -- ---------- Search ----------
  perform pg_temp.chk('search partial finds public user', pg_temp.q(a, $q$select jsonb_array_length(public.search_users('bravo')->'items')::text$q$), '1');
  perform pg_temp.chk('search result has username as typed', pg_temp.q(a, $q$select public.search_users('BRAVO_test')->'items'->0->>'username'$q$), 'Bravo_Test');
  perform pg_temp.chk('search partial hides private user', pg_temp.q(a, $q$select jsonb_array_length(public.search_users('charl')->'items')::text$q$), '0');
  perform pg_temp.chk('search exact finds private user', pg_temp.q(a, $q$select jsonb_array_length(public.search_users('@charlie_TEST')->'items')::text$q$), '1');
  perform pg_temp.chk('search too short returns nothing', pg_temp.q(a, $q$select jsonb_array_length(public.search_users('a')->'items')::text$q$), '0');
  perform pg_temp.chk('search never returns yourself', pg_temp.q(a, $q$select jsonb_array_length(public.search_users('alpha_test')->'items')::text$q$), '0');
  perform pg_temp.chk('cards expose no email/age/role', pg_temp.q(a, $q$select (public.search_users('bravo')->'items'->0 ?| array['email','age_group','role'])::text$q$), 'false');
  perform pg_temp.chk('anon cannot search', pg_temp.q(null, $q$select public.search_users('bravo')::text$q$), 'ERR 42501');

  -- ---------- Friend requests ----------
  perform pg_temp.chk('new account without a chosen username -> cannot send', pg_temp.q(d, format($q$select public.send_friend_request(%L)->>'error'$q$, b)), 'ERR 42501');
  perform pg_temp.chk('cannot add yourself', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'error'$q$, a)), 'invalid_user');
  perform pg_temp.chk('cannot add a user who hasn''t chosen a username', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'error'$q$, d)), 'unavailable');
  perform pg_temp.chk('A -> B request pending', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'status'$q$, b)), 'pending');
  perform pg_temp.chk('duplicate request returns the same one', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'duplicate'$q$, b)), 'true');
  perform pg_temp.chk('only one pending row for the pair', (select count(*)::text from public.friend_requests where sender_id = a and receiver_id = b), '1');
  perform pg_temp.chk('B sees 1 incoming', pg_temp.q(b, $q$select jsonb_array_length(public.get_friends_overview()->'incoming')::text$q$), '1');
  perform pg_temp.chk('A sees 1 outgoing with status', pg_temp.q(a, $q$select public.get_friends_overview()->'outgoing'->0->>'relation'$q$), 'outgoing');
  perform pg_temp.chk('B badge: 1 incoming request', pg_temp.q(b, $q$select public.get_community_badges()->>'incoming_requests'$q$), '1');
  perform pg_temp.chk('direct INSERT into friend_requests denied', pg_temp.q(a, format($q$insert into public.friend_requests (sender_id, receiver_id) values (%L, %L) returning 'inserted'$q$, a, c)), 'ERR 42501');
  perform pg_temp.chk('direct UPDATE of a request denied', pg_temp.q(b, $q$update public.friend_requests set status = 'accepted' returning 'updated'$q$), 'ERR 42501');
  perform pg_temp.chk('direct INSERT into friendships denied', pg_temp.q(a, format($q$insert into public.friendships values (least(%L::uuid, %L::uuid), greatest(%L::uuid, %L::uuid)) returning 'inserted'$q$, a, c, a, c)), 'ERR 42501');
  perform pg_temp.chk('C cannot read A/B request (RLS)', pg_temp.q(c, $q$select count(*)::text from public.friend_requests$q$), '0');
  req := (select id from public.friend_requests where sender_id = a and receiver_id = b and status = 'pending');
  perform pg_temp.chk('A cannot accept own request', pg_temp.q(a, format($q$select public.respond_friend_request(%L, true)->>'error'$q$, req)), 'not_found');
  perform pg_temp.chk('B accepts', pg_temp.q(b, format($q$select public.respond_friend_request(%L, true)->>'status'$q$, req)), 'friends');
  perform pg_temp.chk('accepting twice fails', pg_temp.q(b, format($q$select public.respond_friend_request(%L, true)->>'error'$q$, req)), 'not_found');
  perform pg_temp.chk('exactly one friendship row', (select count(*)::text from public.friendships where user_low = least(a, b) and user_high = greatest(a, b)), '1');
  perform pg_temp.chk('already friends', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'error'$q$, b)), 'already_friends');
  perform pg_temp.chk('B request to A also refused (no 2nd row)', pg_temp.q(b, format($q$select public.send_friend_request(%L)->>'error'$q$, a)), 'already_friends');
  perform pg_temp.chk('A sees B as friend', pg_temp.q(a, $q$select public.get_friends_overview()->'friends'->0->>'username'$q$), 'Bravo_Test');

  -- decline + cooldown, then mutual request auto-accepts
  perform pg_temp.q(a, format($q$select public.send_friend_request(%L)::text$q$, c));
  req := (select id from public.friend_requests where sender_id = a and receiver_id = c and status = 'pending');
  perform pg_temp.chk('C declines', pg_temp.q(c, format($q$select public.respond_friend_request(%L, false)->>'status'$q$, req)), 'declined');
  perform pg_temp.chk('A must wait 24 h after decline', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'error'$q$, c)), 'cooldown');
  perform pg_temp.chk('C asks A', pg_temp.q(c, format($q$select public.send_friend_request(%L)->>'status'$q$, a)), 'pending');
  perform pg_temp.chk('A asking back accepts C''s request', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'status'$q$, c)), 'friends');

  -- cancel
  perform pg_temp.q(b, format($q$select public.send_friend_request(%L)::text$q$, c));
  req := (select id from public.friend_requests where sender_id = b and receiver_id = c and status = 'pending');
  perform pg_temp.chk('C cannot cancel B''s request', pg_temp.q(c, format($q$select public.cancel_friend_request(%L)->>'error'$q$, req)), 'not_found');
  perform pg_temp.chk('B cancels', pg_temp.q(b, format($q$select public.cancel_friend_request(%L)->>'status'$q$, req)), 'cancelled');
  perform pg_temp.chk('C has no incoming after cancel', pg_temp.q(c, $q$select jsonb_array_length(public.get_friends_overview()->'incoming')::text$q$), '0');

  -- ---------- Suggestions ----------
  update public.profiles set is_public = true where id = c;
  -- suggested_friends_v2: mutual friends first, then every other eligible learner (no interest matching).
  perform pg_temp.chk('B is suggested C first (1 mutual friend)', pg_temp.q(b, $q$select (public.suggest_users()->'items'->0->>'username') || ':' || (public.suggest_users()->'items'->0->>'mutual_friends')$q$), 'Charlie_Test:1');
  perform pg_temp.chk('friends are not suggested', pg_temp.q(b, format($q$select (public.suggest_users()::text like '%%%s%%')::text$q$, a)), 'false');
  update public.profiles set show_in_suggestions = false where id = c;
  perform pg_temp.chk('opted-out user is not suggested', pg_temp.q(b, format($q$select (public.suggest_users(20)::text like '%%%s%%')::text$q$, c)), 'false');
  perform pg_temp.chk('D (username not chosen yet) can''t use suggestions', pg_temp.q(d, $q$select jsonb_array_length(public.suggest_users()->'items')::text$q$), 'ERR 42501');
  update public.profiles set is_public = false where id = c;
  perform pg_temp.chk('private bio hidden from non-friend', pg_temp.q(b, format($q$select coalesce(public.get_community_profile(%L)->'user'->>'bio', 'hidden')$q$, c)), 'hidden');

  -- ---------- Chat ----------
  conv := (pg_temp.q(a, format($q$select public.get_or_create_conversation(%L)->>'conversation_id'$q$, b)))::uuid;
  perform pg_temp.chk('conversation is reused', pg_temp.q(b, format($q$select public.get_or_create_conversation(%L)->>'conversation_id'$q$, a)), conv::text);
  perform pg_temp.chk('one conversation for the pair', (select count(*)::text from public.conversations where user_low = least(a, b) and user_high = greatest(a, b)), '1');
  perform pg_temp.chk('no conversation with a non-friend', pg_temp.q(a, format($q$select public.get_or_create_conversation(%L)->>'error'$q$, d)), 'not_friends');
  perform pg_temp.chk('A sends', pg_temp.q(a, format($q$select public.send_message(%L, '11111111-1111-1111-1111-111111111111', '  Hello B  ')->'message'->>'body'$q$, conv)), 'Hello B');
  perform pg_temp.chk('resend with same client_id = duplicate', pg_temp.q(a, format($q$select public.send_message(%L, '11111111-1111-1111-1111-111111111111', 'Hello B')->>'duplicate'$q$, conv)), 'true');
  perform pg_temp.chk('only one row stored', (select count(*)::text from public.messages where conversation_id = conv), '1');
  perform pg_temp.chk('empty message refused', pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), '   ')->>'error'$q$, conv)), 'empty');
  perform pg_temp.chk('1001 characters refused', pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), repeat('x', 1001))->>'error'$q$, conv)), 'too_long');
  perform pg_temp.chk('B: 1 unread in list', pg_temp.q(b, $q$select public.list_conversations()->'items'->0->>'unread'$q$), '1');
  perform pg_temp.chk('B: preview is the last message', pg_temp.q(b, $q$select public.list_conversations()->'items'->0->'last_message'->>'body'$q$), 'Hello B');
  perform pg_temp.chk('B badge: 1 unread message', pg_temp.q(b, $q$select public.get_community_badges()->>'unread_messages'$q$), '1');
  perform pg_temp.chk('B reads history (RLS select)', pg_temp.q(b, format($q$select count(*)::text from public.messages where conversation_id = %L$q$, conv)), '1');
  perform pg_temp.chk('C cannot read the messages (RLS)', pg_temp.q(c, $q$select count(*)::text from public.messages$q$), '0');
  perform pg_temp.chk('C cannot read the conversation (RLS)', pg_temp.q(c, $q$select count(*)::text from public.conversations$q$), '0');
  perform pg_temp.chk('C cannot read read-markers (RLS)', pg_temp.q(c, format($q$select count(*)::text from public.conversation_participants where conversation_id = %L$q$, conv)), '0');
  perform pg_temp.chk('C get_messages denied', pg_temp.q(c, format($q$select public.get_messages(%L)->>'error'$q$, conv)), 'not_found');
  perform pg_temp.chk('C cannot send into it', pg_temp.q(c, format($q$select public.send_message(%L, gen_random_uuid(), 'hi')->>'error'$q$, conv)), 'not_found');
  perform pg_temp.chk('C catch-up returns nothing', pg_temp.q(c, $q$select jsonb_array_length(public.get_messages_since(now() - interval '1 hour')->'messages')::text$q$), '0');
  perform pg_temp.chk('direct INSERT into messages denied', pg_temp.q(a, format($q$insert into public.messages (conversation_id, sender_id, client_id, body) values (%L, %L, gen_random_uuid(), 'x') returning 'inserted'$q$, conv, a)), 'ERR 42501');
  perform pg_temp.chk('direct UPDATE of messages denied', pg_temp.q(a, $q$update public.messages set body = 'edited' returning 'updated'$q$), 'ERR 42501');
  perform pg_temp.chk('direct UPDATE of read marker denied', pg_temp.q(b, $q$update public.conversation_participants set last_read_at = now() returning 'updated'$q$), 'ERR 42501');
  perform pg_temp.chk('anon cannot read messages', pg_temp.q(null, $q$select count(*)::text from public.messages$q$), 'ERR 42501');
  perform pg_temp.chk('B marks read', pg_temp.q(b, format($q$select (public.mark_conversation_read(%L)->>'last_read_at' is not null)::text$q$, conv)), 'true');
  perform pg_temp.chk('B: 0 unread after reading', pg_temp.q(b, $q$select public.list_conversations()->'items'->0->>'unread'$q$), '0');
  perform pg_temp.chk('A sees B''s read marker (Seen)', pg_temp.q(a, format($q$select ((public.get_messages(%L)->>'other_last_read_at')::timestamptz >= (select max(created_at) from public.messages where conversation_id = %L))::text$q$, conv, conv)), 'true');
  perform pg_temp.chk('search chats by message text', pg_temp.q(b, $q$select jsonb_array_length(public.list_conversations('hello')->'items')::text$q$), '1');
  perform pg_temp.chk('search chats by username', pg_temp.q(b, $q$select jsonb_array_length(public.list_conversations('@alpha')->'items')::text$q$), '1');
  perform pg_temp.chk('search chats with no match', pg_temp.q(b, $q$select jsonb_array_length(public.list_conversations('zzzz')->'items')::text$q$), '0');

  -- rate limit: A already sent 1 this minute; 29 more are allowed, the 31st is refused
  for i in 1..29 loop
    r := pg_temp.q(a, format($q$select coalesce(public.send_message(%L, gen_random_uuid(), 'msg %s')->>'error', 'ok')$q$, conv, i));
    exit when r <> 'ok';
  end loop;
  perform pg_temp.chk('30 messages in a minute allowed', r, 'ok');
  perform pg_temp.chk('31st message in a minute refused', pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), 'too fast')->>'error'$q$, conv)), 'rate_limited');
  for i in 1..5 loop
    perform pg_temp.q(b, format($q$select public.send_message(%L, gen_random_uuid(), 'reply %s')::text$q$, conv, i));
  end loop;
  perform pg_temp.chk('35 messages stored', (select count(*)::text from public.messages where conversation_id = conv), '35');

  -- pagination: pages of 10, newest first, cursor = oldest message on the page
  cur_t := null; cur_id := null;
  loop
    page := (pg_temp.q(a, format($q$select public.get_messages(%L, %L, %L, 10)::text$q$, conv, cur_t, cur_id)))::jsonb;
    pages := pages + 1;
    for i in 0 .. jsonb_array_length(page->'messages') - 1 loop
      if prev is not null and (page->'messages'->i->>'created_at') > prev then ordered := false; end if;
      prev := page->'messages'->i->>'created_at';
      seen := seen || (page->'messages'->i->>'id');
    end loop;
    cur_t := page->'messages'->(jsonb_array_length(page->'messages') - 1)->>'created_at';
    cur_id := page->'messages'->(jsonb_array_length(page->'messages') - 1)->>'id';
    exit when not (page->>'has_more')::boolean or pages > 10;
  end loop;
  perform pg_temp.chk('pagination: 4 pages, 35 unique, newest first',
    pages || '/' || cardinality(seen) || '/' || (select count(distinct x) from unnest(seen) x) || '/' || ordered, '4/35/35/true');
  perform pg_temp.chk('catch-up since start returns all 35 oldest first',
    pg_temp.q(b, $q$select jsonb_array_length(public.get_messages_since(now() - interval '1 minute')->'messages')::text$q$), '35');

  -- ---------- Reports ----------
  msg := (select id from public.messages where conversation_id = conv and sender_id = a order by created_at limit 1);
  perform pg_temp.chk('B reports A''s message', pg_temp.q(b, format($q$select public.report_message(%L, 'spam', 'test')->>'ok'$q$, msg)), 'true');
  perform pg_temp.chk('report keeps a copy of the text', (select message_snapshot from public.user_reports where message_id = msg), 'Hello B');
  perform pg_temp.chk('A cannot report own message', pg_temp.q(a, format($q$select public.report_message(%L, 'spam')->>'error'$q$, msg)), 'not_found');
  perform pg_temp.chk('C (outsider) cannot report it', pg_temp.q(c, format($q$select public.report_message(%L, 'spam')->>'error'$q$, msg)), 'not_found');
  perform pg_temp.chk('bad reason refused', pg_temp.q(b, format($q$select public.report_user(%L, 'because')->>'error'$q$, a)), 'invalid_reason');
  perform pg_temp.chk('B sees own report', pg_temp.q(b, $q$select count(*)::text from public.user_reports$q$), '1');
  perform pg_temp.chk('A cannot see reports about them', pg_temp.q(a, $q$select count(*)::text from public.user_reports$q$), '0');
  perform pg_temp.chk('users cannot change report status (no UPDATE privilege)', left(pg_temp.q(b, $q$with u as (update public.user_reports set status = 'dismissed' returning 1) select count(*)::text from u$q$), 9), 'ERR 42501');

  -- ---------- Block ----------
  perform pg_temp.chk('B blocks A', pg_temp.q(b, format($q$select public.block_user(%L)->>'status'$q$, a)), 'blocked');
  perform pg_temp.chk('block removed the friendship', (select count(*)::text from public.friendships where user_low = least(a, b) and user_high = greatest(a, b)), '0');
  perform pg_temp.chk('A cannot message B', pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), 'hi')->>'error'$q$, conv)), 'unavailable');
  perform pg_temp.chk('B cannot message A either', pg_temp.q(b, format($q$select public.send_message(%L, gen_random_uuid(), 'hi')->>'error'$q$, conv)), 'unavailable');
  perform pg_temp.chk('A cannot request B', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'error'$q$, b)), 'unavailable');
  perform pg_temp.chk('A cannot find B', pg_temp.q(a, $q$select jsonb_array_length(public.search_users('bravo_test')->'items')::text$q$), '0');
  perform pg_temp.chk('A cannot open B''s profile', pg_temp.q(a, format($q$select public.get_community_profile(%L)->>'error'$q$, b)), 'not_found');
  perform pg_temp.chk('A''s chat list hides B', pg_temp.q(a, $q$select jsonb_array_length(public.list_conversations()->'items')::text$q$), '0');
  perform pg_temp.chk('B sees A in blocked list', pg_temp.q(b, $q$select public.get_friends_overview()->'blocked'->0->>'relation'$q$), 'blocked');
  perform pg_temp.chk('B unblocks A', pg_temp.q(b, format($q$select public.unblock_user(%L)->>'status'$q$, a)), 'none');
  perform pg_temp.chk('after unblock: not friends, cannot message', pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), 'hi')->>'error'$q$, conv)), 'not_friends');
  perform pg_temp.chk('history kept after unblock', pg_temp.q(a, format($q$select jsonb_array_length(public.get_messages(%L, null, null, 100)->'messages')::text$q$, conv)), '35');
  perform pg_temp.chk('report + block in one step', pg_temp.q(c, format($q$select public.report_user(%L, 'harassment', null, true)->>'blocked'$q$, b)), 'true');

  -- ---------- Remove friend / message setting ----------
  update public.profiles set allow_messages_from = 'nobody' where id = c;
  conv2 := pg_temp.q(a, format($q$select public.get_or_create_conversation(%L)->>'conversation_id'$q$, c));
  perform pg_temp.chk('"no messages" setting blocks sending', pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), 'hi')->>'error'$q$, conv2)), 'messages_off');
  perform pg_temp.chk('A removes C', pg_temp.q(a, format($q$select public.remove_friend(%L)->>'status'$q$, c)), 'none');
  perform pg_temp.chk('removing again fails', pg_temp.q(a, format($q$select public.remove_friend(%L)->>'error'$q$, c)), 'not_friends');

  perform pg_temp.chk('learning data unchanged', concat_ws('/', (select count(*) from public.lessons), (select count(*) from public.exercises),
                        (select count(*) from public.user_progress), (select count(*) from public.lesson_sessions),
                        (select count(*) from public.xp_transactions), (select count(*) from public.streaks) - 4), learning_before);

  select string_agg(line, E'\n' order by n) || E'\n' ||
         case when bool_and(ok) then 'ALL PASSED (' || count(*) || ' checks)'
              else count(*) filter (where not ok) || ' FAILED of ' || count(*) end
    into report from t_report;
  raise exception '%', 'TEST REPORT (rolled back)' || E'\n' || report;
end $$;
