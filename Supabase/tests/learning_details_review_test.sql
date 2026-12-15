-- Rolled-back test of migration 20261124100000_learning_details_review_mistakes. SAFE TO RUN: run it together with the
-- migration text; temporary users only; ends with 'TEST REPORT' so everything is rolled back. Expected: "... ALL PASSED".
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
create or replace function pg_temp.anon(p_sql text) returns text language plpgsql as $$
declare v text;
begin
  perform set_config('request.jwt.claims', json_build_object('role', 'anon')::text, true);
  execute 'set local role anon';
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
create or replace function pg_temp.answer(p_exercise uuid, p_wrong boolean) returns jsonb language plpgsql as $$
declare e public.exercises%rowtype; r jsonb;
begin
  select * into e from public.exercises where id = p_exercise;
  if e.recognition_model_key is not null then
    if p_wrong then return jsonb_build_object('exercise_id', e.id, 'result', 'skipped'); end if;
    return jsonb_build_object('exercise_id', e.id, 'result', 'recognized', 'model_key', e.recognition_model_key,
      'model_version', (select m.version from public.recognition_models m where m.key = e.recognition_model_key and m.is_active),
      'label', e.expected_label, 'confidence', 0.95);
  elsif e.type = 'matching' then
    r := jsonb_build_object('exercise_id', e.id, 'attempts', '[]'::jsonb,
      'final', (select jsonb_agg(jsonb_build_object('option_id', o.id, 'sign', o.match_key)) from public.exercise_options o where o.exercise_id = e.id));
    if p_wrong then
      r := jsonb_set(r, '{attempts}', (select jsonb_build_array(jsonb_build_object('option_id', o1.id, 'sign', o2.match_key))
             from public.exercise_options o1, public.exercise_options o2
            where o1.exercise_id = e.id and o2.exercise_id = e.id and o1.match_key <> o2.match_key
            order by o1.sort_order, o2.sort_order limit 1));
    end if;
    return r;
  end if;
  return jsonb_build_object('exercise_id', e.id, 'option_id',
    (select o.id from public.exercise_options o where o.exercise_id = e.id and o.is_correct = not p_wrong order by o.sort_order limit 1));
end $$;
create or replace function pg_temp.answers(p_lesson uuid, p_wrong uuid[]) returns jsonb language sql as $$
  select jsonb_agg(pg_temp.answer(e.id, e.id = any(p_wrong)) order by e.sort_order)
    from public.exercises e
   where e.lesson_id = p_lesson
     and (e.recognition_model_key is not null or exists (select 1 from public.exercise_options o where o.exercise_id = e.id));
$$;
create or replace function pg_temp.age(p_user uuid) returns void language sql as $$
  update public.exercise_attempts set attempted_at = attempted_at - interval '1 hour'
   where session_id in (select id from public.lesson_sessions where user_id = p_user);
  update public.lesson_sessions set started_at = started_at - interval '1 hour', completed_at = completed_at - interval '1 hour'
   where user_id = p_user;
  update public.learning_review_items set first_wrong_at = first_wrong_at - interval '1 hour', last_wrong_at = last_wrong_at - interval '1 hour',
         last_event_at = last_event_at - interval '1 hour', resolved_at = resolved_at - interval '1 hour'
   where user_id = p_user;
$$;

do $$
declare
  a uuid; b uuid;
  quiz uuid := '78c92457-11b8-4c03-8517-2e0e809d891d';
  learn uuid := '57743016-7540-4ca5-8355-b55d3d81cead';
  previous uuid := 'b60d4430-e5a6-4f33-94c4-2a2e8a5198e2';
  ex_id uuid; ex_cam uuid; ex_match uuid; ex_cam2 uuid;
  k1 text := gen_random_uuid()::text; k2 text := gen_random_uuid()::text; k3 text := gen_random_uuid()::text;
  s1 text; t text; d jsonb;
  others_before text := (select count(*) || ':' || sum(score) || ':' || (select count(*) from public.exercise_attempts) || ':' ||
                                (select count(*) from public.user_progress) || ':' || (select coalesce(sum(amount), 0) from public.xp_transactions)
                           from public.lesson_sessions);
  report text;
begin
  select id into ex_id from public.exercises where lesson_id = quiz and type = 'identification' order by sort_order limit 1;
  select id into ex_cam from public.exercises where lesson_id = quiz and recognition_model_key is not null and expected_label = '6';
  select id into ex_cam2 from public.exercises where lesson_id = quiz and recognition_model_key is not null and expected_label = '8';
  select id into ex_match from public.exercises where lesson_id = quiz and type = 'matching' order by sort_order limit 1;

  perform pg_temp.chk('backfill: one item per (user, exercise) with a stored quiz mistake',
    ((select count(*) from public.learning_review_items) =
     (select count(distinct (s.user_id, a.exercise_id)) from public.exercise_attempts a join public.lesson_sessions s on s.id = a.session_id
        join public.lessons l on l.id = s.lesson_id where l.lesson_type = 'quiz' and a.is_correct = false))::text, 'true');
  perform pg_temp.chk('backfill: active exactly when the latest stored answer is wrong',
    (select count(*) from public.learning_review_items r
      where (r.status = 'active') <> (select not a.is_correct from public.exercise_attempts a join public.lesson_sessions s on s.id = a.session_id
                                        where s.user_id = r.user_id and a.exercise_id = r.exercise_id order by a.attempted_at desc, a.id desc limit 1))::text, '0');
  perform pg_temp.chk('backfill: learn-lesson mistakes are not review items',
    (select count(*) from public.learning_review_items r join public.lessons l on l.id = r.lesson_id where l.lesson_type <> 'quiz')::text, '0');

  a := pg_temp.new_user('review_a@example.invalid', 'ReviewAlpha');
  b := pg_temp.new_user('review_b@example.invalid', 'ReviewBravo');
  insert into public.user_progress (user_id, lesson_id, status, best_score, attempts_count, first_completed_at, last_played_at)
  values (a, previous, 'completed', 100, 1, now(), now()), (b, previous, 'completed', 100, 1, now(), now());

  perform pg_temp.chk('anon cannot read details', pg_temp.anon('select public.get_learning_details()::text'), 'ERR 42501%');
  perform pg_temp.chk('anon cannot read review items', pg_temp.anon('select count(*)::text from public.learning_review_items'), 'ERR 42501%');
  perform pg_temp.chk('client cannot insert review items',
    pg_temp.q(a, format($q$insert into public.learning_review_items (user_id, exercise_id, lesson_id, first_wrong_at, last_wrong_at, last_event_at) values (%L, %L, %L, now(), now(), now()) returning 1$q$, a, ex_id, quiz)), 'ERR 42501%');
  perform pg_temp.chk('client cannot read submission keys', pg_temp.q(a, 'select count(*)::text from public.lesson_submission_keys'), 'ERR 42501%');
  perform pg_temp.chk('invalid attempt key refused',
    pg_temp.q(a, format($q$select public.submit_lesson_attempt(%L, '[]'::jsonb, 'nope')::text$q$, quiz)), 'ERR 22023%invalid_attempt_key%');
  perform pg_temp.chk('new user starts with no mistakes', pg_temp.q(a, 'select public.get_review_mistakes()::text'), '[]');

  t := pg_temp.q(a, format($q$select public.submit_lesson_attempt(%L, %L::jsonb, %L)->>'status'$q$, quiz, pg_temp.answers(quiz, array[ex_id, ex_cam, ex_match]), k1));
  perform pg_temp.chk('attempt 1 (3 wrong = all hearts) is failed but saved', t, 'failed');
  perform pg_temp.chk('attempt 1: wrong answers became 3 active items', pg_temp.q(a, $q$select count(*)::text from public.learning_review_items where status = 'active'$q$), '3');
  s1 := (select id::text from public.lesson_sessions where user_id = a and lesson_id = quiz);
  perform pg_temp.chk('replaying the same attempt key returns the stored result',
    pg_temp.q(a, format($q$select (public.submit_lesson_attempt(%L, %L::jsonb, %L)->>'replayed')$q$, quiz, pg_temp.answers(quiz, array[ex_id, ex_cam, ex_match]), k1)), 'true');
  perform pg_temp.chk('replay created no extra session or answers',
    (select count(*) from public.lesson_sessions where user_id = a)::text || ':' ||
    (select count(*) from public.exercise_attempts x join public.lesson_sessions s on s.id = x.session_id where s.user_id = a)::text ||
    ':' || (select sum(wrong_count) from public.learning_review_items where user_id = a)::text, '1:15:3');

  d := pg_temp.q(a, format($q$select public.get_attempt_answers(%L)::text$q$, s1))::jsonb;
  perform pg_temp.chk('attempt answers list every graded exercise', jsonb_array_length(d)::text, '15');
  perform pg_temp.chk('identification mistake names the chosen and correct answers',
    (select (x->'summary'->>'chosen_text' is not null and x->'summary'->>'correct_text' is not null
             and x->'summary'->>'chosen_text' <> x->'summary'->>'correct_text' and x->'summary'->>'demo_sign' is not null)::text
       from jsonb_array_elements(d) x where x->>'exercise_id' = ex_id::text), 'true');
  perform pg_temp.chk('camera mistake demonstrates the expected sign 6',
    (select x->'summary'->>'kind' || ':' || (x->'summary'->>'demo_sign') || ':' || (x->'summary'->>'skipped')
       from jsonb_array_elements(d) x where x->>'exercise_id' = ex_cam::text), 'camera:6:true');
  perform pg_temp.chk('matching mistake identifies the wrongly matched sign',
    (select (jsonb_array_length(x->'summary'->'wrong_pairs') = 1
             and x->'summary'->'wrong_pairs'->0->>'correct_sign' <> x->'summary'->'wrong_pairs'->0->>'chosen_sign')::text
       from jsonb_array_elements(d) x where x->>'exercise_id' = ex_match::text), 'true');

  perform pg_temp.age(a);
  t := pg_temp.q(a, format($q$select public.submit_lesson_attempt(%L, %L::jsonb, %L)->>'status'$q$, quiz, pg_temp.answers(quiz, array[ex_cam2, ex_match]), k2));
  perform pg_temp.chk('attempt 2 (2 wrong) passes', t, 'completed');
  perform pg_temp.chk('attempt 2: corrected identification resolved', pg_temp.q(a, format($q$select status from public.learning_review_items where exercise_id = %L$q$, ex_id)), 'resolved');
  perform pg_temp.chk('attempt 2: corrected camera 6 resolved', pg_temp.q(a, format($q$select status from public.learning_review_items where exercise_id = %L$q$, ex_cam)), 'resolved');
  perform pg_temp.chk('attempt 2: new mistake 8 added', pg_temp.q(a, format($q$select status || wrong_count from public.learning_review_items where exercise_id = %L$q$, ex_cam2)), 'active1');
  perform pg_temp.chk('attempt 2: repeated matching mistake stays active once, counted twice',
    pg_temp.q(a, format($q$select status || wrong_count from public.learning_review_items where exercise_id = %L$q$, ex_match)), 'active2');
  perform pg_temp.chk('passing the quiz did not clear unrelated mistakes', pg_temp.q(a, $q$select string_agg(status, ',' order by status) from public.learning_review_items$q$),
    'active,active,resolved,resolved');
  perform pg_temp.chk('no duplicate review rows', pg_temp.q(a, 'select (count(*) = count(distinct exercise_id))::text from public.learning_review_items'), 'true');
  perform pg_temp.chk('mistakes list = 2 active items', pg_temp.q(a, 'select jsonb_array_length(public.get_review_mistakes())::text'), '2');
  perform pg_temp.chk('mistakes list with resolved = 4 items', pg_temp.q(a, 'select jsonb_array_length(public.get_review_mistakes(true))::text'), '4');
  perform pg_temp.chk('history keeps the original wrong answer after it was resolved',
    pg_temp.q(a, format($q$select (x->>'is_correct') || ':' || (x->>'review_status') from jsonb_array_elements(public.get_attempt_answers(%L)) x where x->>'exercise_id' = %L$q$, s1, ex_id)),
    'false:resolved');

  insert into public.exercise_attempts (session_id, exercise_id, is_correct, answer_data, attempted_at)
  values (s1::uuid, ex_cam2, true, '{"result":"recognized"}', now() - interval '5 hours');
  perform pg_temp.chk('an older correct answer cannot resolve a newer mistake',
    pg_temp.q(a, format($q$select status from public.learning_review_items where exercise_id = %L$q$, ex_cam2)), 'active');
  insert into public.exercise_attempts (session_id, exercise_id, is_correct, answer_data, attempted_at)
  values (s1::uuid, ex_id, false, '{}', now() - interval '5 hours');
  perform pg_temp.chk('an older wrong answer cannot reopen a newer resolution',
    pg_temp.q(a, format($q$select status || wrong_count from public.learning_review_items where exercise_id = %L$q$, ex_id)), 'resolved2');
  delete from public.exercise_attempts where session_id = s1::uuid and attempted_at < now() - interval '4 hours';

  d := pg_temp.q(a, 'select public.get_learning_details()::text')::jsonb;
  select l into d from jsonb_array_elements(d->'units') u, jsonb_array_elements(u->'lessons') l where l->>'id' = quiz::text;
  perform pg_temp.chk('details: attempts, passes, best score, latest first',
    (d->>'attempts_total') || ':' || (d->>'attempts_passed') || ':' || (d->>'best_score')::numeric::text || ':' ||
    (d->'attempts'->0->>'status') || ':' || (d->'attempts'->1->>'status'), '2:1:86.67:completed:failed');
  perform pg_temp.chk('details: active / resolved mistakes per quiz', (d->>'active_mistakes') || ':' || (d->>'resolved_mistakes'), '2:2');
  perform pg_temp.chk('details: fewest mistakes on a passed attempt (stars source)', d->>'fewest_mistakes', '2');

  perform pg_temp.age(a);
  t := pg_temp.q(a, format($q$select public.submit_lesson_attempt(%L, %L::jsonb, %L)->>'score'$q$, quiz, pg_temp.answers(quiz, array[]::uuid[]), k3));
  perform pg_temp.chk('attempt 3 perfect', t, '100.00');
  perform pg_temp.chk('attempt 3: every mistake resolved', pg_temp.q(a, $q$select count(*) filter (where status = 'active') || ':' || count(*) from public.learning_review_items$q$), '0:4');
  perform pg_temp.chk('quiz XP awarded once across 3 attempts',
    (select count(*)::text from public.xp_transactions where user_id = a and source_type = 'lesson' and source_id = quiz), '1');
  perform pg_temp.chk('best score kept at 100 with attempts_count 3',
    (select best_score::text || ':' || attempts_count from public.user_progress where user_id = a and lesson_id = quiz), '100.00:3');
  perform pg_temp.chk('all 3 attempts stay in history',
    pg_temp.q(a, format($q$select jsonb_array_length(l->'attempts')::text from jsonb_array_elements(public.get_learning_details()->'units') u, jsonb_array_elements(u->'lessons') l where l->>'id' = %L$q$, quiz)), '3');

  perform pg_temp.chk('B sees none of A''s review items', pg_temp.q(b, 'select count(*)::text from public.learning_review_items'), '0');
  perform pg_temp.chk('B cannot read A''s attempt answers', pg_temp.q(b, format($q$select public.get_attempt_answers(%L)::text$q$, s1)), '[]');
  perform pg_temp.chk('B''s details hold no attempts of A',
    pg_temp.q(b, format($q$select (l->>'attempts_total') || ':' || jsonb_array_length(l->'attempts') from jsonb_array_elements(public.get_learning_details()->'units') u, jsonb_array_elements(u->'lessons') l where l->>'id' = %L$q$, quiz)), '0:0');
  perform pg_temp.chk('B''s mistakes list is empty', pg_temp.q(b, 'select public.get_review_mistakes(true)::text'), '[]');
  perform pg_temp.chk('client cannot update review items', pg_temp.q(a, $q$update public.learning_review_items set status = 'active' returning 1$q$), 'ERR 42501%');
  perform pg_temp.chk('client cannot delete review items', pg_temp.q(a, $q$delete from public.learning_review_items returning 1$q$), 'ERR 42501%');

  t := pg_temp.q(b, format($q$select public.submit_lesson(%L, %L::jsonb)->>'status'$q$, learn, pg_temp.answers(learn, array(select id from public.exercises where lesson_id = learn and recognition_model_key is not null order by sort_order limit 1))));
  perform pg_temp.chk('learn lesson saved through the old function still works', (t in ('completed', 'failed'))::text || ' ' || t, 'true %');
  perform pg_temp.chk('learn lesson mistakes do not create review items', (select count(*)::text from public.learning_review_items where user_id = b), '0');

  perform pg_temp.chk('existing users'' sessions, answers, progress and XP unchanged',
    (select count(*) || ':' || sum(score) || ':' ||
            (select count(*) from public.exercise_attempts x join public.lesson_sessions s2 on s2.id = x.session_id where s2.user_id not in (a, b)) || ':' ||
            (select count(*) from public.user_progress where user_id not in (a, b)) || ':' ||
            (select coalesce(sum(amount), 0) from public.xp_transactions where user_id not in (a, b))
       from public.lesson_sessions where user_id not in (a, b)), others_before);

  select string_agg(line, E'\n' order by n) || E'\n' ||
         case when bool_and(ok) then count(*) || '/' || count(*) || ' ALL PASSED' else count(*) filter (where ok) || '/' || count(*) || ' FAILED' end
    into report from t_report;
  raise exception 'TEST REPORT%', E'\n' || report;
end $$;
