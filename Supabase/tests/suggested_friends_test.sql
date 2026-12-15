-- Rolled-back test of migration 20261113221616_suggested_friends_v2 (suggest_users v2 + dismiss_suggestion).
-- SAFE TO RUN: temporary users only; ends with 'TEST REPORT' (everything rolled back). Expected: "... ALL PASSED (25 checks)".
create temp table if not exists t_report (n serial, ok boolean, line text);
create or replace function pg_temp.new_user(p_email text, p_username text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '', now(), '{}', jsonb_build_object('display_name', p_username), now(), now());
  update public.profiles set username = p_username, is_public = true where id = v;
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
  insert into t_report (ok, line) values (coalesce(p_actual like p_expected, false), case when p_actual like p_expected then 'PASS  ' || p_label
    else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end);
end $$;
-- Everyone suggested to a user over three pages, as a comma-separated id list.
create or replace function pg_temp.sugg(p_user uuid) returns text language plpgsql as $$
begin return pg_temp.q(p_user, $q$select coalesce(string_agg(i.value->>'user_id', ','), '') from jsonb_array_elements((public.suggest_users(20, 0)->'items') || (public.suggest_users(20, 20)->'items') || (public.suggest_users(20, 40)->'items')) i$q$); end $$;

do $$
declare a uuid; b uuid; c uuid; d uuid; e uuid; f uuid; g uuid; h uuid; k uuid; s text; r text; report text;
begin
  a := pg_temp.new_user('sg_a@example.invalid', 'SgAlpha');
  b := pg_temp.new_user('sg_b@example.invalid', 'SgBravo');
  c := pg_temp.new_user('sg_c@example.invalid', 'SgCharlie');
  d := pg_temp.new_user('sg_d@example.invalid', 'SgDelta');
  e := pg_temp.new_user('sg_e@example.invalid', 'SgEcho');
  f := pg_temp.new_user('sg_f@example.invalid', 'SgFoxtrot');
  g := pg_temp.new_user('sg_g@example.invalid', 'SgGolf');
  h := pg_temp.new_user('sg_h@example.invalid', 'SgHotel');
  k := pg_temp.new_user('sg_k@example.invalid', 'SgKilo');
  insert into public.friendships (user_low, user_high) values (least(a,b), greatest(a,b)), (least(b,c), greatest(b,c));
  update public.profiles set is_public = false where id = d;                 -- private
  update public.profiles set show_in_suggestions = false where id = e;      -- opted out
  insert into public.user_blocks (blocker_id, blocked_id) values (f, a);    -- f blocked a
  insert into public.friend_requests (sender_id, receiver_id, status) values (a, g, 'pending'), (h, a, 'pending');

  s := pg_temp.sugg(a);
  perform pg_temp.chk('suggestions load for a learner with no shared interests', (s not like 'ERR%' and s <> '')::text, 'true');
  perform pg_temp.chk('mutual friend first (C via B, 1 mutual)', pg_temp.q(a, $q$select (public.suggest_users(5,0)->'items'->0->>'username') || ':' || (public.suggest_users(5,0)->'items'->0->>'mutual_friends')$q$), 'SgCharlie:1');
  perform pg_temp.chk('self excluded', (position(a::text in s) = 0)::text, 'true');
  perform pg_temp.chk('friend excluded', (position(b::text in s) = 0)::text, 'true');
  perform pg_temp.chk('private profile excluded', (position(d::text in s) = 0)::text, 'true');
  perform pg_temp.chk('opted-out excluded', (position(e::text in s) = 0)::text, 'true');
  perform pg_temp.chk('blocked (either direction) excluded', (position(f::text in s) = 0)::text, 'true');
  perform pg_temp.chk('pending outgoing excluded', (position(g::text in s) = 0)::text, 'true');
  perform pg_temp.chk('pending incoming excluded', (position(h::text in s) = 0)::text, 'true');
  perform pg_temp.chk('eligible stranger included', (position(k::text in s) > 0)::text, 'true');
  perform pg_temp.chk('no duplicates across pages', (select (count(*) = count(distinct x))::text from unnest(string_to_array(s, ',')) x), 'true');
  perform pg_temp.chk('card has no private fields (no email)', pg_temp.q(a, $q$select (public.suggest_users(20,0)::text like '%email%')::text$q$), 'false');
  perform pg_temp.chk('page size limited to 20', pg_temp.q(a, $q$select (jsonb_array_length(public.suggest_users(500,0)->'items') <= 20)::text$q$), 'true');

  r := pg_temp.q(a, format($q$select public.dismiss_suggestion(%L)->>'ok'$q$, k));
  perform pg_temp.chk('dismiss works', r, 'true');
  perform pg_temp.chk('dismissed learner no longer suggested', (position(k::text in pg_temp.sugg(a)) = 0)::text, 'true');
  perform pg_temp.chk('dismiss twice is harmless', pg_temp.q(a, format($q$select public.dismiss_suggestion(%L)->>'ok'$q$, k)), 'true');
  perform pg_temp.chk('cannot dismiss yourself', pg_temp.q(a, format($q$select public.dismiss_suggestion(%L)->>'error'$q$, a)), 'invalid_user');
  perform pg_temp.chk('client cannot read dismissals table', pg_temp.q(a, 'select count(*)::text from public.suggestion_dismissals'), 'ERR 42501%');
  perform pg_temp.chk('client cannot write dismissals table', pg_temp.q(a, format($q$insert into public.suggestion_dismissals values (%L, %L) returning 1$q$, a, c)), 'ERR 42501%');

  r := pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'status'$q$, c));
  perform pg_temp.chk('Add Friend sends a request (pending, not friends)', r, 'pending');
  perform pg_temp.chk('requested learner leaves suggestions', (position(c::text in pg_temp.sugg(a)) = 0)::text, 'true');
  perform pg_temp.chk('duplicate request prevented', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'duplicate'$q$, c)), 'true');
  perform pg_temp.chk('cannot request yourself', pg_temp.q(a, format($q$select public.send_friend_request(%L)->>'error'$q$, a)), 'invalid_user');
  perform pg_temp.chk('no friendship until accepted', (select count(*)::text from public.friendships where user_low = least(a,c) and user_high = greatest(a,c)), '0');
  perform pg_temp.chk('anon cannot call suggest_users', (has_function_privilege('anon', 'public.suggest_users(integer, integer)', 'execute'))::text, 'false');

  select string_agg(line, E'\n' order by t_report.n) || E'\n' || case when bool_and(ok) then 'ALL PASSED (' || count(*) || ' checks)'
         else count(*) filter (where not ok) || ' FAILED of ' || count(*) end into report from t_report;
  raise exception '%', 'TEST REPORT (rolled back)' || E'\n' || report;
end $$;
