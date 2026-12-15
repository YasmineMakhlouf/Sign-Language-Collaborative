-- Rolled-back test of migration 20261114221231_sign_games (server-authoritative sign games).
-- SAFE TO RUN: temporary users only; ends with 'TEST REPORT' (everything rolled back). Expected: "... ALL PASSED".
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
create or replace function pg_temp.start(p_user uuid, p_game text, p_deck text, p_diff text default null) returns jsonb language plpgsql as $$
declare v text := pg_temp.q(p_user, format('select public.start_game_session(%L, %L, %L)::text', p_game, p_deck, p_diff));
begin
  if v like 'ERR%' then return jsonb_build_object('error', v); end if;
  return v::jsonb;
end $$;
create or replace function pg_temp.submit(p_user uuid, p_session text, p_answers jsonb) returns text language plpgsql as $$
begin return pg_temp.q(p_user, format('select public.submit_game_session(%L::uuid, %L::jsonb)::text', p_session, p_answers)); end $$;
-- Pretend the round started p_seconds ago (the server measures time itself).
create or replace function pg_temp.age(p_session text, p_seconds int) returns void language sql as $$
  update public.game_sessions set started_at = now() - make_interval(secs => p_seconds) where id = p_session::uuid $$;
-- Choice answers: p_wrong = how many of the first answers pick a wrong option.
create or replace function pg_temp.choices(p_s jsonb, p_count int, p_wrong int) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('q', i - 1, 'choice',
           case when i <= p_wrong then (select o from jsonb_array_elements_text(q -> 'options') o where o <> q ->> 'target' limit 1)
                else q ->> 'target' end) order by i), '[]'::jsonb)
    from jsonb_array_elements(p_s -> 'questions') with ordinality as t(q, i) where i <= p_count $$;

do $$
declare a uuid; b uuid; s jsonb; r text; v jsonb; ok_opts boolean; mem jsonb; moves jsonb; i int; j int; xp_before int;
begin
  a := pg_temp.new_user('sg_a_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'sgtesta' || substr(md5(random()::text), 1, 6));
  b := pg_temp.new_user('sg_b_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'sgtestb' || substr(md5(random()::text), 1, 6));

  -- Starting
  perform pg_temp.chk('anon cannot start', pg_temp.start(null, 'guess_sign', 'numbers') ->> 'error', 'ERR 42501%');
  perform pg_temp.chk('unknown game refused', pg_temp.start(a, 'chess', 'numbers') ->> 'error', 'ERR 22023 unknown_game');
  perform pg_temp.chk('memory needs a difficulty', pg_temp.start(a, 'memory', 'letters') ->> 'error', 'ERR 22023 unknown_difficulty');
  s := pg_temp.start(a, 'guess_sign', 'numbers');
  perform pg_temp.chk('guess: 10 questions', jsonb_array_length(s -> 'questions')::text, '10');
  select bool_and(jsonb_array_length(q -> 'options') = 4 and (q -> 'options') ? (q ->> 'target')
                  and (select count(distinct o) from jsonb_array_elements_text(q -> 'options') o) = 4
                  and (q ->> 'target') = any (array['0','1','2','3','4','5','6','7','8','9','10']))
    into ok_opts from jsonb_array_elements(s -> 'questions') q;
  perform pg_temp.chk('guess: 4 different options incl. the target, numbers deck only', ok_opts::text, 'true');
  perform pg_temp.chk('guess: 10 different targets', (select count(distinct q ->> 'target') from jsonb_array_elements(s -> 'questions') q)::text, '10');

  -- Scoring is the server's
  perform pg_temp.chk('submitted instantly -> too_fast', pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 10, 0)), 'ERR P0001 too_fast');
  perform pg_temp.age(s ->> 'session_id', 60);
  perform pg_temp.chk('choice that was not offered -> refused',
    pg_temp.submit(a, s ->> 'session_id', jsonb_build_array(jsonb_build_object('q', 0, 'choice', 'zz'))), 'ERR 22023 choice_not_offered');
  perform pg_temp.chk('answers out of order -> refused',
    pg_temp.submit(a, s ->> 'session_id', jsonb_build_array(jsonb_build_object('q', 3, 'choice', (s -> 'questions' -> 3) ->> 'target'))), 'ERR 22023 answers_out_of_order');
  perform pg_temp.chk('5 of 10 without losing hearts -> round_incomplete', pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 5, 0)), 'ERR 22023 round_incomplete');
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 10, 1));
  perform pg_temp.chk('guess 9/10: completed, score 90, xp 14', (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'score') || ' ' || (r::jsonb ->> 'xp_awarded'), 'true 90 14');
  perform pg_temp.chk('xp row once, key game:<session>, source bonus',
    (select count(*) || ' ' || max(amount) || ' ' || max(source_type) from public.xp_transactions where award_key = 'game:' || (s ->> 'session_id')), '1 14 bonus');
  perform pg_temp.chk('second submission -> session_closed', pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 10, 0)), 'ERR P0001 session_closed');
  perform pg_temp.chk('first finished game -> Game Time achievement', (r::jsonb -> 'achievements' @> '[{"code":"game_first"}]')::text, 'true');
  perform pg_temp.chk('personal best saved', (select best_score::text from public.game_stats where user_id = a and game = 'guess_sign' and variant = 'numbers'), '90');

  s := pg_temp.start(a, 'guess_sign', 'letters');
  perform pg_temp.age(s ->> 'session_id', 60);
  perform pg_temp.chk('letters deck: targets are letter classes',
    (select bool_and((q ->> 'target') = any (array(select unnest(classes::text[]) from public.recognition_models where key = 'alphabet_v2_combined'))) from jsonb_array_elements(s -> 'questions') q)::text, 'true');
  perform pg_temp.chk('answers after the 3rd mistake -> refused', pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 4, 3)), 'ERR 22023 answers_after_last_heart');
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 3, 3));
  perform pg_temp.chk('out of hearts: not completed, 0 xp', (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'xp_awarded'), 'false 0');

  -- One open round per game
  s := pg_temp.start(a, 'guess_sign', 'numbers');
  v := pg_temp.start(a, 'guess_sign', 'numbers');
  perform pg_temp.age(s ->> 'session_id', 60);
  perform pg_temp.chk('older open round abandoned when a new one starts', pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 10, 0)), 'ERR P0001 session_closed');

  -- Speed Challenge
  s := pg_temp.start(a, 'speed_challenge', 'letters');
  perform pg_temp.chk('speed: 180 questions', jsonb_array_length(s -> 'questions')::text, '180');
  perform pg_temp.age(s ->> 'session_id', 20);
  perform pg_temp.chk('speed before 60 s -> round_not_finished', pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 10, 0)), 'ERR P0001 round_not_finished');
  perform pg_temp.age(s ->> 'session_id', 61);
  perform pg_temp.chk('speed: 180 answers in 61 s -> too_fast', pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 180, 0)), 'ERR P0001 too_fast');
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 30, 4));
  perform pg_temp.chk('speed 26/30: score 26, xp capped at 20, new best',
    (r::jsonb ->> 'score') || ' ' || (r::jsonb ->> 'xp_awarded') || ' ' || (r::jsonb ->> 'new_best'), '26 20 true');
  perform pg_temp.chk('Quick Hands achievement (15+ in Speed)', (r::jsonb -> 'achievements' @> '[{"code":"speed_15"}]')::text, 'true');

  -- Match the Signs
  s := pg_temp.start(a, 'match_signs', 'numbers');
  perform pg_temp.chk('match: 4 different signs', (select count(distinct q ->> 'target') from jsonb_array_elements(s -> 'questions') q)::text, '4');
  perform pg_temp.age(s ->> 'session_id', 30);
  v := jsonb_build_array(jsonb_build_object('target', s -> 'questions' -> 0 ->> 'target', 'choice', s -> 'questions' -> 1 ->> 'target'));
  for i in 0 .. 3 loop v := v || jsonb_build_object('target', s -> 'questions' -> i ->> 'target', 'choice', s -> 'questions' -> i ->> 'target'); end loop;
  r := pg_temp.submit(a, s ->> 'session_id', v);
  perform pg_temp.chk('match with 1 wrong attempt: completed, 1 mistake, xp 8',
    (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'mistakes') || ' ' || (r::jsonb ->> 'xp_awarded'), 'true 1 8');
  s := pg_temp.start(a, 'match_signs', 'letters');
  perform pg_temp.age(s ->> 'session_id', 30);
  v := '[]'::jsonb;
  for i in 0 .. 3 loop v := v || jsonb_build_object('target', s -> 'questions' -> 0 ->> 'target', 'choice', s -> 'questions' -> 0 ->> 'target'); end loop;
  perform pg_temp.chk('match: pairing an already matched sign -> refused', pg_temp.submit(a, s ->> 'session_id', v), 'ERR 22023 invalid_attempt');

  -- Memory (the board is the server's)
  s := pg_temp.start(a, 'memory', 'letters', 'hard');
  perform pg_temp.chk('memory hard: 16 cards, 8 pairs', jsonb_array_length(s -> 'cards') || ' ' || jsonb_array_length(s -> 'questions'), '16 8');
  s := pg_temp.start(a, 'memory', 'numbers', 'easy');
  mem := s -> 'cards';
  perform pg_temp.chk('memory easy: 8 cards, each label once as sign and once as meaning',
    (select count(*) = 4 from (select c ->> 'label' l, count(*) filter (where (c ->> 'sign')::boolean) si, count(*) filter (where not (c ->> 'sign')::boolean) me
                               from jsonb_array_elements(mem) c group by 1) x where si = 1 and me = 1)::text, 'true');
  moves := '[]'::jsonb;
  -- One wrong move (two sign cards), then every pair.
  select jsonb_build_object('a', min(n) - 1, 'b', max(n) - 1) into v from (select n from jsonb_array_elements(mem) with ordinality t(c, n) where (c ->> 'sign')::boolean order by n limit 2) x;
  moves := moves || v;
  for i in 0 .. 7 loop
    if (mem -> i ->> 'sign')::boolean then
      select n - 1 into j from jsonb_array_elements(mem) with ordinality t(c, n) where c ->> 'label' = mem -> i ->> 'label' and not (c ->> 'sign')::boolean;
      moves := moves || jsonb_build_object('a', i, 'b', j);
    end if;
  end loop;
  perform pg_temp.age(s ->> 'session_id', 40);
  perform pg_temp.chk('memory: a move on a matched card -> refused',
    pg_temp.submit(a, s ->> 'session_id', moves || (moves -> 1)), 'ERR 22023 invalid_move');
  r := pg_temp.submit(a, s ->> 'session_id', moves);
  perform pg_temp.chk('memory easy in 5 moves: completed, xp 9 (6 + 3 for <= pairs+2)',
    (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'moves') || ' ' || (r::jsonb ->> 'xp_awarded'), 'true 5 9');

  -- Camera Challenge (answers checked like the lessons)
  s := pg_temp.start(a, 'camera_challenge', 'letters');
  perform pg_temp.chk('camera: 5 signs, Letters model', jsonb_array_length(s -> 'questions') || ' ' || (s ->> 'model_key'), '5 alphabet_v2_combined');
  perform pg_temp.age(s ->> 'session_id', 60);
  v := '[]'::jsonb;
  for i in 0 .. 4 loop
    v := v || jsonb_build_object('q', i, 'result', 'recognized', 'model_key', case when i = 0 then 'numbers_v2_handcount' else 'alphabet_v2_combined' end,
                                 'model_version', '1.0.0', 'label', s -> 'questions' -> i ->> 'target', 'confidence', case when i = 1 then 0.5 else 0.9 end);
  end loop;
  r := pg_temp.submit(a, s ->> 'session_id', v);
  perform pg_temp.chk('camera: wrong model and low confidence are mistakes (3/5 ok), xp 6',
    (r::jsonb ->> 'correct') || ' ' || (r::jsonb ->> 'mistakes') || ' ' || (r::jsonb ->> 'xp_awarded'), '3 2 6');

  -- Daily XP cap per game
  for i in 1 .. 6 loop
    s := pg_temp.start(a, 'guess_sign', 'numbers');
    perform pg_temp.age(s ->> 'session_id', 60);
    r := pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 10, 0));
  end loop;
  perform pg_temp.chk('guess XP today never above 60', (select sum(xp_awarded)::text from public.game_sessions where user_id = a and game = 'guess_sign'), '60');
  perform pg_temp.chk('...capped round still reports xp_capped', (r::jsonb ->> 'xp_capped') || ' ' || (r::jsonb ->> 'xp_awarded'), 'true 0');

  -- Privacy and direct writes
  perform pg_temp.chk('B cannot see A''s sessions', pg_temp.q(b, format('select count(*)::text from public.game_sessions where user_id = %L', a)), '0');
  perform pg_temp.chk('B cannot submit A''s session', pg_temp.submit(b, (select id::text from public.game_sessions where user_id = a order by started_at desc limit 1), '[]'), 'ERR P0002 session_not_found');
  perform pg_temp.chk('learner cannot insert sessions directly',
    pg_temp.q(a, format('insert into public.game_sessions (user_id, game, deck, model_key, questions) values (%L, ''memory'', ''numbers'', ''numbers_v2_handcount'', ''[]'') returning 1', a)), 'ERR 42501%');
  perform pg_temp.chk('learner cannot write game_stats', pg_temp.q(a, 'update public.game_stats set best_score = 9999 returning 1'), 'ERR 42501%');
  perform pg_temp.chk('...best score unchanged', (select best_score::text from public.game_stats where user_id = a and game = 'speed_challenge' and variant = 'letters'), '26');
  perform pg_temp.chk('get_game_stats for A', (pg_temp.q(a, 'select public.get_game_stats()::text')::jsonb ->> 'daily_xp_cap'), '60');
end $$;

do $$
declare v text; f int;
begin
  select string_agg(line, E'\n' order by n), count(*) filter (where not ok) into v, f from t_report;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', v, (select count(*) from t_report), f, case when f = 0 then ' -- ALL PASSED' else '' end;
end $$;
