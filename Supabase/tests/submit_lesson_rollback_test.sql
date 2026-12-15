-- =====================================================================================================================
-- Rolled-back test of public.submit_lesson (Numbers Quiz, Level 3, 15 questions).  SAFE TO RUN: changes NOTHING permanently.
-- =====================================================================================================================
--
-- HOW TO RUN: Supabase Dashboard > SQL Editor > paste this whole file > Run.
-- EXPECTED OUTCOME: an ERROR whose message starts with "TEST REPORT". That error is what undoes everything.
--
-- SAFETY
--  * One statement (a DO block). Its LAST line always raises an error, and an error anywhere in a statement makes
--    Postgres undo everything the statement did. So the whole test is rolled back whether checks pass, fail, or the
--    test itself crashes. There is no path where the block finishes normally.
--  * A temporary test user is created inside the statement (random id, @example.invalid). Real learners are never
--    read or written; lessons/exercises/options are only read.
--  * Each test case runs in its own sub-transaction that is always rolled back at the end of the case, so sessions,
--    attempts, progress, XP and streaks from one case can never influence another. Every case starts from the same
--    baseline: test user with Levels 1-2 completed, streak 0, no quiz data.
--  * Reviewed for side effects that a rollback cannot undo (2026-11-09): the auth.users trigger handle_new_user only
--    inserts profiles / user_settings / streaks rows; submit_lesson only writes tables and takes a transaction-scoped
--    advisory lock (released automatically); no NOTIFY; no pg_net/http/dblink extensions; the realtime publication has
--    no tables; no sequences (all ids are random UUIDs). Only the database log may record that the statement ran.
--  * XP checks count lesson XP only (source_type 'lesson'); achievement bonus XP is covered by gamification_social_test.sql.
--  * Not covered here: truly concurrent submissions (needs two sessions). The advisory lock + 10 s rate limit + unique
--    XP award_key are tested sequentially (case F).
-- =====================================================================================================================

do $test$
declare
  v_user uuid := gen_random_uuid();
  q uuid; l1 uuid; l2 uuid;
  r jsonb; r2 jsonb; err text; ans jsonb; c record; f text;
  report text := ''; total int := 0; passed int := 0;
begin
  -- ------------------------------------------------------------------ helpers (temporary, rolled back with the test)
  create function pg_temp.ex(p_field text, p_actual text, p_expected text) returns text
  language sql immutable as $fn$
    select case when p_actual is not distinct from p_expected then ''
                else p_field || '=' || coalesce(p_actual, 'NULL') || ' (expected ' || coalesce(p_expected, 'NULL') || '); ' end
  $fn$;

  -- Builds the quiz answers the app would send. Defaults = a perfect run.
  --   p_skip: camera questions with sort_order <= p_skip are deliberately skipped
  --   p_keep: only questions with sort_order <= p_keep are answered (quiz ended early)
  --   p_wrong_match: question 14 (matching) gets one earlier WRONG pair attempt (final arrangement still correct)
  --   p_foreign: question 9 answers with the correct option of question 10
  --   p_wrong_choice: that identification / multiple-choice question answers a WRONG option of its own
  --   p_bad_label / p_low_conf: that camera question reports a different number / confidence 0.4
  --   p_dup: question 1 is answered twice
  --   p_partial: question 14 final arrangement has only 3 of 4 pairs, with no wrong attempt
  create function pg_temp.quiz_answers(p_q uuid, p_skip int, p_keep int, p_wrong_match boolean, p_foreign boolean,
                                       p_bad_label int, p_low_conf int, p_dup boolean, p_partial boolean,
                                       p_wrong_choice int) returns jsonb
  language sql stable as $fn$
    with items as (
      select e.sort_order so, case
        when e.recognition_model_key is not null then
          case when e.sort_order <= p_skip then jsonb_build_object('exercise_id', e.id, 'result', 'skipped')
               else jsonb_build_object('exercise_id', e.id, 'result', 'recognized', 'model_key', e.recognition_model_key,
                      'model_version', '1.0.0',
                      'label', case when e.sort_order = p_bad_label
                                    then case when e.expected_label = '5' then '6' else '5' end else e.expected_label end,
                      'confidence', case when e.sort_order = p_low_conf then 0.4 else 0.9 end) end
        when e.type = 'matching' then jsonb_build_object('exercise_id', e.id,
             'attempts', case when p_wrong_match and e.sort_order = 14 then
                  jsonb_build_array(jsonb_build_object('option_id',
                     (select o.id from public.exercise_options o where o.exercise_id = e.id and o.match_key = '2'), 'sign', '4'))
                  else '[]'::jsonb end,
             'final', (select jsonb_agg(jsonb_build_object('option_id', o.id, 'sign', o.match_key) order by o.sort_order)
                         from public.exercise_options o
                        where o.exercise_id = e.id and (not (p_partial and e.sort_order = 14) or o.sort_order <= 3)))
        else jsonb_build_object('exercise_id', e.id, 'option_id',
             case when p_foreign and e.sort_order = 9
                  then (select o.id from public.exercise_options o join public.exercises e2 on e2.id = o.exercise_id
                         where e2.lesson_id = p_q and e2.sort_order = 10 and o.is_correct)
                  when e.sort_order = p_wrong_choice
                  then (select o.id from public.exercise_options o where o.exercise_id = e.id and not o.is_correct
                         order by o.sort_order limit 1)
                  else (select o.id from public.exercise_options o where o.exercise_id = e.id and o.is_correct) end)
      end as item
      from public.exercises e where e.lesson_id = p_q and e.sort_order <= p_keep)
    select coalesce(jsonb_agg(item order by so), '[]'::jsonb)
           || case when p_dup then jsonb_build_array((select item from items where so = 1)) else '[]'::jsonb end
      from items
  $fn$;

  -- ------------------------------------------------------------------ prechecks (any failure aborts = full rollback)
  select l.id into l1 from public.lessons l join public.units u on u.id = l.unit_id
   where u.title = 'Numbers' and l.title = 'Numbers 0–5' and l.is_published and u.is_published;
  select l.id into l2 from public.lessons l join public.units u on u.id = l.unit_id
   where u.title = 'Numbers' and l.title = 'Numbers 6–10' and l.is_published and u.is_published;
  select l.id into q from public.lessons l join public.units u on u.id = l.unit_id
   where u.title = 'Numbers' and l.title = 'Numbers Quiz (0–10)' and l.is_published and u.is_published;
  if l1 is null or l2 is null or q is null then
    raise exception 'PRECHECK FAILED: the three published Numbers lessons were not all found (L1 %, L2 %, quiz %)', l1, l2, q;
  end if;
  if (select count(*) from public.exercises where lesson_id = q) <> 15
     or (select count(*) from public.exercises where lesson_id = q and type = 'sign_practice' and recognition_model_key is not null) <> 8
     or (select count(*) from public.exercises where lesson_id = q and type = 'identification') <> 3
     or (select count(*) from public.exercises where lesson_id = q and type = 'multiple_choice') <> 2
     or (select count(*) from public.exercises where lesson_id = q and type = 'matching') <> 2
     or exists (select 1 from public.exercises where lesson_id = q and sort_order not between 1 and 15)
     or not exists (select 1 from public.exercises where lesson_id = q and sort_order = 9 and type = 'identification')
     or not exists (select 1 from public.exercises where lesson_id = q and sort_order = 10 and type = 'identification')
     or not exists (select 1 from public.exercises where lesson_id = q and sort_order = 14 and type = 'matching') then
    raise exception 'PRECHECK FAILED: the quiz is not 15 questions (8 camera / 3 identification / 2 multiple choice / 2 matching, order 1-15)';
  end if;
  -- 20261113202927_learning_levels_not_graded: final quizzes pass at 70 %. With 3 hearts the 3rd mistake still ends the
  -- attempt, so 13/15 passes and 12/15 (3 mistakes) fails exactly as before.
  if not exists (select 1 from public.lessons where id = q and max_mistakes = 3 and passing_score = 70 and xp_reward = 10) then
    raise exception 'PRECHECK FAILED: quiz rules are not max_mistakes 3 / passing_score 70 / xp_reward 10';
  end if;
  if not (round(100.0 * 13 / 15, 2) >= (select passing_score from public.lessons where id = q)) then
    raise exception 'PRECHECK FAILED: with exact numeric scoring 13/15 must meet the passing score';
  end if;
  if not exists (select 1 from public.lessons l where l.title = 'Numbers Quiz – question bank' and not l.is_published
                   and (select count(*) from public.exercises e where e.lesson_id = l.id) = 5) then
    raise exception 'PRECHECK FAILED: the unpublished question bank with the 5 removed questions was not found';
  end if;
  if not exists (select 1 from public.lessons where id = l1 and max_mistakes = 0 and passing_score = 0)
     or not exists (select 1 from public.lessons where id = l2 and max_mistakes = 0 and passing_score = 0)
     or (select count(*) from public.exercises where lesson_id = l1) <> 6
     or (select count(*) from public.exercises where lesson_id = l2) <> 5 then
    raise exception 'PRECHECK FAILED: Levels 1-2 are not in their expected state (6 and 5 questions, no hearts, passing 0)';
  end if;
  if exists (select 1 from public.lessons where id = q and (select count(*) from public.exercises where lesson_id = l1) = 0) then
    raise exception 'PRECHECK FAILED: Level 1 has no exercises';
  end if;

  insert into auth.users (id, instance_id, aud, role, email, raw_user_meta_data, raw_app_meta_data, created_at, updated_at)
  values (v_user, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated',
          'rollback-test-' || v_user::text || '@example.invalid', '{"display_name":"Rollback Test"}'::jsonb, '{}'::jsonb, now(), now());
  if not exists (select 1 from public.profiles where id = v_user)
     or not exists (select 1 from public.streaks where user_id = v_user and current_streak = 0) then
    raise exception 'PRECHECK FAILED: the test user did not get a profile and a zero streak row';
  end if;
  -- Since migration usernames_mandatory a new account must choose a username before it may save progress;
  -- the test user does that here (any username change counts as chosen).
  update public.profiles set username = 'Rollback_' || left(replace(v_user::text, '-', ''), 8) where id = v_user;

  perform set_config('request.jwt.claim.sub', v_user::text, true);
  perform set_config('request.jwt.claims', json_build_object('sub', v_user, 'role', 'authenticated')::text, true);
  if auth.uid() is distinct from v_user then
    raise exception 'PRECHECK FAILED: auth.uid() = % instead of the test user %', auth.uid(), v_user;
  end if;

  -- Baseline for every case: Levels 1-2 completed (rolled back with the test).
  insert into public.user_progress (user_id, lesson_id, status, best_score, attempts_count, first_completed_at, last_played_at)
  values (v_user, l1, 'completed', 100, 1, now(), now()), (v_user, l2, 'completed', 100, 1, now(), now());

  report := report || 'Prechecks: PASS (3 lessons, 15 questions 8/3/2/2, rules 3/70/10, 13/15 passes and 3 mistakes fail, '
                    || 'bank unpublished with 5, Levels 1-2 unchanged, auth.uid() = test user)' || E'\n';

  -- ------------------------------------------------------------------ single-submission cases
  for c in select * from (values
    -- name                                        no_prereq skip keep wrong_m foreign badlbl lowconf dup    partial wrongch
    --   expected: error                            status       score    correct mist xp    first   progress       attempts sessions xp_rows streak
    ('H quiz locked before Levels 1-2',            true,  0, 15, false, false, 0, 0, false, false, 0,
         'lesson_locked'::text,                     null::text,  null::text, null::text, null::text, null::text, null::text, null::text, '0'::text, '0'::text, '0'::text, '0'::text),
    ('A perfect run 15/15',                        false, 0, 15, false, false, 0, 0, false, false, 0,
         null,                                      'completed', '100.00', '15', '0', '10', 'true',  'completed',   '15', '1', '1', '1'),
    ('B two camera skips = 13/15 (exact pass)',    false, 2, 15, false, false, 0, 0, false, false, 0,
         null,                                      'completed', '86.67',  '13', '2', '10', 'true',  'completed',   '15', '1', '1', '1'),
    ('N wrong choice + wrong pair = 13/15',        false, 0, 15, true,  false, 0, 0, false, false, 9,
         null,                                      'completed', '86.67',  '13', '2', '10', 'true',  'completed',   '15', '1', '1', '1'),
    ('I wrong number + low confidence = 13/15',    false, 0, 15, false, false, 1, 2, false, false, 0,
         null,                                      'completed', '86.67',  '13', '2', '10', 'true',  'completed',   '15', '1', '1', '1'),
    ('E earlier wrong matching pair = 14/15',      false, 0, 15, true,  false, 0, 0, false, false, 0,
         null,                                      'completed', '93.33',  '14', '1', '10', 'true',  'completed',   '15', '1', '1', '1'),
    ('C 3rd skip ends quiz at question 7',         false, 3, 7,  false, false, 0, 0, false, false, 0,
         null,                                      'failed',    '26.67',  '4',  '3', '0',  'false', 'in_progress', '7',  '1', '0', '1'),
    ('J 3 skips, all 15 answered = 12/15',         false, 3, 15, false, false, 0, 0, false, false, 0,
         null,                                      'failed',    '80.00',  '12', '3', '0',  'false', 'in_progress', '15', '1', '0', '1'),
    ('O skip + wrong choice + wrong pair = 12/15', false, 1, 15, true,  false, 0, 0, false, false, 9,
         null,                                      'failed',    '80.00',  '12', '3', '0',  'false', 'in_progress', '15', '1', '0', '1'),
    ('K 4 mistakes (impossible)',                  false, 4, 15, false, false, 0, 0, false, false, 0,
         'too_many_mistakes',                       null, null, null, null, null, null, null, '0', '0', '0', '0'),
    ('D 2 skips but quiz incomplete (12 of 15)',   false, 2, 12, false, false, 0, 0, false, false, 0,
         'lesson_incomplete',                       null, null, null, null, null, null, null, '0', '0', '0', '0'),
    ('G option from another question',             false, 0, 15, false, true,  0, 0, false, false, 0,
         'invalid_option',                          null, null, null, null, null, null, null, '0', '0', '0', '0'),
    ('L same question answered twice',             false, 0, 15, false, false, 0, 0, true,  false, 0,
         'duplicate_exercise_answers',              null, null, null, null, null, null, null, '0', '0', '0', '0'),
    ('M matching incomplete, no mistake',          false, 0, 15, false, false, 0, 0, false, true,  0,
         'matching_incomplete',                     null, null, null, null, null, null, null, '0', '0', '0', '0')
  ) as t(name, no_prereq, skip_n, keep_n, wrong_match, foreign_opt, bad_label, low_conf, dup, partial_match, wrong_choice,
         exp_error, exp_status, exp_score, exp_correct, exp_mistakes, exp_xp, exp_first, exp_progress,
         exp_attempts, exp_sessions, exp_xp_rows, exp_streak)
  loop
    begin  -- sub-transaction: everything inside is undone at the end of the case
      if c.no_prereq then delete from public.user_progress where user_id = v_user and lesson_id in (l1, l2); end if;
      ans := pg_temp.quiz_answers(q, c.skip_n, c.keep_n, c.wrong_match, c.foreign_opt, c.bad_label, c.low_conf, c.dup, c.partial_match,
                                  c.wrong_choice);
      r := null; err := null;
      begin
        r := public.submit_lesson(q::text, ans);
      exception when others then err := sqlerrm;
      end;

      f := '';
      if c.exp_error is not null then
        if err is null then f := f || 'expected error ' || c.exp_error || ' but the call SUCCEEDED; ';
        else f := f || pg_temp.ex('error', err, c.exp_error); end if;
      elsif err is not null then
        f := f || 'UNEXPECTED ERROR: ' || err || '; ';
      else
        f := f || pg_temp.ex('status', r->>'status', c.exp_status)
               || pg_temp.ex('passed', r->>'passed', (c.exp_status = 'completed')::text)
               || pg_temp.ex('score', r->>'score', c.exp_score)
               || pg_temp.ex('correct', r->>'correct_answers', c.exp_correct)
               || pg_temp.ex('graded', r->>'graded_exercises', '15')
               || pg_temp.ex('passing_score', r->>'passing_score', '70.00')
               || pg_temp.ex('max_mistakes', r->>'max_mistakes', '3')
               || pg_temp.ex('mistakes', r->>'mistakes', c.exp_mistakes)
               || pg_temp.ex('xp_awarded', r->>'xp_awarded', c.exp_xp)
               || pg_temp.ex('first_completion', r->>'first_completion', c.exp_first)
               || pg_temp.ex('returned_streak', r->>'current_streak', c.exp_streak);
      end if;
      -- Stored state (also proves a rejected call left nothing behind).
      f := f || pg_temp.ex('session_rows', (select count(*) from public.lesson_sessions where user_id = v_user)::text, c.exp_sessions)
             || pg_temp.ex('session_status', (select status from public.lesson_sessions where user_id = v_user and lesson_id = q limit 1), c.exp_status)
             || pg_temp.ex('attempt_rows', (select count(*) from public.exercise_attempts a join public.lesson_sessions s on s.id = a.session_id
                                              where s.user_id = v_user)::text, c.exp_attempts)
             || pg_temp.ex('quiz_progress', (select status from public.user_progress where user_id = v_user and lesson_id = q), c.exp_progress)
             || pg_temp.ex('xp_rows', (select count(*) from public.xp_transactions where user_id = v_user and source_type = 'lesson')::text, c.exp_xp_rows)
             || pg_temp.ex('stored_streak', (select current_streak from public.streaks where user_id = v_user)::text, c.exp_streak);

      total := total + 1;
      if f = '' then passed := passed + 1; report := report || 'PASS  ' || c.name || E'\n';
      else report := report || 'FAIL  ' || c.name || ': ' || f || E'\n'; end if;
      raise exception 'end of case' using errcode = 'Z0001';
    exception
      when sqlstate 'Z0001' then null;  -- normal end of case: its changes are rolled back
      when others then
        total := total + 1;
        report := report || 'FAIL  ' || c.name || ': TEST ERROR ' || sqlerrm || E'\n';
    end;
  end loop;

  -- ------------------------------------------------------------------ case F: XP once, rate limit, replay
  begin
    f := '';
    ans := pg_temp.quiz_answers(q, 0, 15, false, false, 0, 0, false, false, 0);
    err := null;
    begin r := public.submit_lesson(q::text, ans); exception when others then err := sqlerrm; end;
    if err is not null then
      f := f || 'run 1 UNEXPECTED ERROR: ' || err || '; ';
    else
      f := f || pg_temp.ex('run1.status', r->>'status', 'completed') || pg_temp.ex('run1.xp', r->>'xp_awarded', '10')
             || pg_temp.ex('run1.first', r->>'first_completion', 'true');

      err := null;
      begin r2 := public.submit_lesson(q::text, ans); exception when others then err := sqlerrm; end;
      if err is null then f := f || 'immediate repeat SUCCEEDED (expected submitted_too_recently); ';
      else f := f || pg_temp.ex('repeat.error', err, 'submitted_too_recently'); end if;
      f := f || pg_temp.ex('after_repeat.session_rows', (select count(*) from public.lesson_sessions where user_id = v_user)::text, '1');

      update public.lesson_sessions set started_at = now() - interval '1 minute' where user_id = v_user and lesson_id = q;
      err := null;
      begin r2 := public.submit_lesson(q::text, ans); exception when others then err := sqlerrm; end;
      if err is not null then
        f := f || 'run 2 UNEXPECTED ERROR: ' || err || '; ';
      else
        f := f || pg_temp.ex('run2.status', r2->>'status', 'completed') || pg_temp.ex('run2.xp', r2->>'xp_awarded', '0')
               || pg_temp.ex('run2.first', r2->>'first_completion', 'false') || pg_temp.ex('run2.best', r2->>'best_score', '100.00');
      end if;
      f := f || pg_temp.ex('xp_rows', (select count(*) from public.xp_transactions where user_id = v_user and source_type = 'lesson')::text, '1')
             || pg_temp.ex('xp_total', (select sum(amount) from public.xp_transactions where user_id = v_user and source_type = 'lesson')::text, '10')
             || pg_temp.ex('session_rows', (select count(*) from public.lesson_sessions where user_id = v_user)::text, '2')
             || pg_temp.ex('attempt_rows', (select count(*) from public.exercise_attempts a join public.lesson_sessions s on s.id = a.session_id
                                              where s.user_id = v_user)::text, '30')
             || pg_temp.ex('progress', (select status || '/' || attempts_count from public.user_progress
                                          where user_id = v_user and lesson_id = q), 'completed/2')
             || pg_temp.ex('stored_streak', (select current_streak from public.streaks where user_id = v_user)::text, '1');
    end if;
    total := total + 1;
    if f = '' then passed := passed + 1; report := report || 'PASS  F XP once, rate limit, replay' || E'\n';
    else report := report || 'FAIL  F XP once, rate limit, replay: ' || f || E'\n'; end if;
    raise exception 'end of case' using errcode = 'Z0001';
  exception
    when sqlstate 'Z0001' then null;
    when others then
      total := total + 1;
      report := report || 'FAIL  F XP once, rate limit, replay: TEST ERROR ' || sqlerrm || E'\n';
  end;

  -- ------------------------------------------------------------------ report + UNCONDITIONAL rollback
  report := report || E'\nOVERALL: ' || case when passed = total then 'PASS' else 'FAIL' end
                   || ' (' || passed || '/' || total || ' cases passed)';
  raise exception E'TEST REPORT (everything was rolled back)\n%', report;
end $test$;

-- After running, optional proof that nothing remained (expect: 0 | 0 | 0 | 0 | 0):
-- select (select count(*) from auth.users where email like 'rollback-test-%')                          as test_users,
--        (select count(*) from public.profiles p where not exists (select 1 from auth.users u where u.id = p.id)) as orphan_profiles,
--        (select count(*) from public.lesson_sessions)                                                       as sessions,
--        (select count(*) from public.user_progress)                                                         as progress,
--        (select count(*) from public.xp_transactions)                                                       as xp;
