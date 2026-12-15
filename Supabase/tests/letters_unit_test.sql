-- Rolled-back test of migrations 20261113194923_letters_unit + 20261113202927_learning_levels_not_graded +
-- 20261113214234_letters_learning_like_numbers through the real submit_lesson (Levels 1-6 = learning levels shaped exactly
-- like Numbers Levels 1-2, Level 7 = graded final quiz).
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
create or replace function pg_temp.lesson(n int) returns uuid language sql as $$ select md5('sawtak-letters:lesson:' || n)::uuid $$;

-- Answers for every graded exercise of a lesson, as the app sends them. p_mode changes ONE kind of answer:
--   correct | numbers_model (1st camera answer claims the Numbers model) | wrong_label (1st camera: another letter)
--   low_conf (1st camera: confidence 0.5) | skip3 (first 3 camera answers skipped) | with_learn (adds a learn card)
create or replace function pg_temp.answers(p_lesson uuid, p_mode text) returns jsonb language plpgsql as $$
declare a jsonb := '[]'::jsonb; e record; cam int := 0; item jsonb;
begin
  for e in select x.* from public.exercises x where x.lesson_id = p_lesson order by x.sort_order loop
    if e.recognition_model_key is not null then
      cam := cam + 1;
      item := jsonb_build_object('exercise_id', e.id, 'result', 'recognized', 'model_key', e.recognition_model_key,
                                 'model_version', '1.0.0', 'label', e.expected_label, 'confidence', 0.85);
      if cam = 1 and p_mode = 'numbers_model' then item := item || '{"model_key":"numbers_v2_handcount"}'; end if;
      if cam = 1 and p_mode = 'wrong_label' then item := item || jsonb_build_object('label', case when e.expected_label = 'bb' then 'taa' else 'bb' end); end if;
      if cam = 1 and p_mode = 'low_conf' then item := item || '{"confidence":0.5}'; end if;
      if cam <= 3 and p_mode = 'skip3' then item := jsonb_build_object('exercise_id', e.id, 'result', 'skipped'); end if;
    elsif e.type = 'matching' then
      item := jsonb_build_object('exercise_id', e.id,
        'attempts', (select jsonb_agg(jsonb_build_object('option_id', o.id, 'sign', o.match_key)) from public.exercise_options o where o.exercise_id = e.id),
        'final', (select jsonb_agg(jsonb_build_object('option_id', o.id, 'sign', o.match_key)) from public.exercise_options o where o.exercise_id = e.id));
    elsif exists (select 1 from public.exercise_options o where o.exercise_id = e.id) then
      item := jsonb_build_object('exercise_id', e.id, 'option_id', (select o.id from public.exercise_options o where o.exercise_id = e.id and o.is_correct));
    elsif p_mode = 'with_learn' then
      item := jsonb_build_object('exercise_id', e.id, 'option_id', null);
    else
      continue; -- learn card: not graded, never sent
    end if;
    a := a || item;
  end loop;
  return a;
end $$;
create or replace function pg_temp.submit(p_user uuid, p_lesson uuid, p_answers jsonb) returns text language plpgsql as $$
begin
  -- Each call is a fresh attempt: move this user's earlier sessions out of the 10-second rate-limit window.
  update public.lesson_sessions set started_at = started_at - interval '1 minute' where user_id = p_user;
  return pg_temp.q(p_user, format('select public.submit_lesson(%L, %L::jsonb)::text', p_lesson, p_answers));
end $$;
create or replace function pg_temp.f(t text, k text) returns text language sql as $$
  select case when t like 'ERR%' then t else (t::jsonb)->>k end $$;
create or replace function pg_temp.prereq(p_user uuid) returns void language sql as $$
  -- Setup only: the user has finished the Numbers unit (so Letters Level 1 is the next lesson).
  insert into public.user_progress (user_id, lesson_id, status, best_score, attempts_count, first_completed_at, last_played_at)
  select p_user, l.id, 'completed', 100, 1, now(), now() from public.lessons l join public.units u on u.id = l.unit_id
   where u.title = 'Numbers' and l.is_published
  on conflict (user_id, lesson_id) do nothing;
$$;

do $$
declare
  a uuid; b uuid; c uuid; d uuid;
  r text; report text;
  numbers_before text;
  n int;
begin
  numbers_before := (select string_agg(l.id || ':' || l.sort_order || ':' || (select count(*) from public.exercises e where e.lesson_id = l.id), ',' order by l.sort_order)
                       from public.lessons l join public.units u on u.id = l.unit_id where u.title = 'Numbers');

  -- ================= Content =================
  perform pg_temp.chk('Letters unit published as Unit 2', (select title || ':' || sort_order || ':' || is_published from public.units where id = md5('sawtak-letters:unit')::uuid), 'Letters:2:true');
  perform pg_temp.chk('7 published lessons in order', (select string_agg(sort_order || lesson_type, ',' order by sort_order) from public.lessons where unit_id = md5('sawtak-letters:unit')::uuid and is_published),
    '1learn,2learn,3learn,4learn,5learn,6learn,7quiz');
  perform pg_temp.chk('Levels 1-6: no hearts, no passing score', (select count(*)::text from public.lessons where unit_id = md5('sawtak-letters:unit')::uuid and lesson_type = 'learn' and max_mistakes = 0 and passing_score = 0), '6');
  perform pg_temp.chk('Final quiz: 3 hearts, pass 70', (select max_mistakes || ':' || passing_score from public.lessons where id = pg_temp.lesson(7) and lesson_type = 'quiz'), '3:70.00');
  perform pg_temp.chk('Numbers quiz: 3 hearts, pass 70', (select max_mistakes || ':' || passing_score from public.lessons l join public.units u on u.id = l.unit_id where u.title = 'Numbers' and l.lesson_type = 'quiz' and l.is_published), '3:70.00');
  perform pg_temp.chk('Numbers Levels 1-2: no hearts, no passing score', (select count(*)::text from public.lessons l join public.units u on u.id = l.unit_id where u.title = 'Numbers' and l.lesson_type = 'learn' and l.max_mistakes = 0 and l.passing_score = 0), '2');
  begin
    update public.lessons set max_mistakes = 3 where id = pg_temp.lesson(1);
    perform pg_temp.chk('constraint: a learning level cannot get hearts', 'updated', 'ERR%');
  exception when check_violation then
    perform pg_temp.chk('constraint: a learning level cannot get hearts', 'ERR check_violation', 'ERR%');
  end;
  perform pg_temp.chk('graded questions per lesson', (select string_agg(g.cnt::text, ',' order by l.sort_order) from public.lessons l
      cross join lateral (select count(*) cnt from public.exercises e where e.lesson_id = l.id and (e.recognition_model_key is not null
        or exists (select 1 from public.exercise_options o where o.exercise_id = e.id))) g
      where l.unit_id = md5('sawtak-letters:unit')::uuid), '5,5,5,5,5,6,20,61');
  perform pg_temp.chk('31 letter signs', (select count(*)::text from public.signs where label in
    ('aleff','bb','taa','thaa','jeem','haa','khaa','dal','thal','ra','zay','seen','sheen','saad','dhad','ta','dha','ain','ghain','fa',
     'gaaf','kaaf','laam','meem','nun','ha','waw','ya','la','al','toot')), '31');
  perform pg_temp.chk('learning levels = one guided sign per letter, like Numbers (alphabet model, own label)',
    (select count(distinct s.label)::text from public.exercises e join public.signs s on s.id = e.sign_id
      where e.lesson_id in (select pg_temp.lesson(i) from generate_series(1, 6) i) and e.type = 'guided_sign'
        and e.recognition_model_key = 'alphabet_v2_combined' and e.expected_label = s.label
        and e.prompt = 'Watch the sign for ' || s.description || ', then repeat it.'), '31');
  perform pg_temp.chk('learning levels contain nothing but guided signs',
    (select count(*)::text from public.exercises e where e.lesson_id in (select pg_temp.lesson(i) from generate_series(1, 6) i) and e.type <> 'guided_sign'), '0');
  perform pg_temp.chk('moved practice questions kept in the unpublished bank',
    (select is_published || ':' || (select count(*) from public.exercises where lesson_id = l.id) from public.lessons l where l.id = md5('sawtak-letters:lesson:bank')::uuid), 'false:61');
  perform pg_temp.chk('Letters camera questions use only the alphabet model',
    (select string_agg(distinct recognition_model_key, ',') from public.exercises e join public.lessons l on l.id = e.lesson_id
      where l.unit_id = md5('sawtak-letters:unit')::uuid and recognition_model_key is not null), 'alphabet_v2_combined');
  perform pg_temp.chk('camera expected label = the exercise''s sign and a model class',
    (select count(*)::text from public.exercises e join public.lessons l on l.id = e.lesson_id join public.signs s on s.id = e.sign_id
      where l.unit_id = md5('sawtak-letters:unit')::uuid and e.recognition_model_key is not null
        and (e.expected_label <> s.label or not (e.expected_label = any ((select classes from public.recognition_models where key = 'alphabet_v2_combined')::text[])))), '0');
  perform pg_temp.chk('every choice question has exactly one correct option',
    (select count(*)::text from public.exercises e join public.lessons l on l.id = e.lesson_id where l.unit_id = md5('sawtak-letters:unit')::uuid
       and e.type in ('identification', 'multiple_choice') and (select count(*) from public.exercise_options o where o.exercise_id = e.id and o.is_correct) <> 1), '0');
  perform pg_temp.chk('identification: correct option is the Arabic of Sima''s sign',
    (select count(*)::text from public.exercises e join public.lessons l on l.id = e.lesson_id join public.signs s on s.id = e.sign_id
       join public.exercise_options o on o.exercise_id = e.id and o.is_correct
      where l.unit_id = md5('sawtak-letters:unit')::uuid and e.type = 'identification' and o.option_text <> s.description), '0');
  perform pg_temp.chk('multiple choice: correct tile is the asked sign',
    (select count(*)::text from public.exercises e join public.lessons l on l.id = e.lesson_id join public.signs s on s.id = e.sign_id
       join public.exercise_options o on o.exercise_id = e.id and o.is_correct
      where l.unit_id = md5('sawtak-letters:unit')::uuid and e.type = 'multiple_choice' and o.option_text <> s.label), '0');
  perform pg_temp.chk('matching: every option''s text is the Arabic of its match key',
    (select count(*)::text from public.exercise_options o join public.exercises e on e.id = o.exercise_id join public.lessons l on l.id = e.lesson_id
       left join public.signs s on s.label = o.match_key
      where l.unit_id = md5('sawtak-letters:unit')::uuid and e.type = 'matching' and (s.id is null or o.option_text <> s.description)), '0');
  perform pg_temp.chk('d and dh (identical clips) never in the same visual question',
    (select count(*)::text from public.exercises e join public.lessons l on l.id = e.lesson_id
      where l.unit_id = md5('sawtak-letters:unit')::uuid and e.type in ('identification', 'multiple_choice', 'matching')
        and (select count(distinct x.k) from (select coalesce(o.match_key, case o.option_text when 'د' then 'dal' when 'ذ' then 'thal' else o.option_text end) k
                                     from public.exercise_options o where o.exercise_id = e.id
                                   union all select s.label from public.signs s where s.id = e.sign_id) x where x.k in ('dal', 'thal')) > 1), '0');
  perform pg_temp.chk('final quiz covers all 31 letters',
    (select count(distinct k)::text from (
       select expected_label k from public.exercises where lesson_id = pg_temp.lesson(7) and expected_label is not null
       union select s.label from public.exercises e join public.signs s on s.id = e.sign_id where e.lesson_id = pg_temp.lesson(7)
       union select o.match_key from public.exercise_options o join public.exercises e on e.id = o.exercise_id where e.lesson_id = pg_temp.lesson(7) and o.match_key is not null) x), '31');
  perform pg_temp.chk('achievements Letter Explorer + Alphabet Master', (select string_agg(code || ':' || (criteria->>'lesson_id'), ',' order by sort_order) from public.badges where code in ('letter_explorer', 'alphabet_master')),
    'letter_explorer:' || pg_temp.lesson(1) || ',alphabet_master:' || pg_temp.lesson(7));

  -- ================= Unlock order =================
  a := pg_temp.new_user('lt_a@example.invalid', 'LtAlpha');
  b := pg_temp.new_user('lt_b@example.invalid', 'LtBravo');
  c := pg_temp.new_user('lt_c@example.invalid', 'LtCharlie');
  d := pg_temp.new_user('lt_d@example.invalid', 'LtDelta');
  r := pg_temp.submit(a, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'correct'));
  perform pg_temp.chk('Letters Level 1 locked until the Numbers quiz is done', r, 'ERR 42501 lesson_locked%');
  perform pg_temp.prereq(a); perform pg_temp.prereq(b); perform pg_temp.prereq(c); perform pg_temp.prereq(d);
  r := pg_temp.submit(d, pg_temp.lesson(2), pg_temp.answers(pg_temp.lesson(2), 'correct'));
  perform pg_temp.chk('Level 2 locked until Level 1 is completed', r, 'ERR 42501 lesson_locked%');

  -- ================= Grading and XP =================
  r := pg_temp.submit(a, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'correct'));
  perform pg_temp.chk('Level 1 all correct: completed, 100, +10 XP',
    pg_temp.f(r, 'status') || ':' || pg_temp.f(r, 'score') || ':' || pg_temp.f(r, 'xp_awarded') || ':' || pg_temp.f(r, 'graded_exercises'), 'completed:100.00:10:5');
  perform pg_temp.chk('Letter Explorer unlocked (+15 bonus XP once)',
    (select count(*) || ':' || coalesce(sum(x.amount), 0) from public.user_badges ub join public.badges bd on bd.id = ub.badge_id
       left join public.xp_transactions x on x.user_id = ub.user_id and x.source_type = 'achievement' and x.source_id = bd.id
      where ub.user_id = a and bd.code = 'letter_explorer'), '1:15');
  perform pg_temp.chk('recognized camera answers recorded', (select count(*)::text from public.exercise_attempts t join public.lesson_sessions s on s.id = t.session_id
      where s.user_id = a and s.lesson_id = pg_temp.lesson(1) and t.is_correct and t.answer_data->>'result' = 'recognized'), '5');
  r := pg_temp.submit(a, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'correct'));
  perform pg_temp.chk('replaying Level 1: no XP again', pg_temp.f(r, 'status') || ':' || pg_temp.f(r, 'xp_awarded'), 'completed:0');
  perform pg_temp.chk('lesson XP for Level 1 stored once', (select count(*)::text from public.xp_transactions where user_id = a and source_type = 'lesson' and source_id = pg_temp.lesson(1)), '1');

  r := pg_temp.submit(b, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'numbers_model'));
  perform pg_temp.chk('camera answer claiming the Numbers model is wrong', pg_temp.f(r, 'correct_answers') || ':' || pg_temp.f(r, 'mistakes'), '4:1');
  r := pg_temp.submit(c, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'wrong_label'));
  perform pg_temp.chk('camera answer with another letter is wrong', pg_temp.f(r, 'correct_answers') || ':' || pg_temp.f(r, 'mistakes'), '4:1');
  r := pg_temp.submit(c, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'low_conf'));
  perform pg_temp.chk('camera answer below 60% confidence is wrong', pg_temp.f(r, 'correct_answers') || ':' || pg_temp.f(r, 'mistakes'), '4:1');
  r := pg_temp.submit(d, pg_temp.lesson(1), pg_temp.answers(pg_temp.lesson(1), 'skip3'));
  perform pg_temp.chk('learning level: 3 camera skips cost nothing (completed, +10 XP)',
    pg_temp.f(r, 'status') || ':' || pg_temp.f(r, 'xp_awarded') || ':' || pg_temp.f(r, 'passed') || ':' || pg_temp.f(r, 'max_mistakes'), 'completed:10:true:0');
  perform pg_temp.chk('learning level completion saved, Level 2 unlocked', (select status from public.user_progress where user_id = d and lesson_id = pg_temp.lesson(1)), 'completed');
  r := pg_temp.submit(d, md5('sawtak-letters:lesson:bank')::uuid, pg_temp.answers(md5('sawtak-letters:lesson:bank')::uuid, 'correct'));
  perform pg_temp.chk('the unpublished practice bank cannot be played', r, 'ERR%lesson_not_available%');

  -- ================= The whole unit =================
  for n in 2..6 loop
    r := pg_temp.submit(a, pg_temp.lesson(n), pg_temp.answers(pg_temp.lesson(n), 'correct'));
    perform pg_temp.chk('Level ' || n || ' completed (+10 XP)', pg_temp.f(r, 'status') || ':' || pg_temp.f(r, 'xp_awarded'), 'completed:10');
  end loop;
  -- Final quiz: graded. Make b reach it (setup), then fail it with 3 skips.
  insert into public.user_progress (user_id, lesson_id, status, best_score, attempts_count, first_completed_at, last_played_at)
  select b, pg_temp.lesson(gs.i), 'completed', 100, 1, now(), now() from generate_series(1, 6) gs(i) on conflict (user_id, lesson_id) do nothing;
  r := pg_temp.submit(b, pg_temp.lesson(7), pg_temp.answers(pg_temp.lesson(7), 'skip3'));
  perform pg_temp.chk('Final quiz: 3 skips = 3 hearts lost: failed, no XP', pg_temp.f(r, 'status') || ':' || pg_temp.f(r, 'xp_awarded') || ':' || pg_temp.f(r, 'passed'), 'failed:0:false');
  perform pg_temp.chk('failed quiz is not completed', (select status from public.user_progress where user_id = b and lesson_id = pg_temp.lesson(7)), 'in_progress');
  r := pg_temp.submit(b, pg_temp.lesson(7), pg_temp.answers(pg_temp.lesson(7), 'wrong_label'));
  perform pg_temp.chk('Final quiz: 1 mistake of 20 = 95%, passed', pg_temp.f(r, 'status') || ':' || pg_temp.f(r, 'score'), 'completed:95.00');

  r := pg_temp.submit(a, pg_temp.lesson(7), pg_temp.answers(pg_temp.lesson(7), 'correct'));
  perform pg_temp.chk('Final Quiz passed (20/20, +10 XP)',
    pg_temp.f(r, 'status') || ':' || pg_temp.f(r, 'correct_answers') || '/' || pg_temp.f(r, 'graded_exercises') || ':' || pg_temp.f(r, 'xp_awarded'), 'completed:20/20:10');
  perform pg_temp.chk('Alphabet Master unlocked', (select count(*)::text from public.user_badges ub join public.badges bd on bd.id = ub.badge_id where ub.user_id = a and bd.code = 'alphabet_master'), '1');
  perform pg_temp.chk('Letters lesson XP total 70', (select sum(amount)::text from public.xp_transactions where user_id = a and source_type = 'lesson'
      and source_id in (select id from public.lessons where unit_id = md5('sawtak-letters:unit')::uuid)), '70');
  perform pg_temp.chk('app can read the Letters exercises', pg_temp.q(a, format($q$select count(*)::text from public.exercises where lesson_id = %L$q$, pg_temp.lesson(7))), '20');
  perform pg_temp.chk('client cannot insert progress directly', pg_temp.q(b, format($q$insert into public.user_progress (user_id, lesson_id, status) values (%L, %L, 'completed') returning 1$q$, b, pg_temp.lesson(7))), 'ERR 42501%');

  -- ================= Numbers unchanged =================
  perform pg_temp.chk('Numbers lessons and exercise counts unchanged',
    (select string_agg(l.id || ':' || l.sort_order || ':' || (select count(*) from public.exercises e where e.lesson_id = l.id), ',' order by l.sort_order)
       from public.lessons l join public.units u on u.id = l.unit_id where u.title = 'Numbers'), numbers_before);
  perform pg_temp.chk('Numbers camera questions still use the Numbers model',
    (select string_agg(distinct e.recognition_model_key, ',') from public.exercises e join public.lessons l on l.id = e.lesson_id join public.units u on u.id = l.unit_id
      where u.title = 'Numbers' and e.recognition_model_key is not null), 'numbers_v2_handcount');

  select string_agg(line, E'\n' order by t_report.n) || E'\n' || case when bool_and(ok) then 'ALL PASSED (' || count(*) || ' checks)'
         else count(*) filter (where not ok) || ' FAILED of ' || count(*) end into report from t_report;
  raise exception '%', 'TEST REPORT (rolled back)' || E'\n' || report;
end $$;
