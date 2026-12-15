-- Rolled-back XP audit (2026-11-21): XP from lessons, quizzes, every game, Missing Letter; daily caps, duplicates and
-- retries; lifetime / weekly / daily totals against the ledger (public.xp_transactions); weekly leaderboard; time zones;
-- streaks and achievements. Changes nothing: temporary users only, ends with 'TEST REPORT' (everything rolled back).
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
create or replace function pg_temp.info(p_label text, p_actual text) returns void language sql as $$
  insert into t_report (ok, line) values (true, 'INFO  ' || p_label || ': ' || coalesce(p_actual, 'NULL')) $$;
create or replace function pg_temp.xp(p_user uuid, p_filter text default 'true') returns int language plpgsql as $$
declare v int;
begin execute format('select coalesce(sum(amount), 0)::int from public.xp_transactions where user_id = %L and %s', p_user, p_filter) into v; return v; end $$;
create or replace function pg_temp.stats(p_user uuid) returns jsonb language sql as $$ select pg_temp.q(p_user, 'select public.get_my_stats()::text')::jsonb $$;
create or replace function pg_temp.nth_lesson(n int) returns uuid language sql as $$
  select id from (select l.id, row_number() over (order by u.sort_order, u.id, l.sort_order, l.id) rn
                    from public.lessons l join public.units u on u.id = l.unit_id where l.is_published and u.is_published) x where rn = n $$;
create or replace function pg_temp.answers(p_lesson uuid) returns jsonb language plpgsql as $$
declare a jsonb := '[]'::jsonb; e record;
begin
  for e in select x.* from public.exercises x where x.lesson_id = p_lesson order by x.sort_order loop
    if e.recognition_model_key is not null then
      a := a || jsonb_build_object('exercise_id', e.id, 'result', 'recognized', 'model_key', e.recognition_model_key,
                                   'model_version', (select m.version from public.recognition_models m where m.key = e.recognition_model_key),
                                   'label', e.expected_label, 'confidence', 0.85);
    elsif e.type = 'matching' then
      a := a || jsonb_build_object('exercise_id', e.id,
        'attempts', (select jsonb_agg(jsonb_build_object('option_id', o.id, 'sign', o.match_key)) from public.exercise_options o where o.exercise_id = e.id),
        'final', (select jsonb_agg(jsonb_build_object('option_id', o.id, 'sign', o.match_key)) from public.exercise_options o where o.exercise_id = e.id));
    elsif exists (select 1 from public.exercise_options o where o.exercise_id = e.id) then
      a := a || jsonb_build_object('exercise_id', e.id, 'option_id', (select o.id from public.exercise_options o where o.exercise_id = e.id and o.is_correct));
    end if;
  end loop;
  return a;
end $$;
create or replace function pg_temp.lesson(p_user uuid, n int, p_answers jsonb, p_fresh boolean default true) returns text language plpgsql as $$
begin
  if p_fresh then update public.lesson_sessions set started_at = started_at - interval '1 minute' where user_id = p_user; end if;
  return pg_temp.q(p_user, format('select public.submit_lesson(%L, %L::jsonb)::text', pg_temp.nth_lesson(n), p_answers));
end $$;
create or replace function pg_temp.start2(p_user uuid, p_game text, p_diff text, p_mode text, p_settings jsonb default '{}') returns jsonb language plpgsql as $$
declare v text := pg_temp.q(p_user, format('select public.start_game_session(%L, ''mixed'', %L, %L, %L::jsonb)::text', p_game, p_diff, p_mode, p_settings));
begin if v like 'ERR%' then return jsonb_build_object('error', v); end if; return v::jsonb; end $$;
create or replace function pg_temp.submit(p_user uuid, p_s jsonb, p_answers jsonb, p_age int) returns jsonb language plpgsql as $$
declare v text;
begin
  update public.game_sessions set started_at = now() - make_interval(secs => p_age) where id = (p_s ->> 'session_id')::uuid;
  v := pg_temp.q(p_user, format('select public.submit_game_session(%L::uuid, %L::jsonb)::text', p_s ->> 'session_id', p_answers));
  if v like 'ERR%' then return jsonb_build_object('error', v); end if;
  return v::jsonb;
end $$;
create or replace function pg_temp.choices(p_s jsonb, p_count int, p_wrong int) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('q', i - 1, 'choice',
           case when i <= p_wrong then (select o from jsonb_array_elements_text(q -> 'options') o where o <> q ->> 'target' limit 1)
                else q ->> 'target' end) order by i), '[]'::jsonb)
    from jsonb_array_elements(p_s -> 'questions') with ordinality as t(q, i) where i <= p_count $$;
create or replace function pg_temp.recognized(p_s jsonb, p_count int) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('q', i - 1, 'result', 'recognized', 'model_key', q ->> 'model_key',
           'model_version', (select m.version from public.recognition_models m where m.key = q ->> 'model_key'),
           'label', q ->> 'target', 'confidence', 0.9) order by i), '[]'::jsonb)
    from jsonb_array_elements(p_s -> 'questions') with ordinality as t(q, i) where i <= p_count $$;
create or replace function pg_temp.pairings(p_s jsonb) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('target', q ->> 'target', 'choice', q ->> 'target') order by i), '[]'::jsonb)
    from jsonb_array_elements(p_s -> 'questions') with ordinality as t(q, i) $$;
create or replace function pg_temp.memory_moves(p_s jsonb) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('a', a.i - 1, 'b', b.i - 1) order by a.i), '[]'::jsonb)
    from jsonb_array_elements(p_s -> 'cards') with ordinality as a(c, i)
    join jsonb_array_elements(p_s -> 'cards') with ordinality as b(c, i) on a.c ->> 'label' = b.c ->> 'label' and a.i < b.i $$;
create or replace function pg_temp.level_answers(n int) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('item_id', i.id, 'result', 'recognized', 'model_key', i.recognition_model_key,
           'model_version', '1.0.0', 'label', i.expected_label, 'confidence', 0.85) order by i.sort_order), '[]'::jsonb)
    from public.game_level_items i where i.level_id = md5('sawtak-vocab:level:missing_letter:' || n)::uuid $$;

do $$
declare a uuid; b uuid; c uuid; s jsonb; r jsonb; t text; v int; w int; i int; bad int; mine jsonb;
begin
  -- 0. Every existing learner: get_my_stats total = the sum of that learner's ledger rows (read through their own login).
  select count(*) into bad from public.profiles p
   where exists (select 1 from public.xp_transactions x where x.user_id = p.id)
     and (pg_temp.stats(p.id) ->> 'total_xp')::int is distinct from pg_temp.xp(p.id);
  perform pg_temp.chk('existing learners: lifetime XP = sum of their ledger rows', bad::text, '0');
  perform pg_temp.chk('existing ledger: every game award matches its round', (select count(*)::text from public.game_sessions g
    where g.status = 'submitted' and g.xp_awarded > 0 and not exists (select 1 from public.xp_transactions x where x.award_key = 'game:' || g.id and x.amount = g.xp_awarded)), '0');
  perform pg_temp.chk('existing ledger: no negative or keyless rows', (select count(*)::text from public.xp_transactions where amount < 0 or award_key is null), '0');

  a := pg_temp.new_user('xp_a_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'xptesta' || substr(md5(random()::text), 1, 6));
  b := pg_temp.new_user('xp_b_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'xptestb' || substr(md5(random()::text), 1, 6));
  c := pg_temp.new_user('xp_c_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'xptestc' || substr(md5(random()::text), 1, 6));
  update public.profiles set username_chosen = true where id in (a, b, c);

  -- 1. Lessons and quizzes (A): 10 XP once per lesson, only when passed; retries never pay again.
  t := pg_temp.lesson(a, 1, pg_temp.answers(pg_temp.nth_lesson(1)));
  perform pg_temp.chk('lesson 1 passed: +10 lesson XP', pg_temp.xp(a, 'source_type = ''lesson''')::text, '10');
  t := pg_temp.lesson(a, 1, pg_temp.answers(pg_temp.nth_lesson(1)), false);
  perform pg_temp.chk('immediate resubmit refused (10 s guard)', t, 'ERR P0001 submitted_too_recently');
  t := pg_temp.lesson(a, 1, pg_temp.answers(pg_temp.nth_lesson(1)));
  perform pg_temp.chk('replaying a passed lesson: no new lesson XP', pg_temp.xp(a, 'source_type = ''lesson''')::text, '10');
  t := pg_temp.lesson(a, 2, pg_temp.answers(pg_temp.nth_lesson(2)));
  t := pg_temp.lesson(a, 3, '[]');
  perform pg_temp.chk('failed quiz: no XP', pg_temp.xp(a, 'source_type = ''lesson''')::text, '20');
  t := pg_temp.lesson(a, 3, pg_temp.answers(pg_temp.nth_lesson(3)));
  perform pg_temp.chk('quiz passed: +10, 3 lessons = 30 lesson XP', pg_temp.xp(a, 'source_type = ''lesson''')::text, '30');
  perform pg_temp.chk('one ledger row per lesson', (select count(*)::text from public.xp_transactions where user_id = a and source_type = 'lesson'), '3');
  perform pg_temp.chk('lesson badges paid once each (First Steps etc.)',
    (select (count(*) = count(distinct award_key))::text from public.xp_transactions where user_id = a and source_type = 'achievement'), 'true');
  perform pg_temp.chk('A: get_my_stats total = ledger', (pg_temp.stats(a) ->> 'total_xp'), pg_temp.xp(a)::text);

  -- 2. Every game (B), server XP rules.
  s := pg_temp.start2(b, 'guess_sign', 'easy', null);
  r := pg_temp.submit(b, s, pg_temp.choices(s, 10, 0), 60);
  perform pg_temp.chk('Guess the Sign perfect: 15 XP (10 correct + 5 completion)', r ->> 'xp_awarded', '15');
  perform pg_temp.chk('same round submitted again: refused, no XP', pg_temp.submit(b, s, pg_temp.choices(s, 10, 0), 60) ->> 'error', 'ERR P0001 session_closed');
  s := pg_temp.start2(b, 'guess_sign', 'medium', null);
  r := pg_temp.submit(b, s, pg_temp.choices(s, 3, 3), 30);
  perform pg_temp.chk('Guess the Sign out of hearts with 0 correct: 0 XP', r ->> 'xp_awarded', '0');
  s := pg_temp.start2(b, 'match_signs', 'medium', null);
  r := pg_temp.submit(b, s, pg_temp.pairings(s), 30);
  perform pg_temp.chk('Match the Signs, no mistakes: 10 XP', r ->> 'xp_awarded', '10');
  s := pg_temp.start2(b, 'memory', 'easy', null);
  r := pg_temp.submit(b, s, pg_temp.memory_moves(s), 30);
  perform pg_temp.chk('Memory easy, perfect: 9 XP (6 + 3 few moves)', r ->> 'xp_awarded', '9');
  s := pg_temp.start2(b, 'camera_challenge', 'easy', null);
  r := pg_temp.submit(b, s, pg_temp.recognized(s, 5), 30);
  perform pg_temp.chk('Camera Challenge 5/5: 10 XP (2 per sign)', r ->> 'xp_awarded', '10');
  s := pg_temp.start2(b, 'speed_challenge', null, 'watch_and_guess', '{"round_seconds": 30}');
  r := pg_temp.submit(b, s, pg_temp.choices(s, 18, 0), 31);
  perform pg_temp.chk('Speed Watch and Guess 18 correct: 18 XP (1 each, max 20)', r ->> 'xp_awarded', '18');
  s := pg_temp.start2(b, 'speed_challenge', null, 'see_and_sign', '{"round_seconds": 60}');
  r := pg_temp.submit(b, s, pg_temp.recognized(s, 12), 61);
  perform pg_temp.chk('Speed See and Sign 12 signs: 20 XP (2 each, max 20)', r ->> 'xp_awarded', '20');
  t := pg_temp.q(b, format('select public.submit_game_level(%L::uuid, %L::jsonb)::text', md5('sawtak-vocab:level:missing_letter:1')::uuid, pg_temp.level_answers(1)));
  perform pg_temp.chk('Missing Letter level 1 first completion: 10 XP', pg_temp.xp(b, 'award_key like ''game_level:%''')::text, '10');
  update public.game_level_progress set last_played_at = now() - interval '1 minute' where user_id = b;
  t := pg_temp.q(b, format('select public.submit_game_level(%L::uuid, %L::jsonb)::text', md5('sawtak-vocab:level:missing_letter:1')::uuid, pg_temp.level_answers(1)));
  perform pg_temp.chk('Missing Letter level replayed: no new XP', pg_temp.xp(b, 'award_key like ''game_level:%''')::text, '10');
  perform pg_temp.chk('B: every game round = exactly one ledger row with its XP', (select count(*)::text from public.game_sessions g
    where g.user_id = b and g.status = 'submitted' and g.xp_awarded > 0
      and (select count(*) from public.xp_transactions x where x.award_key = 'game:' || g.id and x.amount = g.xp_awarded) <> 1), '0');
  perform pg_temp.chk('game badges: Game Time + Game Explorer (5 games) + Quick Hands (30 s round)',
    (select string_agg(b2.code, ',' order by b2.code) from public.user_badges ub join public.badges b2 on b2.id = ub.badge_id where ub.user_id = b),
    'game_explorer,game_first,speed_15');
  perform pg_temp.chk('B: lifetime = games + Missing Letter + badges', pg_temp.xp(b)::text,
    ((select sum(xp_awarded) from public.game_sessions where user_id = b) + 10 + (select sum(b2.xp_reward) from public.user_badges ub join public.badges b2 on b2.id = ub.badge_id where ub.user_id = b))::text);

  -- 3. Daily cap: 60 XP per game per learner day; once reached a round still saves with 0 XP.
  for i in 1 .. 5 loop
    s := pg_temp.start2(b, 'guess_sign', 'easy', null);
    r := pg_temp.submit(b, s, pg_temp.choices(s, 10, 0), 60);
  end loop;
  perform pg_temp.chk('Guess the Sign today never above 60', (select sum(xp_awarded)::text from public.game_sessions where user_id = b and game = 'guess_sign'), '60');
  perform pg_temp.chk('capped round reports xp_capped and 0 XP', (r ->> 'xp_capped') || ' ' || (r ->> 'xp_awarded'), 'true 0');
  update public.game_sessions set submitted_at = public.learning_day_start(b) - interval '1 minute' where user_id = b and game = 'guess_sign';
  perform pg_temp.chk('the cap counts the learner''s day: rounds before local midnight do not count today', public.game_xp_today(b, 'guess_sign')::text, '0');

  -- 4. Lifetime, weekly and daily totals reconcile with the ledger.
  mine := pg_temp.stats(b);
  perform pg_temp.chk('B: get_my_stats total_xp = sum of ledger', mine ->> 'total_xp', pg_temp.xp(b)::text);
  perform pg_temp.chk('B: xp_this_week = positive ledger rows since Monday 00:00 UTC', mine ->> 'xp_this_week',
    pg_temp.xp(b, format('amount > 0 and created_at >= %L', public.week_start_utc(now())))::text);
  perform pg_temp.chk('weekly ranking XP = the same weekly sum', (select weekly_xp::text from public.weekly_ranking(public.week_start_utc(now()), b) where user_id = b), mine ->> 'xp_this_week');
  perform pg_temp.chk('weekly leaderboard "me" = the same weekly sum', (pg_temp.q(b, 'select public.get_weekly_leaderboard(0, 50, 0)::text')::jsonb -> 'me' ->> 'weekly_xp'), mine ->> 'xp_this_week');
  perform pg_temp.chk('B ranks above A (more weekly XP)', (select (min(rank_position) filter (where user_id = b) < min(rank_position) filter (where user_id = a))::text
     from public.weekly_ranking(public.week_start_utc(now()), b)), 'true');
  update public.profiles set show_on_leaderboard = false where id = a;
  perform pg_temp.chk('opted-out A hidden from B''s weekly ranking', (select count(*)::text from public.weekly_ranking(public.week_start_utc(now()), b) where user_id = a), '0');
  perform pg_temp.chk('opted-out A still sees own rank', (select count(*)::text from public.weekly_ranking(public.week_start_utc(now()), a) where user_id = a), '1');
  perform pg_temp.info('legacy get_leaderboard (not used by the app) lists opted-out A',
    pg_temp.q(b, format('select count(*)::text from public.get_leaderboard(''all_time'', false, 100) g where g.id = %L', a)));

  -- 5. Local days, midnight and daylight saving (Asia/Beirut: UTC+3 in summer, UTC+2 in winter).
  insert into public.user_settings (user_id, timezone) values (c, 'Asia/Beirut') on conflict (user_id) do update set timezone = excluded.timezone;
  insert into public.xp_transactions (user_id, source_type, amount, award_key, description, created_at) values
    (c, 'adjustment', 5, 'test:c:1', 'test', '2026-01-15 21:29:59+00'),
    (c, 'adjustment', 7, 'test:c:2', 'test', '2026-01-15 22:00:00+00'),
    (c, 'adjustment', 3, 'test:c:3', 'test', '2026-07-15 20:59:59+00'),
    (c, 'adjustment', 4, 'test:c:4', 'test', '2026-07-15 21:00:00+00');
  perform pg_temp.chk('daily XP by local day (winter 23:29:59 vs 00:00, summer 23:59:59 vs 00:00)',
    (select string_agg(d || '=' || s2, ' ' order by d) from (select (x.created_at at time zone public.learning_timezone(c))::date d, sum(amount) s2
       from public.xp_transactions x where x.user_id = c group by 1) t), '2026-01-15=5 2026-01-16=7 2026-07-15=3 2026-07-16=4');
  perform pg_temp.chk('local midnight = start of the learner day', extract(hour from public.learning_day_start(c) at time zone 'Asia/Beirut')::text, '0');
  update public.user_settings set timezone = 'Mars/Olympus' where user_id = c;
  perform pg_temp.chk('unknown time zone falls back to Asia/Beirut', public.learning_timezone(c), 'Asia/Beirut');
  perform pg_temp.chk('week starts Monday 00:00 UTC', to_char(public.week_start_utc('2026-11-21 12:00+00'), 'Dy YYYY-MM-DD HH24:MI TZH'), 'Mon 2026-11-16 00:00 +00');
  perform pg_temp.chk('Monday 01:30 in Beirut still belongs to the previous leaderboard week',
    (public.week_start_utc('2026-11-23 01:30:00+02') = public.week_start_utc('2026-11-22 12:00+00'))::text, 'true');

  -- 6. Streaks use the learner day.
  update public.user_settings set timezone = 'Asia/Beirut' where user_id = c;
  perform pg_temp.chk('first activity: streak 1', public.record_learning_activity(c)::text, '1');
  perform pg_temp.chk('same day again: still 1', public.record_learning_activity(c)::text, '1');
  update public.streaks set last_active_date = public.learning_day(c) - 1 where user_id = c;
  perform pg_temp.chk('next local day: 2', public.record_learning_activity(c)::text, '2');
  update public.streaks set last_active_date = public.learning_day(c) - 3 where user_id = c;
  perform pg_temp.chk('missed days: back to 1', public.record_learning_activity(c)::text, '1');
  update public.streaks set last_active_date = public.learning_day(c) - 2, current_streak = 5, longest_streak = 5 where user_id = c;
  perform pg_temp.chk('get_my_stats shows 0 once a day was missed (stored 5)', pg_temp.stats(c) ->> 'current_streak', '0');

  -- 7. Achievements: awarded once, no XP twice, century_club counts lesson/game XP only.
  v := pg_temp.xp(b);
  perform pg_temp.chk('award_achievements again: nothing new', public.award_achievements(b)::text, '[]');
  perform pg_temp.chk('...and no new XP', pg_temp.xp(b)::text, v::text);
  perform pg_temp.chk('base_xp metric excludes badge XP', public.achievement_metric(b, '{"metric":"base_xp"}')::text, pg_temp.xp(b, 'source_type <> ''achievement''')::text);

  -- 8. The ledger cannot be written by learners or duplicated.
  perform pg_temp.chk('learner cannot insert XP', pg_temp.q(b, format('insert into public.xp_transactions (user_id, source_type, amount, award_key) values (%L, ''bonus'', 999, ''x:%s'') returning 1', b, b)), 'ERR 42501%');
  perform pg_temp.chk('learner cannot change XP', pg_temp.q(b, 'update public.xp_transactions set amount = 999 returning 1'), 'NULL');
  perform pg_temp.chk('learner cannot delete XP', pg_temp.q(b, 'delete from public.xp_transactions returning 1'), 'NULL');
  w := pg_temp.xp(b);
  begin
    insert into public.xp_transactions (user_id, source_type, amount, award_key) select user_id, source_type, amount, award_key
      from public.xp_transactions where user_id = b and award_key like 'game:%' limit 1;
    perform pg_temp.chk('the same award key twice is impossible', 'inserted', 'unique');
  exception when unique_violation then perform pg_temp.chk('the same award key twice is impossible', 'unique', 'unique');
  end;
  perform pg_temp.chk('B ledger unchanged by refused writes', pg_temp.xp(b)::text, w::text);
end $$;

do $$
declare v text; f int;
begin
  select string_agg(line, E'\n' order by n), count(*) filter (where not ok) into v, f from t_report;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', v, (select count(*) from t_report), f, case when f = 0 then ' -- ALL PASSED' else '' end;
end $$;
