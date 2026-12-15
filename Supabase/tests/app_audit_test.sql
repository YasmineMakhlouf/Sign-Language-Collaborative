-- Rolled-back test of migration app_audit_fixes: learning day, streaks, effective streak, game / Missing Letter XP and
-- streaks, notification unread counts. SAFE TO RUN: temporary users only; ends with 'TEST REPORT' (rolled back).
create temp table if not exists t_report (n serial, ok boolean, line text);
create or replace function pg_temp.new_user(p_email text, p_username text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '', now(), '{}',
          jsonb_build_object('display_name', p_username), now(), now());
  update public.profiles set username = p_username where id = v;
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
create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns void language plpgsql as $$
begin
  insert into t_report (ok, line) values (coalesce(p_actual like p_expected, false), case when p_actual like p_expected then 'PASS  ' || p_label
    else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end);
end $$;
create or replace function pg_temp.stats(p_user uuid) returns jsonb language sql as $$ select pg_temp.q(p_user, 'select public.get_my_stats()::text')::jsonb $$;
create or replace function pg_temp.set_streak(p_user uuid, p_cur int, p_long int, p_days_ago int) returns void language sql as $$
  update public.streaks set current_streak = p_cur, longest_streak = p_long, last_active_date = public.learning_day(p_user) - p_days_ago where user_id = p_user $$;

do $$
declare a uuid; b uuid; c uuid; s jsonb; r text; v jsonb; i int; n1 uuid; base int;
begin
  a := pg_temp.new_user('au_a_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'autesta' || substr(md5(random()::text), 1, 6));
  b := pg_temp.new_user('au_b_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'autestb' || substr(md5(random()::text), 1, 6));
  c := pg_temp.new_user('au_c_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'autestc' || substr(md5(random()::text), 1, 6));

  -- Learning day policy
  perform pg_temp.chk('learning day = Beirut day by default', (public.learning_day(a) = (now() at time zone 'Asia/Beirut')::date)::text, 'true');
  insert into public.user_settings (user_id, timezone) values (b, 'Pacific/Kiritimati') on conflict (user_id) do update set timezone = excluded.timezone;
  perform pg_temp.chk('learning day follows the learner''s timezone', (public.learning_day(b) = (now() at time zone 'Pacific/Kiritimati')::date)::text, 'true');
  perform pg_temp.chk('day start is local midnight', ((public.learning_day_start(b) at time zone 'Pacific/Kiritimati')::time = '00:00')::text, 'true');
  update public.user_settings set timezone = 'Not/AZone' where user_id = b;
  perform pg_temp.chk('invalid timezone -> Beirut', public.learning_timezone(b), 'Asia/Beirut');

  -- Streak rule
  perform pg_temp.chk('first activity starts a streak at 1', public.record_learning_activity(a)::text, '1');
  perform pg_temp.chk('same day again: still 1', public.record_learning_activity(a)::text, '1');
  perform pg_temp.set_streak(a, 4, 4, 1);
  perform pg_temp.chk('next day: 5', public.record_learning_activity(a)::text, '5');
  perform pg_temp.chk('...longest follows', (select longest_streak::text from public.streaks where user_id = a), '5');
  perform pg_temp.set_streak(a, 7, 9, 3);
  perform pg_temp.chk('after missed days: restarts at 1', public.record_learning_activity(a)::text, '1');
  perform pg_temp.chk('...longest kept (9)', (select longest_streak::text from public.streaks where user_id = a), '9');

  -- Effective streak shown in the app
  perform pg_temp.set_streak(a, 6, 9, 1);
  perform pg_temp.chk('active yesterday: streak still shown (6)', pg_temp.stats(a) ->> 'current_streak', '6');
  perform pg_temp.set_streak(a, 6, 9, 2);
  perform pg_temp.chk('missed yesterday: shown as 0', pg_temp.stats(a) ->> 'current_streak', '0');
  perform pg_temp.chk('...stored value untouched (6)', (select current_streak::text from public.streaks where user_id = a), '6');
  perform pg_temp.chk('...longest still 9', pg_temp.stats(a) ->> 'longest_streak', '9');
  perform pg_temp.chk('no streak row: 0 / 0', (pg_temp.stats(c) ->> 'current_streak') || '/' || (pg_temp.stats(c) ->> 'longest_streak'), '0/0');
  perform pg_temp.chk('anon cannot read stats', pg_temp.q(null, 'select public.get_my_stats()::text'), 'ERR 42501%');
  perform pg_temp.chk('helpers not callable by learners', pg_temp.q(a, format('select public.record_learning_activity(%L)::text', a)), 'ERR 42501%');

  -- Games count as learning activity; daily cap uses the learner's day
  s := pg_temp.q(c, 'select public.start_game_session(''guess_sign'', ''numbers'', null)::text')::jsonb;
  update public.game_sessions set started_at = now() - interval '2 minutes' where id = (s ->> 'session_id')::uuid;
  select coalesce(jsonb_agg(jsonb_build_object('q', k - 1, 'choice', q ->> 'target') order by k), '[]') into v
    from jsonb_array_elements(s -> 'questions') with ordinality t(q, k);
  r := pg_temp.q(c, format('select public.submit_game_session(%L::uuid, %L::jsonb)::text', s ->> 'session_id', v));
  perform pg_temp.chk('game round: xp 15, streak 1', (r::jsonb ->> 'xp_awarded') || ' ' || (r::jsonb ->> 'current_streak'), '15 1');
  perform pg_temp.chk('total XP from the server sum', pg_temp.stats(c) ->> 'total_xp',
    (select sum(amount)::text from public.xp_transactions where user_id = c));
  insert into public.game_sessions (user_id, game, deck, model_key, questions, status, started_at, submitted_at, xp_awarded)
  values (c, 'memory', 'numbers', 'numbers_v2_handcount', '[]', 'submitted', public.learning_day_start(c) - interval '2 hours',
          public.learning_day_start(c) - interval '1 minute', 50);
  perform pg_temp.chk('yesterday''s game XP is not in today''s cap', public.game_xp_today(c, 'memory')::text, '0');

  -- Missing Letter: XP on first completion only
  select coalesce(jsonb_agg(jsonb_build_object('item_id', gi.id, 'result', 'recognized', 'model_key', gi.recognition_model_key,
           'model_version', '1.0.0', 'label', gi.expected_label, 'confidence', 0.9) order by gi.sort_order), '[]') into v
    from public.game_level_items gi join public.game_levels l on l.id = gi.level_id where l.game = 'missing_letter' and l.level = 1;
  r := pg_temp.q(b, format('select public.submit_game_level(%L::uuid, %L::jsonb)::text',
         (select id from public.game_levels where game = 'missing_letter' and level = 1), v));
  perform pg_temp.chk('Missing Letter level 1 first completion: +10 XP, streak 1', (r::jsonb ->> 'xp_awarded') || ' ' || (r::jsonb ->> 'current_streak'), '10 1');
  update public.game_level_progress set last_played_at = now() - interval '1 minute' where user_id = b;
  r := pg_temp.q(b, format('select public.submit_game_level(%L::uuid, %L::jsonb)::text',
         (select id from public.game_levels where game = 'missing_letter' and level = 1), v));
  perform pg_temp.chk('...replay: completed again, 0 XP', (r::jsonb ->> 'status') || ' ' || (r::jsonb ->> 'xp_awarded'), 'completed 0');
  perform pg_temp.chk('...exactly one XP row for that level', (select count(*)::text from public.xp_transactions where user_id = b and award_key like 'game_level:%'), '1');

  -- Notification unread counts come back with each mark-read
  -- The summary may first generate today's reminder; count from there.
  base := (pg_temp.q(a, 'select public.get_notification_summary()::text')::jsonb ->> 'unread')::int;
  for i in 1 .. 3 loop
    perform public.notify(a, 'learning_reminder', 'Test ' || i, 'Body', '{}'::jsonb, 'audit-test-' || i || '-' || a::text, null, false);
  end loop;
  select id into n1 from public.notifications where user_id = a order by created_at desc limit 1;
  perform pg_temp.chk('3 more unread', pg_temp.q(a, 'select public.get_notification_summary()::text')::jsonb ->> 'unread', (base + 3)::text);
  perform pg_temp.chk('mark one read -> returns 2', pg_temp.q(a, format('select public.mark_notifications_read(array[%L]::uuid[])::text', n1))::jsonb ->> 'unread', (base + 2)::text);
  perform pg_temp.chk('B cannot mark A''s notification', pg_temp.q(b, format('select public.mark_notifications_read(array[%L]::uuid[])::text', n1))::jsonb ->> 'unread', '0');
  perform pg_temp.chk('mark all -> returns 0', pg_temp.q(a, 'select public.mark_all_notifications_read()::text')::jsonb ->> 'unread', '0');
  perform pg_temp.chk('...and the summary agrees', pg_temp.q(a, 'select public.get_notification_summary()::text')::jsonb ->> 'unread', '0');
end $$;

do $$
declare v text; f int;
begin
  select string_agg(line, E'\n' order by n), count(*) filter (where not ok) into v, f from t_report;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', v, (select count(*) from t_report), f, case when f = 0 then ' -- ALL PASSED' else '' end;
end $$;
