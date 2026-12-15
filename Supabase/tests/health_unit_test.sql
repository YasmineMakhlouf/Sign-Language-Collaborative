-- Rolled-back test of migrations health_unit + health_one_lesson (Health unit: ONE learning lesson "Health Signs" + final quiz).
-- SAFE TO RUN: temporary users only; ends with 'TEST REPORT' (everything is rolled back).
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
create or replace function pg_temp.lesson(n int) returns uuid language sql as $$ select md5('sawtak-health:lesson:' || n)::uuid $$;
-- Answers for every graded exercise of a lesson: camera = recognized with the given model / version / confidence,
-- choices = the correct option (or a wrong one for the first p_wrong_choices), matching = complete and correct.
create or replace function pg_temp.answers(p_lesson uuid, p_model text, p_version text, p_conf numeric, p_wrong_cameras int, p_wrong_choices int)
returns jsonb language plpgsql as $$
declare e record; out jsonb := '[]'; cam int := 0; ch int := 0; v jsonb;
begin
  for e in select * from public.exercises where lesson_id = p_lesson order by sort_order loop
    if e.recognition_model_key is not null then
      cam := cam + 1;
      v := case when cam <= p_wrong_cameras then jsonb_build_object('exercise_id', e.id, 'result', 'skipped')
                else jsonb_build_object('exercise_id', e.id, 'result', 'recognized', 'model_key', p_model, 'model_version', p_version,
                                        'label', e.expected_label, 'confidence', p_conf) end;
    elsif e.type = 'matching' then
      select jsonb_build_object('exercise_id', e.id, 'attempts', '[]'::jsonb,
                                'final', jsonb_agg(jsonb_build_object('option_id', o.id, 'sign', o.match_key))) into v
        from public.exercise_options o where o.exercise_id = e.id;
    else
      ch := ch + 1;
      select jsonb_build_object('exercise_id', e.id, 'option_id', o.id) into v from public.exercise_options o
       where o.exercise_id = e.id and o.is_correct = (ch > p_wrong_choices) order by o.sort_order limit 1;
    end if;
    out := out || jsonb_build_array(v);
  end loop;
  return out;
end $$;
create or replace function pg_temp.submit(p_user uuid, p_lesson uuid, p_answers jsonb) returns jsonb language plpgsql as $$
declare r text;
begin
  update public.lesson_sessions set started_at = now() - interval '1 minute' where user_id = p_user; -- rate limit (same transaction)
  r := pg_temp.q(p_user, format('select public.submit_lesson(%L, %L::jsonb)::text', p_lesson, p_answers));
  if r like 'ERR%' then return jsonb_build_object('error', r); end if;
  return r::jsonb;
end $$;
create or replace function pg_temp.complete_letters(p_user uuid) returns void language sql as $$
  insert into public.user_progress (user_id, lesson_id, status, best_score, attempts_count, first_completed_at, last_played_at)
  select p_user, l.id, 'completed', 100, 1, now(), now() from public.lessons l join public.units u on u.id = l.unit_id
   where u.sort_order in (1, 2) and l.is_published
  on conflict (user_id, lesson_id) do nothing $$;

do $$
declare a uuid; b uuid; c uuid; r jsonb; x text;
begin
  a := pg_temp.new_user('hu_a_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'hutesta' || substr(md5(random()::text), 1, 6));
  b := pg_temp.new_user('hu_b_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'hutestb' || substr(md5(random()::text), 1, 6));
  c := pg_temp.new_user('hu_c_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'hutestc' || substr(md5(random()::text), 1, 6));

  -- Content: ONE learning lesson + ONE final quiz (migration health_one_lesson)
  perform pg_temp.chk('Health is unit 3 and published', (select sort_order || ' ' || is_published from public.units where title = 'Health'), '3 true');
  perform pg_temp.chk('model registered (classes = model order)', (select version || ' ' || is_active || ' ' || classes::text from public.recognition_models where key = 'health_v1_handshape'),
                      '1.0.0 true {Cough,Fever,Oxygen,Pain}');
  perform pg_temp.chk('published Health lessons: Health Signs (learn), Health Final Quiz (quiz)',
                      (select string_agg(title || ':' || lesson_type, ' | ' order by sort_order) from public.lessons
                        where unit_id = md5('sawtak-health:unit')::uuid and is_published), 'Health Signs:learn | Health Final Quiz:quiz');
  perform pg_temp.chk('learning lesson: no hearts, no passing score, 10 XP', (select max_mistakes || '/' || passing_score || '/' || xp_reward from public.lessons where id = pg_temp.lesson(1)), '0/0.00/10');
  perform pg_temp.chk('Health Signs teaches the 4 signs in order', (select string_agg(expected_label, ',' order by sort_order) from public.exercises
                      where lesson_id = pg_temp.lesson(1) and type = 'guided_sign' and recognition_model_key = 'health_v1_handshape'), 'Cough,Fever,Oxygen,Pain');
  perform pg_temp.chk('old Level 2 kept, unpublished, empty', (select is_published || ' ' || (select count(*) from public.exercises where lesson_id = pg_temp.lesson(2))
                      from public.lessons where id = pg_temp.lesson(2)), 'false 0');
  perform pg_temp.chk('final quiz: 3 hearts, pass 70, 10 XP, 10 questions', (select max_mistakes || '/' || passing_score || '/' || xp_reward || '/' ||
                      (select count(*) from public.exercises where lesson_id = pg_temp.lesson(3)) from public.lessons where id = pg_temp.lesson(3)), '3/70.00/10/10');
  perform pg_temp.chk('every Health sign is signed in the quiz', (select string_agg(expected_label, ',' order by expected_label) from public.exercises
                      where lesson_id = pg_temp.lesson(3) and recognition_model_key = 'health_v1_handshape'), 'Cough,Fever,Oxygen,Pain');
  perform pg_temp.chk('no Health exercise uses another model', (select count(*)::text from public.exercises e join public.lessons l on l.id = e.lesson_id
                      where l.unit_id = md5('sawtak-health:unit')::uuid and e.recognition_model_key is distinct from 'health_v1_handshape'
                        and e.type in ('guided_sign', 'sign_practice')), '0');
  perform pg_temp.chk('no duplicate Health exercises', (select (count(*) = count(distinct (lesson_id, sort_order)))::text from public.exercises e
                      where e.lesson_id in (pg_temp.lesson(1), pg_temp.lesson(3))), 'true');
  perform pg_temp.chk('learners see the 4 lesson signs', pg_temp.q(a, format('select count(*)::text from public.exercises where lesson_id = %L', pg_temp.lesson(1))), '4');
  x := pg_temp.q(a, format('update public.lessons set xp_reward = 999 where id = %L returning 1', pg_temp.lesson(1)));
  perform pg_temp.chk('learners cannot change lessons', (select xp_reward::text from public.lessons where id = pg_temp.lesson(1)), '10');

  -- Unlocking: Health Signs after the Letters Final Quiz; the quiz after Health Signs; the retired level is gone
  r := pg_temp.submit(a, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'health_v1_handshape', '1.0.0', 0.85, 0, 0));
  perform pg_temp.chk('Health Signs locked before Letters is finished', r ->> 'error', 'ERR 42501 lesson_locked%');
  perform pg_temp.complete_letters(a);
  r := pg_temp.submit(a, pg_temp.lesson(3), pg_temp.answers(pg_temp.lesson(3), 'health_v1_handshape', '1.0.0', 0.9, 0, 0));
  perform pg_temp.chk('quiz locked before Health Signs', r ->> 'error', 'ERR 42501 lesson_locked%');
  r := pg_temp.submit(a, pg_temp.lesson(2), '[]'::jsonb);
  perform pg_temp.chk('retired Level 2 cannot be submitted', r ->> 'error', 'ERR P0002 lesson_not_available%');

  -- Recognition validation on the learning lesson (camera results recorded, finishing completes it - like Numbers / Letters)
  r := pg_temp.submit(a, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'alphabet_v2_combined', '1.0.0', 0.9, 0, 0));
  perform pg_temp.chk('Health Signs with alphabet-model results: 0/4 correct, completed, +10 XP, streak 1',
                      (r ->> 'correct_answers') || '/' || (r ->> 'graded_exercises') || ' ' || (r ->> 'status') || ' ' || (r ->> 'xp_awarded') || ' ' || (r ->> 'current_streak'),
                      '0/4 completed 10 1');
  perform pg_temp.chk('...attempts stored as incorrect', (select count(*)::text from public.exercise_attempts ea join public.lesson_sessions s on s.id = ea.session_id
                      where s.user_id = a and s.lesson_id = pg_temp.lesson(1) and not ea.is_correct), '4');
  perform pg_temp.chk('health_explorer awarded once', (select count(*)::text from public.user_badges ub join public.badges bd on bd.id = ub.badge_id
                      where ub.user_id = a and bd.code = 'health_explorer'), '1');
  r := pg_temp.submit(a, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'numbers_v2_handcount', '1.0.0', 0.9, 0, 0));
  perform pg_temp.chk('numbers-model results: wrong', r ->> 'correct_answers', '0');
  r := pg_temp.submit(a, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'health_v1_handshape', '0.9.0', 0.9, 0, 0));
  perform pg_temp.chk('wrong model version: wrong', r ->> 'correct_answers', '0');
  r := pg_temp.submit(a, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'health_v1_handshape', '1.0.0', 0.5, 0, 0));
  perform pg_temp.chk('confidence below 0.6: wrong', r ->> 'correct_answers', '0');
  r := pg_temp.submit(a, pg_temp.lesson(1), (select jsonb_agg(jsonb_build_object('exercise_id', e.id, 'result', 'recognized', 'model_key', 'health_v1_handshape',
                      'model_version', '1.0.0', 'label', 'Pain', 'confidence', 0.9)) from public.exercises e where e.lesson_id = pg_temp.lesson(1)));
  perform pg_temp.chk('every sign answered as Pain: only the Pain one right', r ->> 'correct_answers', '1');
  r := pg_temp.submit(a, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'health_v1_handshape', '1.0.0', 0.76, 0, 0));
  perform pg_temp.chk('Health results: 4 correct, no second XP', (r ->> 'status') || ' ' || (r ->> 'correct_answers') || ' ' || (r ->> 'xp_awarded'), 'completed 4 0');
  perform pg_temp.chk('...lesson XP row exists once', (select count(*)::text from public.xp_transactions where user_id = a and source_type = 'lesson'
                      and source_id = pg_temp.lesson(1)), '1');
  perform pg_temp.chk('...badge still once', (select count(*)::text from public.user_badges ub join public.badges bd on bd.id = ub.badge_id
                      where ub.user_id = a and bd.code = 'health_explorer'), '1');

  -- Final quiz: hearts and passing (10 questions, 3 hearts, pass 70 %)
  r := pg_temp.submit(a, pg_temp.lesson(3), pg_temp.answers(pg_temp.lesson(3), 'health_v1_handshape', '1.0.0', 0.9, 2, 1));
  perform pg_temp.chk('quiz with 3 mistakes: failed (all hearts lost), no XP', (r ->> 'status') || ' ' || (r ->> 'mistakes') || ' ' || (r ->> 'xp_awarded'), 'failed 3 0');
  perform pg_temp.chk('...progress not completed', (select status from public.user_progress where user_id = a and lesson_id = pg_temp.lesson(3)), 'in_progress');
  perform pg_temp.chk('...no health_master', (select count(*)::text from public.user_badges ub join public.badges bd on bd.id = ub.badge_id
                      where ub.user_id = a and bd.code = 'health_master'), '0');
  r := pg_temp.submit(a, pg_temp.lesson(3), pg_temp.answers(pg_temp.lesson(3), 'alphabet_v2_combined', '1.0.0', 0.9, 0, 0));
  perform pg_temp.chk('quiz camera answers from the alphabet model: 4 mistakes rejected', r ->> 'error', 'ERR 22023 too_many_mistakes%');
  r := pg_temp.submit(a, pg_temp.lesson(3), pg_temp.answers(pg_temp.lesson(3), 'health_v1_handshape', '1.0.0', 0.9, 1, 1));
  perform pg_temp.chk('quiz with 2 mistakes: passed 80 %, 10 XP', (r ->> 'status') || ' ' || (r ->> 'score') || ' ' || (r ->> 'xp_awarded'), 'completed 80.00 10');
  perform pg_temp.chk('health_master awarded', (select count(*)::text from public.user_badges ub join public.badges bd on bd.id = ub.badge_id
                      where ub.user_id = a and bd.code = 'health_master'), '1');
  r := pg_temp.submit(a, pg_temp.lesson(3), pg_temp.answers(pg_temp.lesson(3), 'health_v1_handshape', '1.0.0', 0.9, 0, 0));
  perform pg_temp.chk('perfect retry: best score 100, no second XP', (r ->> 'best_score') || ' ' || (r ->> 'xp_awarded'), '100.00 0');
  perform pg_temp.chk('...quiz XP once', (select count(*)::text from public.xp_transactions where user_id = a and source_type = 'lesson' and source_id = pg_temp.lesson(3)), '1');
  perform pg_temp.chk('...badge once', (select count(*)::text from public.user_badges ub join public.badges bd on bd.id = ub.badge_id
                      where ub.user_id = a and bd.code = 'health_master'), '1');
  perform pg_temp.chk('Health lesson XP = 20 (lesson + quiz)', (select sum(amount)::text from public.xp_transactions where user_id = a and source_type = 'lesson'
                      and source_id in (pg_temp.lesson(1), pg_temp.lesson(2), pg_temp.lesson(3))), '20');
  perform pg_temp.chk('get_my_stats total = all XP rows', pg_temp.q(a, 'select (public.get_my_stats() ->> ''total_xp'')'),
                      (select sum(amount)::text from public.xp_transactions where user_id = a));
  perform pg_temp.chk('streak counted today', pg_temp.q(a, 'select (public.get_my_stats() ->> ''current_streak'')'), '1');
  perform pg_temp.chk('both Health lessons completed', (select count(*)::text from public.user_progress where user_id = a and status = 'completed'
                      and lesson_id in (pg_temp.lesson(1), pg_temp.lesson(3))), '2');

  -- Another learner: skipped camera signs in the learning lesson still complete it (like Numbers / Letters)
  perform pg_temp.complete_letters(b);
  r := pg_temp.submit(b, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'health_v1_handshape', '1.0.0', 0.9, 4, 0));
  perform pg_temp.chk('Health Signs with every sign skipped: completed (not graded)', (r ->> 'status') || ' ' || (r ->> 'xp_awarded'), 'completed 10');
  perform pg_temp.chk('no progress for an untouched learner', (select count(*)::text from public.user_progress where user_id = c), '0');

  -- Numbers / Letters unchanged
  perform pg_temp.chk('Numbers: 3 published lessons', (select count(*)::text from public.lessons l join public.units u on u.id = l.unit_id where u.sort_order = 1 and l.is_published), '3');
  perform pg_temp.chk('Letters: 7 published lessons', (select count(*)::text from public.lessons l join public.units u on u.id = l.unit_id where u.sort_order = 2 and l.is_published), '7');

  select string_agg(line, E'\n' order by n) || E'\n' || count(*) filter (where ok) || '/' || count(*) || ' passed' into x from t_report;
  raise exception 'TEST REPORT%', E'\n' || x;
end $$;
