-- Rolled-back test of migration usernames_mandatory.
-- SAFE TO RUN: temporary users only; ends with 'TEST REPORT' (rolled back). Expected: "... ALL PASSED".
create temp table if not exists t_report (n serial, ok boolean, line text);
create or replace function pg_temp.new_user(p_email text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '', now(), '{}',
          jsonb_build_object('display_name', 'New Learner'), now(), now());
  return v;
end $$;
create or replace function pg_temp.q(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
  execute 'set local role authenticated';
  begin execute p_sql into v; exception when others then v := 'ERR ' || sqlstate || ' ' || sqlerrm; end;
  execute 'reset role';
  perform set_config('request.jwt.claims', '', true);
  return coalesce(v, 'NULL');
end $$;
create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns void language plpgsql as $$
begin
  insert into t_report (ok, line) values (p_actual like p_expected, case when p_actual like p_expected then 'PASS  ' || p_label
    else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end);
end $$;

do $$
declare
  o uuid := (select id from public.profiles where role = 'owner');
  n uuid; m uuid; e uuid; conv uuid; gen text; report text; i int;
begin
  -- ---------- Existing accounts ----------
  perform pg_temp.chk('every profile has a username', (select count(*)::text from public.profiles where username is null), '0');
  perform pg_temp.chk('username column is NOT NULL', (select is_nullable from information_schema.columns
     where table_schema = 'public' and table_name = 'profiles' and column_name = 'username'), 'NO');
  perform pg_temp.chk('the owner has a chosen username', (select (username_chosen and username !~ '^user_[0-9]+$')::text from public.profiles where id = o), 'true');
  perform pg_temp.chk('existing accounts are never forced to set up', (select count(*)::text from public.profiles p
     join auth.users u on u.id = p.id where not p.username_chosen and u.created_at < '2026-11-11 20:00+00'), '0');
  perform pg_temp.chk('usernames unique ignoring case', (select (count(*) = count(distinct lower(username)))::text from public.profiles), 'true');
  perform pg_temp.chk('generated names follow the rules', (select count(*)::text from public.profiles
     where username like 'user\_%' and (username !~ '^user_[0-9]{5}$' or public.username_problem(username) is not null)), '0');
  perform pg_temp.chk('generator: 200 names, all unique and valid', (select (count(distinct lower(g)) = 200
     and bool_and(public.username_problem(g) is null))::text from (select public.generate_username() g from generate_series(1, 200)) x), 'true');

  -- ---------- New account ----------
  n := pg_temp.new_user('un_new@example.invalid');
  gen := (select username from public.profiles where id = n);
  perform pg_temp.chk('new account gets a valid placeholder', (gen ~ '^user_[0-9]{5}$')::text, 'true');
  perform pg_temp.chk('new account must choose', pg_temp.q(n, $q$select public.get_my_account_status()->>'needs_username'$q$), 'true');
  perform pg_temp.chk('cannot bypass: Community refused', pg_temp.q(n, $q$select public.search_users('test')::text$q$), 'ERR 42501 username_required');
  perform pg_temp.chk('cannot bypass: friend requests refused', pg_temp.q(n, format($q$select public.send_friend_request(%L)::text$q$, o)), 'ERR 42501 username_required');
  begin
    perform set_config('request.jwt.claims', json_build_object('sub', n, 'role', 'authenticated')::text, true);
    update public.streaks set current_streak = current_streak where user_id = n;
    perform pg_temp.chk('cannot bypass: learning progress refused', 'written', 'refused');
  exception when others then perform pg_temp.chk('cannot bypass: learning progress refused', sqlerrm, 'username_required');
  end;
  perform set_config('request.jwt.claims', '', true);
  perform pg_temp.chk('cannot mark itself as done', pg_temp.q(n, format($q$update public.profiles set username_chosen = true where id = %L returning 1$q$, n)), 'ERR 42501%');
  perform pg_temp.chk('cannot remove the username', pg_temp.q(n, format($q$update public.profiles set username = null where id = %L returning 1$q$, n)), 'ERR 23502%');
  m := pg_temp.new_user('un_seeker@example.invalid');
  update public.profiles set username = 'SeekerOne' where id = m; -- chosen
  perform pg_temp.chk('placeholder account hidden from search', pg_temp.q(m, format($q$select jsonb_array_length(public.search_users(%L)->'items')::text$q$, gen)), '0');
  perform pg_temp.chk('placeholder account can''t receive requests', pg_temp.q(m, format($q$select public.send_friend_request(%L)->>'error'$q$, n)), 'unavailable');
  perform pg_temp.chk('keeping the placeholder is not a choice', pg_temp.q(n, $q$select public.check_username_available((select username from public.profiles where id = auth.uid()))$q$), 'yours');

  -- validation
  perform pg_temp.chk('too short', pg_temp.q(n, $q$select public.choose_username('ab')->>'error'$q$), 'invalid');
  perform pg_temp.chk('must start with a letter', pg_temp.q(n, $q$select public.choose_username('1abc')->>'error'$q$), 'invalid');
  perform pg_temp.chk('no symbols', pg_temp.q(n, $q$select public.choose_username('sima-x')->>'error'$q$), 'invalid');
  perform pg_temp.chk('21 characters', pg_temp.q(n, $q$select public.choose_username('abcdefghijklmnopqrstu')->>'error'$q$), 'invalid');
  perform pg_temp.chk('reserved', pg_temp.q(n, $q$select public.choose_username('Admin_Sima')->>'error'$q$), 'reserved');
  perform pg_temp.chk('taken, other case', pg_temp.q(n, format($q$select public.choose_username(%L)->>'error'$q$,
     upper((select username from public.profiles where id = o)))), 'taken');
  perform pg_temp.chk('still must choose after failures', pg_temp.q(n, $q$select public.get_my_account_status()->>'needs_username'$q$), 'true');
  perform pg_temp.chk('valid name saved as typed', pg_temp.q(n, $q$select public.choose_username('@NewSigner')->>'username'$q$), 'NewSigner');
  perform pg_temp.chk('setup done', pg_temp.q(n, $q$select public.get_my_account_status()->>'needs_username'$q$), 'false');
  perform pg_temp.chk('Community works now', pg_temp.q(n, $q$select public.search_users('test')->>'ok'$q$), 'true');

  -- ---------- Choosing via Edit Profile also counts; changing later ----------
  m := pg_temp.new_user('un_edit@example.invalid'); -- a second new account
  perform pg_temp.chk('Edit Profile path also completes setup', pg_temp.q(m, format($q$update public.profiles set username = 'EditPath' where id = %L returning username_chosen::text$q$, m)), 'true');
  perform pg_temp.chk('rename later', pg_temp.q(n, format($q$update public.profiles set username = 'NewSigner2' where id = %L returning username$q$, n)), 'NewSigner2');
  perform pg_temp.chk('duplicate rename refused (any case)', pg_temp.q(n, format($q$update public.profiles set username = 'editpath' where id = %L returning username$q$, n)), 'ERR 23505%');
  perform pg_temp.chk('reserved rename refused', pg_temp.q(n, format($q$update public.profiles set username = 'sima' where id = %L returning username$q$, n)), 'ERR 23514%');
  perform pg_temp.chk('name stays after failed renames', (select username from public.profiles where id = n), 'NewSigner2');

  -- ---------- An existing user (generated name) renames it ----------
  e := pg_temp.new_user('un_existing@example.invalid');
  update public.profiles set username_chosen = true where id = e; -- like the backfilled accounts
  perform pg_temp.chk('existing generated user is not forced', pg_temp.q(e, $q$select public.get_my_account_status()->>'needs_username'$q$), 'false');
  perform pg_temp.chk('existing generated user can change it', pg_temp.q(e, $q$select public.choose_username('LongTimeLearner')->>'username'$q$), 'LongTimeLearner');

  -- ---------- Community still works with the new names ----------
  perform pg_temp.chk('search finds the chosen name (exact)', pg_temp.q(m, $q$select public.search_users('longtimelearner')->'items'->0->>'username'$q$), 'LongTimeLearner');
  perform pg_temp.chk('friend request', pg_temp.q(m, format($q$select public.send_friend_request(%L)->>'status'$q$, e)), 'pending');
  perform pg_temp.chk('accept', pg_temp.q(e, format($q$select public.respond_friend_request((select id from public.friend_requests where sender_id = %L and receiver_id = %L), true)->>'status'$q$, m, e)), 'friends');
  conv := (pg_temp.q(m, format($q$select public.get_or_create_conversation(%L)->>'conversation_id'$q$, e)))::uuid;
  perform pg_temp.chk('chat still works', pg_temp.q(m, format($q$select public.send_message(%L, gen_random_uuid(), 'hello')->>'ok'$q$, conv)), 'true');

  select string_agg(line, E'\n' order by t_report.n) || E'\n' || case when bool_and(ok) then 'ALL PASSED (' || count(*) || ' checks)'
         else count(*) filter (where not ok) || ' FAILED of ' || count(*) end into report from t_report;
  raise exception '%', 'TEST REPORT (rolled back)' || E'\n' || report;
end $$;
