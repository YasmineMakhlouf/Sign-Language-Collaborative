-- public.submit_lesson (v3): saves a finished lesson or quiz attempt in ONE transaction (approved 2026-11-09).
--
-- SECURITY LIMITATION (documented by design): camera results are produced on the learner's phone. The server only checks
-- that a reported result is CONSISTENT (exercise belongs to the lesson, model key + version match, label = expected label,
-- confidence 0.6-1, lesson unlocked, XP once, rate limit). It cannot verify that a sign was actually performed, nor that a
-- modified client did not omit wrong camera readings or wrong matching pairs, or read correct answers through the API.
-- Mitigations: XP is small, awarded once per lesson, only in lesson order; every attempt is logged in exercise_attempts.

do $$ begin
  if exists (select 1 from pg_proc where pronamespace='public'::regnamespace and proname='submit_lesson') then
    raise exception 'public.submit_lesson already exists. Nothing was changed.';
  end if;
end $$;

create function public.submit_lesson(p_lesson_id text, p_answers jsonb)
returns jsonb
language plpgsql
security definer
set search_path = ''
as $$
declare
  c_uuid constant text := '^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$';
  v_user uuid := auth.uid();
  v_lesson_id uuid;
  v_lesson public.lessons%rowtype;
  v_prev uuid;
  v_was_completed boolean;
  v_item jsonb;
  v_exid uuid;
  v_type text;
  v_model text;
  v_expected text;
  v_has_options boolean;
  v_option uuid;
  v_ok boolean;
  v_wrong_attempt boolean;
  v_final_ok boolean;
  v_opt_count int;
  v_incomplete_matching int := 0;
  v_graded int;
  v_answered int := 0;
  v_correct int := 0;
  v_mistakes int := 0;
  v_max int;
  v_status text;
  v_passed boolean := false;
  v_score numeric;
  v_session uuid;
  v_xp int := 0;
  v_first boolean := false;
  v_best numeric;
  v_tz text;
  v_today date;
  v_streak int := 0;
begin
  if v_user is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if p_lesson_id is null or p_lesson_id !~ c_uuid then raise exception 'invalid_lesson_id' using errcode = '22023'; end if;
  v_lesson_id := p_lesson_id::uuid;
  if p_answers is null or jsonb_typeof(p_answers) <> 'array' then raise exception 'answers_must_be_an_array' using errcode = '22023'; end if;
  if jsonb_array_length(p_answers) > 500 then raise exception 'too_many_answers' using errcode = '22023'; end if;

  select l.* into v_lesson from public.lessons l join public.units u on u.id = l.unit_id
   where l.id = v_lesson_id and l.is_published and u.is_published;
  if not found then raise exception 'lesson_not_available' using errcode = 'P0002'; end if;

  -- One submission per (user, lesson) at a time: concurrent or repeated calls wait here, then hit the rate limit.
  perform pg_advisory_xact_lock(hashtextextended(v_user::text || ':' || v_lesson_id::text, 0));
  if exists (select 1 from public.lesson_sessions s where s.user_id = v_user and s.lesson_id = v_lesson_id
               and s.started_at > now() - interval '10 seconds') then
    raise exception 'submitted_too_recently' using errcode = 'P0001';
  end if;

  -- Unlocked: completed before, or the first published lesson, or the previous published lesson is completed.
  v_was_completed := exists (select 1 from public.user_progress p where p.user_id = v_user and p.lesson_id = v_lesson_id and p.status = 'completed');
  with ordered as (
    select l.id, row_number() over (order by u.sort_order, u.id, l.sort_order, l.id) as rn
      from public.lessons l join public.units u on u.id = l.unit_id where l.is_published and u.is_published)
  select o2.id into v_prev from ordered o1 join ordered o2 on o2.rn = o1.rn - 1 where o1.id = v_lesson_id;
  if not v_was_completed and v_prev is not null and not exists (
       select 1 from public.user_progress p where p.user_id = v_user and p.lesson_id = v_prev and p.status = 'completed') then
    raise exception 'lesson_locked' using errcode = '42501';
  end if;

  -- Graded = camera exercises (recognition model set) + exercises with options. Learn cards are not graded.
  select count(*) into v_graded from public.exercises e
   where e.lesson_id = v_lesson_id
     and (e.recognition_model_key is not null or exists (select 1 from public.exercise_options o where o.exercise_id = e.id));
  if v_graded = 0 then raise exception 'lesson_has_no_graded_exercises' using errcode = '22023'; end if;

  if (select count(*) from jsonb_array_elements(p_answers)) <>
     (select count(distinct a->>'exercise_id') from jsonb_array_elements(p_answers) a) then
    raise exception 'duplicate_exercise_answers' using errcode = '22023';
  end if;

  insert into public.lesson_sessions (user_id, lesson_id, status) values (v_user, v_lesson_id, 'in_progress')
  returning id into v_session;

  for v_item in select * from jsonb_array_elements(p_answers) loop
    if jsonb_typeof(v_item) <> 'object' or coalesce(v_item->>'exercise_id', '') !~ c_uuid then
      raise exception 'invalid_answer_entry' using errcode = '22023';
    end if;
    v_exid := (v_item->>'exercise_id')::uuid;

    select e.type, e.recognition_model_key, e.expected_label,
           exists (select 1 from public.exercise_options o where o.exercise_id = e.id)
      into v_type, v_model, v_expected, v_has_options
      from public.exercises e where e.id = v_exid and e.lesson_id = v_lesson_id;
    if not found then raise exception 'exercise_not_in_lesson' using errcode = '22023'; end if;
    v_option := null;

    if v_model is not null then
      -- Camera: 'recognized' (correct only if consistent with the exercise) or a deliberate 'skipped' (a mistake).
      if v_item->>'result' = 'skipped' then
        v_ok := false;
      elsif v_item->>'result' = 'recognized' then
        v_ok := v_item->>'model_key' = v_model
            and v_item->>'model_version' = (select m.version from public.recognition_models m where m.key = v_model and m.is_active)
            and v_item->>'label' = v_expected
            and jsonb_typeof(v_item->'confidence') = 'number'
            and (v_item->>'confidence')::numeric between 0.6 and 1;
      else
        raise exception 'invalid_camera_answer' using errcode = '22023';
      end if;

    elsif v_type = 'matching' then
      -- Earlier wrong pairs ("attempts") make the question incorrect (at most one mistake);
      -- the "final" arrangement must be complete and correct unless this mistake ended the attempt.
      if jsonb_typeof(coalesce(v_item->'attempts', '[]'::jsonb)) <> 'array' or jsonb_typeof(coalesce(v_item->'final', '[]'::jsonb)) <> 'array'
         or exists (select 1 from jsonb_array_elements(coalesce(v_item->'attempts','[]'::jsonb) || coalesce(v_item->'final','[]'::jsonb)) a
                     where jsonb_typeof(a) <> 'object' or coalesce(a->>'option_id','') !~ c_uuid
                        or not exists (select 1 from public.exercise_options o where o.id = (a->>'option_id')::uuid and o.exercise_id = v_exid)) then
        raise exception 'invalid_matching_answer' using errcode = '22023';
      end if;
      select count(*) into v_opt_count from public.exercise_options o where o.exercise_id = v_exid;
      v_wrong_attempt := exists (select 1 from jsonb_array_elements(coalesce(v_item->'attempts','[]'::jsonb)) a
                                   join public.exercise_options o on o.id = (a->>'option_id')::uuid
                                  where o.match_key is distinct from a->>'sign');
      v_final_ok := jsonb_array_length(coalesce(v_item->'final','[]'::jsonb)) = v_opt_count
                and (select count(distinct o.id) from jsonb_array_elements(v_item->'final') a
                       join public.exercise_options o on o.id = (a->>'option_id')::uuid
                      where o.match_key = a->>'sign') = v_opt_count;
      if not v_final_ok then
        if not v_wrong_attempt then raise exception 'matching_incomplete' using errcode = '22023'; end if;
        v_incomplete_matching := v_incomplete_matching + 1;
      end if;
      v_ok := v_final_ok and not v_wrong_attempt;

    elsif v_has_options then
      -- Identification / multiple choice: one answer, graded by the stored correct option.
      if coalesce(v_item->>'option_id', '') !~ c_uuid then raise exception 'invalid_option' using errcode = '22023'; end if;
      v_option := (v_item->>'option_id')::uuid;
      select o.is_correct into v_ok from public.exercise_options o where o.id = v_option and o.exercise_id = v_exid;
      if not found then raise exception 'invalid_option' using errcode = '22023'; end if;

    else
      raise exception 'exercise_not_graded' using errcode = '22023';
    end if;

    v_answered := v_answered + 1;
    if v_ok then v_correct := v_correct + 1; else v_mistakes := v_mistakes + 1; end if;
    insert into public.exercise_attempts (session_id, exercise_id, selected_option_id, answer_data, is_correct)
    values (v_session, v_exid, v_option, v_item - 'exercise_id', v_ok);
  end loop;

  -- Hearts and pass rule. max_mistakes = hearts (0 = no limit): the attempt ends when all hearts are lost.
  v_max := v_lesson.max_mistakes;
  if v_max > 0 and v_mistakes > v_max then raise exception 'too_many_mistakes' using errcode = '22023'; end if;
  if v_max > 0 and v_mistakes = v_max then
    v_status := 'failed';
  else
    if v_answered < v_graded then raise exception 'lesson_incomplete' using errcode = '22023'; end if;
    if v_incomplete_matching > 0 then raise exception 'matching_incomplete' using errcode = '22023'; end if;
  end if;
  v_score := round(100.0 * v_correct / v_graded, 2);   -- always out of ALL graded questions
  v_passed := v_status is null and v_answered = v_graded and v_score >= v_lesson.passing_score;
  v_status := case when v_passed then 'completed' else 'failed' end;

  if v_passed and v_lesson.xp_reward > 0 then
    insert into public.xp_transactions (user_id, source_type, source_id, amount, award_key, description)
    values (v_user, 'lesson', v_lesson_id, v_lesson.xp_reward, 'lesson:' || v_lesson_id::text || ':' || v_user::text,
            'Completed ' || v_lesson.title)
    on conflict (award_key) do nothing
    returning amount into v_xp;
    v_xp := coalesce(v_xp, 0);
  end if;
  v_first := v_passed and not v_was_completed;

  insert into public.user_progress as p (user_id, lesson_id, status, best_score, attempts_count, first_completed_at, last_played_at)
  values (v_user, v_lesson_id, case when v_passed then 'completed' else 'in_progress' end, v_score, 1,
          case when v_passed then now() end, now())
  on conflict (user_id, lesson_id) do update set
    status = case when p.status = 'completed' or excluded.status = 'completed' then 'completed' else 'in_progress' end,
    best_score = greatest(coalesce(p.best_score, 0), excluded.best_score),
    attempts_count = p.attempts_count + 1,
    first_completed_at = coalesce(p.first_completed_at, excluded.first_completed_at),
    last_played_at = now()
  returning best_score into v_best;

  select s.timezone into v_tz from public.user_settings s where s.user_id = v_user;
  if v_tz is null or not exists (select 1 from pg_catalog.pg_timezone_names z where z.name = v_tz) then v_tz := 'Asia/Beirut'; end if;
  v_today := (now() at time zone v_tz)::date;
  insert into public.streaks as s (user_id, current_streak, longest_streak, last_active_date) values (v_user, 1, 1, v_today)
  on conflict (user_id) do update set
    current_streak = case when s.last_active_date = v_today then s.current_streak
                          when s.last_active_date = v_today - 1 then s.current_streak + 1 else 1 end,
    longest_streak = greatest(s.longest_streak,
                     case when s.last_active_date = v_today then s.current_streak
                          when s.last_active_date = v_today - 1 then s.current_streak + 1 else 1 end),
    last_active_date = greatest(coalesce(s.last_active_date, v_today), v_today)
  returning current_streak into v_streak;

  update public.lesson_sessions set status = v_status, mistakes_used = v_mistakes, correct_answers = v_correct,
         total_answers = v_answered, score = v_score, xp_earned = v_xp, completed_at = now()
   where id = v_session;

  return jsonb_build_object(
    'session_id', v_session, 'status', v_status, 'passed', v_passed, 'score', v_score,
    'correct_answers', v_correct, 'graded_exercises', v_graded, 'answered', v_answered, 'mistakes', v_mistakes,
    'max_mistakes', v_max, 'passing_score', v_lesson.passing_score, 'xp_awarded', v_xp,
    'first_completion', v_first, 'current_streak', v_streak, 'best_score', v_best);
end;
$$;

comment on function public.submit_lesson(text, jsonb) is
  'Saves a lesson/quiz attempt atomically for auth.uid(). Grades camera results (consistency only: cannot prove a sign was performed), '
  'choice options and matching pairs on the server; hearts = lessons.max_mistakes; pass = all answered, mistakes < hearts, score >= passing_score; '
  'XP once per lesson (unique award_key); per-user advisory lock + 10 s rate limit.';

revoke all on function public.submit_lesson(text, jsonb) from public, anon;
grant execute on function public.submit_lesson(text, jsonb) to authenticated;

notify pgrst, 'reload schema';
