-- Rolled-back test of migration 20261120215648_mixed_sign_games (mixed categories, difficulties, Speed modes, timers).
-- SAFE TO RUN: temporary users only; ends with 'TEST REPORT' (everything rolled back). Expected: "... ALL PASSED".
-- To test BEFORE applying, run in ONE request: the "before" snapshot below, then the migration, then this file.
--   create temp table t_before as select * from pg_temp.snapshot();   (after creating pg_temp.snapshot from this file)
create temp table if not exists t_report (n serial, ok boolean, line text);
create or replace function pg_temp.snapshot() returns table (item text, value text) language sql as $$
  select 'game_sessions', md5(coalesce(string_agg(row(id, user_id, game, deck, difficulty, model_key, questions, cards, status, started_at,
           expires_at, submitted_at, answers, completed, correct, mistakes, answered, moves, score, duration_ms, xp_awarded)::text, ',' order by id), ''))
    from public.game_sessions where started_at < now() - interval '1 second'
  union all select 'game_stats', md5(coalesce(string_agg(gs::text, ',' order by user_id, game, variant), '')) from public.game_stats gs
  union all select 'user_badges', md5(coalesce(string_agg(b::text, ',' order by b::text), '')) from public.user_badges b
  union all select 'xp_transactions', md5(coalesce(string_agg(x::text, ',' order by x::text), '')) from public.xp_transactions x
  union all select 'game_levels', md5(coalesce(string_agg(l::text, ',' order by l::text), '')) from public.game_levels l $$;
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
create or replace function pg_temp.start2(p_user uuid, p_game text, p_deck text, p_diff text, p_mode text, p_settings jsonb default '{}')
returns jsonb language plpgsql as $$
declare v text := pg_temp.q(p_user, format('select public.start_game_session(%L, %L, %L, %L, %L::jsonb)::text', p_game, p_deck, p_diff, p_mode, p_settings));
begin
  if v like 'ERR%' then return jsonb_build_object('error', v); end if;
  return v::jsonb;
end $$;
create or replace function pg_temp.submit(p_user uuid, p_session text, p_answers jsonb) returns text language plpgsql as $$
begin return pg_temp.q(p_user, format('select public.submit_game_session(%L::uuid, %L::jsonb)::text', p_session, p_answers)); end $$;
create or replace function pg_temp.age(p_session text, p_seconds int) returns void language sql as $$
  update public.game_sessions set started_at = now() - make_interval(secs => p_seconds) where id = p_session::uuid $$;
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
create or replace function pg_temp.pairings(p_s jsonb, p_count int) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('target', q ->> 'target', 'choice', q ->> 'target') order by i), '[]'::jsonb)
    from jsonb_array_elements(p_s -> 'questions') with ordinality as t(q, i) where i <= p_count $$;
create or replace function pg_temp.memory_moves(p_s jsonb) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('a', a.i - 1, 'b', b.i - 1) order by a.i), '[]'::jsonb)
    from jsonb_array_elements(p_s -> 'cards') with ordinality as a(c, i)
    join jsonb_array_elements(p_s -> 'cards') with ordinality as b(c, i) on a.c ->> 'label' = b.c ->> 'label' and a.i < b.i $$;
-- Every question's category and model match the server's catalog, options include the target, are distinct and contain
-- no look-alike pair.
create or replace function pg_temp.questions_valid(p_s jsonb, p_choices int) returns boolean language sql as $$
  select bool_and(public.game_category_model(q ->> 'category') = q ->> 'model_key'
                  and (q ->> 'target') = any (public.game_category_pool(q ->> 'category'))
                  and (p_choices = 0 or (jsonb_array_length(q -> 'options') = p_choices and (q -> 'options') ? (q ->> 'target')
                       and (select count(distinct o) from jsonb_array_elements_text(q -> 'options') o) = p_choices
                       and not exists (select 1 from jsonb_array_elements_text(q -> 'options') x, jsonb_array_elements_text(q -> 'options') y
                                        where public.game_confusable(x, y)))))
    from jsonb_array_elements(p_s -> 'questions') q $$;
create or replace function pg_temp.categories(p_s jsonb) returns text language sql as $$
  select string_agg(c || '=' || n, ' ' order by c) from (select q ->> 'category' c, count(*) n from jsonb_array_elements(p_s -> 'questions') q group by 1) x $$;
create or replace function pg_temp.repeats(p_s jsonb) returns int language sql as $$
  select count(*)::int from jsonb_array_elements(p_s -> 'questions') with ordinality a(q, i)
    join jsonb_array_elements(p_s -> 'questions') with ordinality b(q, i) on b.i = a.i + 1 and a.q ->> 'target' = b.q ->> 'target' $$;

do $$
declare a uuid; b uuid; c uuid; s jsonb; r text; v jsonb; x text;
begin
  -- Existing data untouched by the migration (only checked when the "before" snapshot was taken in the same run).
  if to_regclass('pg_temp.t_before') is not null then
    for x in select item from pg_temp.snapshot() loop
      perform pg_temp.chk('existing ' || x || ' unchanged by the migration',
        ((select value from pg_temp.snapshot() where item = x) = (select value from t_before where item = x))::text, 'true');
    end loop;
  end if;
  perform pg_temp.chk('existing rounds keep empty mode / timers',
    (select count(*)::text from public.game_sessions where mode is not null or question_seconds is not null or round_seconds is not null), '0');
  perform pg_temp.chk('deck check is the superset', (select pg_get_constraintdef(oid) from pg_constraint where conname = 'game_sessions_deck_check'),
    '%numbers%letters%health%mixed%');

  a := pg_temp.new_user('mx_a_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'mxtesta' || substr(md5(random()::text), 1, 6));
  b := pg_temp.new_user('mx_b_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'mxtestb' || substr(md5(random()::text), 1, 6));

  -- Backward compatibility: the old 3-argument start and old-style rounds score exactly as before.
  s := pg_temp.start(a, 'guess_sign', 'numbers');
  perform pg_temp.chk('old start: guess numbers still works (10 q, 4 options, model set)',
    jsonb_array_length(s -> 'questions') || ' ' || jsonb_array_length(s -> 'questions' -> 0 -> 'options') || ' ' || (s ->> 'model_key'), '10 4 numbers_v2_handcount');
  perform pg_temp.chk('old start: round has no timers / mode',
    (select coalesce(mode, '-') || coalesce(question_seconds::text, '-') || coalesce(round_seconds::text, '-') from public.game_sessions where id = (s ->> 'session_id')::uuid), '---');
  perform pg_temp.age(s ->> 'session_id', 30);
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 10, 1));
  perform pg_temp.chk('old guess round: 9 correct, completed, xp 14, variant numbers',
    (r::jsonb ->> 'correct') || ' ' || (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'xp_awarded') || ' ' || (r::jsonb ->> 'variant'), '9 true 14 numbers');
  s := pg_temp.start(a, 'memory', 'letters', 'easy');
  perform pg_temp.chk('old start: memory easy still 4 pairs / 8 cards', jsonb_array_length(s -> 'cards')::text, '8');
  perform pg_temp.age(s ->> 'session_id', 30);
  r := pg_temp.submit(a, s ->> 'session_id', '[{"a":0,"b":0}]');
  perform pg_temp.chk('old memory round: invalid move still refused', r, 'ERR 22023 invalid_move');
  r := pg_temp.submit(a, s ->> 'session_id', jsonb_build_array(pg_temp.memory_moves(s) -> 0));
  perform pg_temp.chk('old memory round: unfinished still refused (no timer)', r, 'ERR 22023 round_incomplete');
  s := pg_temp.start(a, 'speed_challenge', 'letters');
  perform pg_temp.age(s ->> 'session_id', 40);
  perform pg_temp.chk('old speed round: still needs 55 s', pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 5, 0)), 'ERR P0001 round_not_finished');
  perform pg_temp.age(s ->> 'session_id', 61);
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 30, 4));
  perform pg_temp.chk('old speed round: scored as before (26 correct, xp 20, variant letters)',
    (r::jsonb ->> 'score') || ' ' || (r::jsonb ->> 'xp_awarded') || ' ' || (r::jsonb ->> 'variant'), '26 20 letters');
  perform pg_temp.chk('old 60 s speed round counts for Quick Hands', (select count(*)::text from public.user_badges ub join public.badges bd on bd.id = ub.badge_id
    where ub.user_id = a and bd.code = 'speed_15'), '1');
  s := pg_temp.start(b, 'camera_challenge', 'letters');
  v := pg_temp.recognized(s, 5);
  perform pg_temp.age(s ->> 'session_id', 30);
  r := pg_temp.submit(b, s ->> 'session_id', (select jsonb_agg(e || jsonb_build_object('model_key', 'alphabet_v2_combined', 'model_version', '1.0.0')) from jsonb_array_elements(v) e));
  perform pg_temp.chk('old camera round (no per-question model): uses the round model, 5 correct, xp 10',
    (r::jsonb ->> 'correct') || ' ' || (r::jsonb ->> 'xp_awarded'), '5 10');

  -- Validation of the new start.
  perform pg_temp.chk('anon cannot start', pg_temp.start2(null, 'guess_sign', 'mixed', 'easy', null) ->> 'error', 'ERR 42501%');
  perform pg_temp.chk('unknown deck', pg_temp.start2(a, 'guess_sign', 'colours', 'easy', null) ->> 'error', 'ERR 22023 unknown_deck');
  perform pg_temp.chk('guess needs a difficulty', pg_temp.start2(a, 'guess_sign', 'mixed', null, null) ->> 'error', 'ERR 22023 unknown_difficulty');
  perform pg_temp.chk('mode only for speed', pg_temp.start2(a, 'guess_sign', 'mixed', 'easy', 'see_and_sign') ->> 'error', 'ERR 22023 unknown_mode');
  perform pg_temp.chk('speed needs a mode', pg_temp.start2(a, 'speed_challenge', 'mixed', null, null) ->> 'error', 'ERR 22023 unknown_mode');
  perform pg_temp.chk('settings must be an object', pg_temp.start2(a, 'guess_sign', 'mixed', 'easy', null, '[1]') ->> 'error', 'ERR 22023 invalid_settings');

  -- Guess the Sign, mixed.
  s := pg_temp.start2(a, 'guess_sign', 'mixed', 'easy', null, '{"choices": 3, "question_seconds": 20}');
  perform pg_temp.chk('mixed guess: no single model, 10 q, 20 s', coalesce(s ->> 'model_key', 'null') || ' ' || jsonb_array_length(s -> 'questions') || ' ' || (s ->> 'question_seconds'), 'null 10 20');
  perform pg_temp.chk('mixed guess: category, model and 3 valid options per question', pg_temp.questions_valid(s, 3)::text, 'true');
  perform pg_temp.chk('mixed guess: all three categories used (3-4 each)', pg_temp.categories(s), 'health=_ letters=_ numbers=_');
  perform pg_temp.chk('mixed guess: no sign twice in a row', pg_temp.repeats(s)::text, '0');
  perform pg_temp.chk('mixed round row: deck mixed, model null, timer stored',
    (select deck || ' ' || coalesce(model_key, 'null') || ' ' || question_seconds from public.game_sessions where id = (s ->> 'session_id')::uuid), 'mixed null 20');
  s := pg_temp.start2(a, 'guess_sign', 'mixed', 'medium', null, '{"choices": 99, "question_seconds": 1}');
  perform pg_temp.chk('settings clamped: 99 choices -> 6, 1 s -> 5 s',
    jsonb_array_length(s -> 'questions' -> 0 -> 'options') || ' ' || (s ->> 'question_seconds'), '6 5');
  s := pg_temp.start2(a, 'guess_sign', 'mixed', 'hard', null, '{"question_seconds": 999}');
  perform pg_temp.chk('defaults: hard = 4 options, 999 s clamped to 60', jsonb_array_length(s -> 'questions' -> 0 -> 'options') || ' ' || (s ->> 'question_seconds'), '4 60');
  perform pg_temp.chk('hard: wrong options come from the same category',
    (select bool_and((select count(*) from jsonb_array_elements_text(q -> 'options') o where o = any (public.game_category_pool(q ->> 'category'))) = 4)::text
       from jsonb_array_elements(s -> 'questions') q), 'true');
  s := pg_temp.start2(a, 'guess_sign', 'mixed', 'hard', null);
  perform pg_temp.chk('defaults: hard = 7 s per question', s ->> 'question_seconds', '7');
  v := jsonb_build_array(jsonb_build_object('q', 0, 'result', 'timeout'), jsonb_build_object('q', 1, 'result', 'timeout'), jsonb_build_object('q', 2, 'result', 'timeout'));
  perform pg_temp.age(s ->> 'session_id', 10);
  perform pg_temp.chk('3 time-outs need at least 3 x 6 s', pg_temp.submit(a, s ->> 'session_id', v), 'ERR P0001 too_fast');
  perform pg_temp.age(s ->> 'session_id', 25);
  r := pg_temp.submit(a, s ->> 'session_id', v);
  perform pg_temp.chk('time-outs are mistakes (3 = out of hearts), 0 xp',
    (r::jsonb ->> 'mistakes') || ' ' || (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'xp_awarded') || ' ' || (r::jsonb ->> 'variant'), '3 false 0 mixed:hard');
  s := pg_temp.start(a, 'guess_sign', 'letters');
  perform pg_temp.age(s ->> 'session_id', 30);
  perform pg_temp.chk('old rounds cannot send time-outs', pg_temp.submit(a, s ->> 'session_id', '[{"q":0,"result":"timeout"}]'), 'ERR 22023 choice_not_offered');
  s := pg_temp.start2(a, 'guess_sign', 'mixed', 'easy', null);
  perform pg_temp.age(s ->> 'session_id', 60);
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.choices(s, 10, 0));
  perform pg_temp.chk('mixed guess perfect: xp 15, variant mixed:easy', (r::jsonb ->> 'xp_awarded') || ' ' || (r::jsonb ->> 'variant'), '15 mixed:easy');
  s := pg_temp.start2(a, 'guess_sign', 'health', 'medium', null);
  perform pg_temp.chk('health-only deck works (4 signs, 4 options)', pg_temp.questions_valid(s, 4)::text || ' ' || (s ->> 'model_key'), 'true health_v1_handshape');

  -- Match the Signs.
  s := pg_temp.start2(a, 'match_signs', 'mixed', 'hard', null);
  perform pg_temp.chk('match hard: 5 distinct pairs, 30 s', jsonb_array_length(s -> 'questions') || ' ' || (s ->> 'round_seconds') || ' ' ||
    (select count(distinct q ->> 'target') from jsonb_array_elements(s -> 'questions') q), '5 30 5');
  perform pg_temp.chk('match: no look-alike signs together',
    (select count(*)::text from jsonb_array_elements(s -> 'questions') x(q), jsonb_array_elements(s -> 'questions') y(q)
      where public.game_confusable(x.q ->> 'target', y.q ->> 'target')), '0');
  perform pg_temp.age(s ->> 'session_id', 10);
  perform pg_temp.chk('match: unfinished before the timer = refused', pg_temp.submit(a, s ->> 'session_id', pg_temp.pairings(s, 2)), 'ERR 22023 round_incomplete');
  perform pg_temp.age(s ->> 'session_id', 31);
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.pairings(s, 2));
  perform pg_temp.chk('match time-out: not completed, 2 pairs = 2 xp, timed_out',
    (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'xp_awarded') || ' ' || (r::jsonb ->> 'timed_out') || ' ' || coalesce(r::jsonb ->> 'best_score', 'null'), 'false 2 true null');
  s := pg_temp.start2(a, 'match_signs', 'mixed', 'easy', null, '{"pairs": 50, "round_seconds": 5}');
  perform pg_temp.chk('match settings clamped: 50 pairs -> 6, 5 s -> 20 s', jsonb_array_length(s -> 'questions') || ' ' || (s ->> 'round_seconds'), '6 20');
  perform pg_temp.age(s ->> 'session_id', 15);
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.pairings(s, 6));
  perform pg_temp.chk('match completed in time: xp 10', (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'xp_awarded'), 'true 10');
  s := pg_temp.start2(a, 'match_signs', 'mixed', 'easy', null, '{"round_seconds": 20}');
  perform pg_temp.age(s ->> 'session_id', 120);
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.pairings(s, 3));
  perform pg_temp.chk('match finished long after the timer = time-out', (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'xp_awarded'), 'false 3');

  -- Memory Game.
  s := pg_temp.start2(a, 'memory', 'mixed', 'hard', null);
  perform pg_temp.chk('memory hard: 8 pairs / 16 cards / 45 s', jsonb_array_length(s -> 'questions') || ' ' || jsonb_array_length(s -> 'cards') || ' ' || (s ->> 'round_seconds'), '8 16 45');
  perform pg_temp.chk('memory: each label has one sign card and one meaning card',
    (select bool_and(n = 2 and signs = 1)::text from (select c ->> 'label' l, count(*) n, count(*) filter (where (c ->> 'sign')::boolean) signs
       from jsonb_array_elements(s -> 'cards') c group by 1) t), 'true');
  perform pg_temp.chk('memory hard: Letters weighted (at least 3 of 8)',
    ((select count(*) from jsonb_array_elements(s -> 'questions') q where q ->> 'category' = 'letters') >= 3)::text, 'true');
  perform pg_temp.age(s ->> 'session_id', 40);
  r := pg_temp.submit(a, s ->> 'session_id', pg_temp.memory_moves(s));
  perform pg_temp.chk('memory perfect: 8 moves, completed', (r::jsonb ->> 'moves') || ' ' || (r::jsonb ->> 'completed'), '8 true');
  s := pg_temp.start2(a, 'memory', 'mixed', 'easy', null);
  perform pg_temp.chk('memory easy defaults: 3 pairs, 90 s', jsonb_array_length(s -> 'questions') || ' ' || (s ->> 'round_seconds'), '3 90');
  perform pg_temp.age(s ->> 'session_id', 91);
  r := pg_temp.submit(a, s ->> 'session_id', jsonb_build_array(pg_temp.memory_moves(s) -> 0));
  perform pg_temp.chk('memory time-out: 1 pair found = 1 xp, not completed', (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'xp_awarded'), 'false 1');

  -- Camera Challenge: per-question model, version, expected sign and confidence are checked on the server.
  s := pg_temp.start2(b, 'camera_challenge', 'mixed', 'medium', null);
  perform pg_temp.chk('camera mixed: 5 signs, 12 s, every question has its own model', jsonb_array_length(s -> 'questions') || ' ' || (s ->> 'question_seconds') || ' ' || pg_temp.questions_valid(s, 0), '5 12 true');
  v := pg_temp.recognized(s, 5);
  v := jsonb_set(v, '{1,model_key}', to_jsonb(case when s -> 'questions' -> 1 ->> 'model_key' = 'alphabet_v2_combined' then 'numbers_v2_handcount' else 'alphabet_v2_combined' end));
  v := jsonb_set(v, '{2,label}', to_jsonb(case when s -> 'questions' -> 2 ->> 'target' = '3' then '4' else '3' end));
  v := jsonb_set(v, '{3,model_version}', '"9.9.9"') - 4;
  perform pg_temp.age(s ->> 'session_id', 30);
  r := pg_temp.submit(b, s ->> 'session_id', v);
  perform pg_temp.chk('camera: wrong model / wrong sign / wrong version are mistakes -> out of hearts',
    (r::jsonb ->> 'correct') || ' ' || (r::jsonb ->> 'mistakes') || ' ' || (r::jsonb ->> 'completed'), '1 3 false');
  s := pg_temp.start2(b, 'camera_challenge', 'mixed', 'easy', null);
  v := pg_temp.recognized(s, 5);
  v := jsonb_set(v, '{0,confidence}', '0.5');
  perform pg_temp.age(s ->> 'session_id', 2);
  perform pg_temp.chk('camera: 4 recognitions in 2 s = too fast', pg_temp.submit(b, s ->> 'session_id', v), 'ERR P0001 too_fast');
  perform pg_temp.age(s ->> 'session_id', 30);
  r := pg_temp.submit(b, s ->> 'session_id', v);
  perform pg_temp.chk('camera: low confidence = mistake, 4 correct, xp 8', (r::jsonb ->> 'correct') || ' ' || (r::jsonb ->> 'xp_awarded') || ' ' || (r::jsonb ->> 'variant'), '4 8 mixed:easy');

  -- Speed Challenge: two modes, configurable round, no difficulty.
  s := pg_temp.start2(b, 'speed_challenge', 'mixed', 'hard', 'watch_and_guess', '{"round_seconds": 30}');
  perform pg_temp.chk('speed watch: difficulty ignored, 30 s, options valid',
    coalesce(s ->> 'difficulty', 'null') || ' ' || (s ->> 'round_seconds') || ' ' || pg_temp.questions_valid(s, 4), 'null 30 true');
  perform pg_temp.chk('speed watch: categories balanced (each about a third)',
    (select bool_and(n between jsonb_array_length(s -> 'questions') / 3 - 2 and jsonb_array_length(s -> 'questions') / 3 + 2)::text
       from (select count(*) n from jsonb_array_elements(s -> 'questions') q group by q ->> 'category') t), 'true');
  perform pg_temp.chk('speed watch: no sign twice in a row', pg_temp.repeats(s)::text, '0');
  perform pg_temp.age(s ->> 'session_id', 20);
  perform pg_temp.chk('speed watch: must last the configured 30 s', pg_temp.submit(b, s ->> 'session_id', pg_temp.choices(s, 10, 0)), 'ERR P0001 round_not_finished');
  perform pg_temp.age(s ->> 'session_id', 31);
  perform pg_temp.chk('speed watch: 100 answers in 30 s = too fast', pg_temp.submit(b, s ->> 'session_id', pg_temp.choices(s, 100, 0)), 'ERR P0001 too_fast');
  r := pg_temp.submit(b, s ->> 'session_id', pg_temp.choices(s, 20, 2));
  perform pg_temp.chk('speed watch: 18 correct, variant mixed:watch_and_guess:30',
    (r::jsonb ->> 'score') || ' ' || (r::jsonb ->> 'variant'), '18 mixed:watch_and_guess:30');
  perform pg_temp.chk('Quick Hands awarded for 18 in a 30 s round', (select count(*)::text from public.user_badges ub join public.badges bd on bd.id = ub.badge_id
    where ub.user_id = b and bd.code = 'speed_15'), '1');

  c := pg_temp.new_user('mx_c_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'mxtestc' || substr(md5(random()::text), 1, 6));
  s := pg_temp.start2(c, 'speed_challenge', 'mixed', null, 'see_and_sign', '{"round_seconds": 90}');
  perform pg_temp.chk('see and sign: 90 s, model per question', (s ->> 'round_seconds') || ' ' || pg_temp.questions_valid(s, 0), '90 true');
  perform pg_temp.age(s ->> 'session_id', 95);
  perform pg_temp.chk('see and sign: more signs than seconds = too fast', pg_temp.submit(c, s ->> 'session_id', pg_temp.recognized(s, 93)), 'ERR P0001 too_fast');
  v := pg_temp.recognized(s, 17) || jsonb_build_array(jsonb_build_object('q', 17, 'result', 'skipped'));
  r := pg_temp.submit(c, s ->> 'session_id', v);
  perform pg_temp.chk('see and sign: 17 signs, skip is not a point, variant mixed:see_and_sign:90',
    (r::jsonb ->> 'score') || ' ' || (r::jsonb ->> 'completed') || ' ' || (r::jsonb ->> 'variant'), '17 true mixed:see_and_sign:90');
  perform pg_temp.chk('Quick Hands NOT awarded for a 90 s round', (select count(*)::text from public.user_badges ub join public.badges bd on bd.id = ub.badge_id
    where ub.user_id = c and bd.code = 'speed_15'), '0');
  perform pg_temp.chk('speed_best metric ignores rounds over 60 s', public.achievement_metric(c, '{"metric":"speed_best"}')::text, '0');

  -- Daily cap and permissions.
  perform pg_temp.chk('daily cap per game still 60', (select (sum(xp_awarded) <= 60)::text from public.game_sessions where user_id = a and game = 'guess_sign'), 'true');
  perform pg_temp.chk('learner cannot call round helpers', pg_temp.q(a, 'select public.game_round_targets(''mixed'', 3, false, false)::text'), 'ERR 42501%');
  perform pg_temp.chk('learner cannot write sessions', pg_temp.q(a, 'update public.game_sessions set score = 999 returning 1'), 'ERR 42501%');
  begin
    insert into public.game_sessions (user_id, game, deck, model_key, questions) values (a, 'guess_sign', 'mixed', 'numbers_v2_handcount', '[]');
    perform pg_temp.chk('mixed round with a single model refused', 'inserted', 'ERR');
  exception when check_violation then perform pg_temp.chk('mixed round with a single model refused', 'ERR', 'ERR');
  end;
  begin
    insert into public.game_sessions (user_id, game, deck, model_key, questions) values (a, 'guess_sign', 'letters', null, '[]');
    perform pg_temp.chk('single-deck round without a model refused', 'inserted', 'ERR');
  exception when check_violation then perform pg_temp.chk('single-deck round without a model refused', 'ERR', 'ERR');
  end;
  begin
    insert into public.game_sessions (user_id, game, deck, model_key, questions, mode) values (a, 'guess_sign', 'letters', 'alphabet_v2_combined', '[]', 'see_and_sign');
    perform pg_temp.chk('mode on a non-speed round refused', 'inserted', 'ERR');
  exception when check_violation then perform pg_temp.chk('mode on a non-speed round refused', 'ERR', 'ERR');
  end;
  perform pg_temp.chk('Missing Letter functions untouched', (select count(*)::text from pg_proc where proname = 'submit_game_level'), '1');
end $$;

do $$
declare v text; f int;
begin
  select string_agg(line, E'\n' order by n), count(*) filter (where not ok) into v, f from t_report;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', v, (select count(*) from t_report), f, case when f = 0 then ' -- ALL PASSED' else '' end;
end $$;
