-- SUPERSEDED - never applied. Replaced by migrations/20261108222623_submit_lesson_v3.sql (live). Kept as history only. DO NOT RUN.
-- ======================================================================
-- Sawtak Beidak: public.submit_lesson — saves a finished lesson (progress, XP, streak) on the server.
-- REVIEW FIRST. NOT run automatically. Run 05_inspect_learning_schema.sql first and confirm the notes below.
--
-- WHY THIS IS NEEDED
--   The app can read units/lessons/exercises/progress, but nothing saves lesson completion yet, and the app
--   should NOT write progress or XP directly: with direct INSERT rights on xp_transactions/user_progress a
--   modified app could give itself unlimited XP or completed lessons. Instead the app calls this function with
--   only the option it picked for each question, and the server does the rest in ONE transaction:
--     1. checks the user is signed in (auth.uid()) and the lesson + its unit are published;
--     2. requires an answer for every question (exercise with options) of the lesson; ignores options that
--        don't belong to the exercise; grades with exercise_options.is_correct (the client's opinion is unused);
--     3. records a lesson_sessions row and one exercise_attempts row per answered question;
--     4. user_progress: one row per (user, lesson) -> status 'completed', best_score = highest score (0-100);
--     5. XP: lessons.xp_reward is added to xp_transactions ONLY on the first completion
--        (source_type 'lesson', source_id = lesson id), so replays never award XP twice;
--     6. streak: +1 when the last activity was yesterday (user_settings.timezone, default Asia/Beirut),
--        unchanged when already active today, reset to 1 otherwise; longest_streak kept;
--     7. returns {session_id, score, correct_answers, graded_exercises, xp_awarded, first_completion,
--        current_streak, best_score}.
--   A per-(user, lesson) advisory lock makes double taps / retries wait instead of creating duplicates, so
--   it works without needing a UNIQUE constraint on user_progress.
--
-- DECISIONS TO REVIEW BEFORE RUNNING
--   * A lesson counts as completed whatever the score (like replaying in Duolingo). For a pass mark,
--     e.g. 60%, only mark completed / award XP when v_score >= 60.
--   * Learn cards (exercises without options) aren't graded; a lesson with no questions scores 100.
--   * Badges are NOT awarded here (badges.criteria rules aren't defined yet).
--
-- WHAT IT DOES NOT CHANGE
--   No tables, columns, constraints, policies or existing rows. It only ADDS one function and grants
--   EXECUTE on it to signed-in users (not anon). SECURITY DEFINER is required to write tables users can't
--   write themselves; the function only ever acts on auth.uid()'s own rows, with search_path = ''.
--
-- STEP 0 stops (and changes nothing) if a required column is missing, a type is unexpected, the function
-- already exists, or a trigger on the progress tables might already award XP/streaks (it would double-count).

begin;

do $$
declare
  missing text;
  triggers text;
  lesson_id_type text;
  source_id_type text;
  last_active_type text;
begin
  select string_agg(req.t || '.' || req.c, ', ')
    into missing
  from (values
    ('units', 'id'), ('units', 'is_published'),
    ('lessons', 'id'), ('lessons', 'unit_id'), ('lessons', 'title'), ('lessons', 'is_published'), ('lessons', 'xp_reward'),
    ('exercises', 'id'), ('exercises', 'lesson_id'),
    ('exercise_options', 'id'), ('exercise_options', 'exercise_id'), ('exercise_options', 'is_correct'),
    ('lesson_sessions', 'id'), ('lesson_sessions', 'user_id'), ('lesson_sessions', 'lesson_id'),
    ('lesson_sessions', 'started_at'), ('lesson_sessions', 'completed_at'), ('lesson_sessions', 'status'),
    ('lesson_sessions', 'score'), ('lesson_sessions', 'correct_answers'), ('lesson_sessions', 'xp_earned'),
    ('exercise_attempts', 'session_id'), ('exercise_attempts', 'exercise_id'), ('exercise_attempts', 'selected_option_id'),
    ('exercise_attempts', 'is_correct'), ('exercise_attempts', 'attempted_at'),
    ('user_progress', 'user_id'), ('user_progress', 'lesson_id'), ('user_progress', 'status'),
    ('user_progress', 'best_score'), ('user_progress', 'updated_at'),
    ('xp_transactions', 'user_id'), ('xp_transactions', 'amount'), ('xp_transactions', 'source_type'),
    ('xp_transactions', 'source_id'), ('xp_transactions', 'description'),
    ('streaks', 'user_id'), ('streaks', 'current_streak'), ('streaks', 'longest_streak'), ('streaks', 'last_active_date'),
    ('user_settings', 'user_id'), ('user_settings', 'timezone')
  ) as req(t, c)
  where not exists (
    select 1 from information_schema.columns col
    where col.table_schema = 'public' and col.table_name = req.t and col.column_name = req.c
  );
  if missing is not null then
    raise exception 'Missing columns: %. Nothing was changed.', missing;
  end if;

  if exists (select 1 from pg_proc where pronamespace = 'public'::regnamespace and proname = 'submit_lesson') then
    raise exception 'public.submit_lesson already exists. Review it before replacing. Nothing was changed.';
  end if;

  -- Triggers that maintain updated_at are fine; anything else on these tables might already award XP/streaks.
  select string_agg(c.relname || '.' || t.tgname || ' -> ' || p.proname, ', ')
    into triggers
  from pg_trigger t
  join pg_class c on c.oid = t.tgrelid
  join pg_proc p on p.oid = t.tgfoid
  where c.relnamespace = 'public'::regnamespace and not t.tgisinternal
    and c.relname in ('lesson_sessions', 'exercise_attempts', 'user_progress', 'xp_transactions', 'streaks')
    and p.proname not ilike '%updated_at%';
  if triggers is not null then
    raise exception 'Triggers exist on progress tables (%). They may already award XP or streaks; send the 05_inspect_learning_schema.sql output so the function can be adjusted. Nothing was changed.', triggers;
  end if;

  select data_type into lesson_id_type from information_schema.columns
  where table_schema = 'public' and table_name = 'lessons' and column_name = 'id';
  select data_type into source_id_type from information_schema.columns
  where table_schema = 'public' and table_name = 'xp_transactions' and column_name = 'source_id';
  if source_id_type <> lesson_id_type and source_id_type not in ('text', 'character varying') then
    raise exception 'xp_transactions.source_id is % but lessons.id is %. Nothing was changed.', source_id_type, lesson_id_type;
  end if;

  select data_type into last_active_type from information_schema.columns
  where table_schema = 'public' and table_name = 'streaks' and column_name = 'last_active_date';
  if last_active_type <> 'date' then
    raise exception 'streaks.last_active_date is %, expected date. Nothing was changed.', last_active_type;
  end if;
end $$;

create function public.submit_lesson(p_lesson_id text, p_answers jsonb default '[]'::jsonb)
returns jsonb
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_user uuid := auth.uid();
  v_lesson public.lessons%rowtype;
  v_session_id public.lesson_sessions.id%type;
  v_graded int := 0;
  v_unanswered int := 0;
  v_correct int := 0;
  v_score numeric := 100;
  v_already_completed boolean;
  v_xp int := 0;
  v_best numeric;
  v_tz text;
  v_today date;
  v_streak public.streaks%rowtype;
  v_current int;
begin
  if v_user is null then
    raise exception 'not_authenticated' using errcode = '28000';
  end if;
  if p_lesson_id is null or btrim(p_lesson_id) = '' then
    raise exception 'lesson_required' using errcode = '22023';
  end if;
  p_answers := coalesce(p_answers, '[]'::jsonb);
  if jsonb_typeof(p_answers) <> 'array' or jsonb_array_length(p_answers) > 500 then
    raise exception 'invalid_answers' using errcode = '22023';
  end if;

  select l.* into v_lesson
  from public.lessons l
  join public.units u on u.id = l.unit_id
  where l.id::text = p_lesson_id and l.is_published and u.is_published;
  if not found then
    raise exception 'lesson_not_found' using errcode = 'P0002';
  end if;

  -- One submission at a time per user + lesson: retries / double taps wait here instead of duplicating.
  perform pg_advisory_xact_lock(hashtextextended(v_user::text || ':' || v_lesson.id::text, 0));

  -- Every question (exercise with options) must have a valid answer.
  select count(*),
         count(*) filter (where not exists (
           select 1
           from jsonb_array_elements(p_answers) a
           join public.exercise_options o on o.id::text = a ->> 'selected_option_id' and o.exercise_id = e.id
           where a ->> 'exercise_id' = e.id::text))
    into v_graded, v_unanswered
  from public.exercises e
  where e.lesson_id = v_lesson.id
    and exists (select 1 from public.exercise_options o where o.exercise_id = e.id);
  if v_unanswered > 0 then
    raise exception 'lesson_incomplete: % question(s) unanswered', v_unanswered using errcode = '22023';
  end if;

  insert into public.lesson_sessions (user_id, lesson_id, started_at, completed_at, status, score, correct_answers, xp_earned)
  values (v_user, v_lesson.id, now(), now(), 'completed', 0, 0, 0)
  returning id into v_session_id;

  -- One attempt per question: the first valid answer given for it.
  insert into public.exercise_attempts (session_id, exercise_id, selected_option_id, is_correct, attempted_at)
  select v_session_id, e.id, o.id, coalesce(o.is_correct, false), now()
  from public.exercises e
  join lateral (
    select a ->> 'selected_option_id' as option_id
    from jsonb_array_elements(p_answers) with ordinality as x(a, n)
    where a ->> 'exercise_id' = e.id::text
    order by n
    limit 1
  ) answer on true
  join public.exercise_options o on o.id::text = answer.option_id and o.exercise_id = e.id
  where e.lesson_id = v_lesson.id;

  select count(*) filter (where is_correct) into v_correct
  from public.exercise_attempts where session_id = v_session_id;
  if v_graded > 0 then
    v_score := round(100.0 * v_correct / v_graded, 2);
  end if;

  -- XP only on the first completion of this lesson.
  v_already_completed := exists (
    select 1 from public.user_progress p
    where p.user_id = v_user and p.lesson_id = v_lesson.id and p.status::text = 'completed');
  if not v_already_completed and not exists (
    select 1 from public.xp_transactions x
    where x.user_id = v_user and x.source_type::text = 'lesson' and x.source_id::text = v_lesson.id::text) then
    v_xp := greatest(coalesce(v_lesson.xp_reward, 0), 0);
    if v_xp > 0 then
      insert into public.xp_transactions (user_id, amount, source_type, source_id, description)
      values (v_user, v_xp, 'lesson', v_lesson.id, 'Completed lesson: ' || coalesce(v_lesson.title, ''));
    end if;
  end if;

  -- Progress: one row per user + lesson, keeping the best score.
  update public.user_progress
     set status = 'completed', best_score = greatest(coalesce(best_score, 0), v_score), updated_at = now()
   where user_id = v_user and lesson_id = v_lesson.id;
  if not found then
    insert into public.user_progress (user_id, lesson_id, status, best_score, updated_at)
    values (v_user, v_lesson.id, 'completed', v_score, now());
  end if;
  select max(best_score) into v_best
  from public.user_progress where user_id = v_user and lesson_id = v_lesson.id;

  -- Streak, by calendar day in the user's timezone.
  select timezone into v_tz from public.user_settings where user_id = v_user;
  if v_tz is null or not exists (select 1 from pg_catalog.pg_timezone_names where name = v_tz) then
    v_tz := 'Asia/Beirut';
  end if;
  v_today := (now() at time zone v_tz)::date;

  select * into v_streak from public.streaks where user_id = v_user for update;
  if not found then
    insert into public.streaks (user_id, current_streak, longest_streak, last_active_date)
    values (v_user, 1, 1, v_today);
    v_current := 1;
  elsif v_streak.last_active_date = v_today then
    v_current := coalesce(v_streak.current_streak, 1);
  else
    v_current := case when v_streak.last_active_date = v_today - 1 then coalesce(v_streak.current_streak, 0) + 1 else 1 end;
    update public.streaks
       set current_streak = v_current,
           longest_streak = greatest(coalesce(longest_streak, 0), v_current),
           last_active_date = v_today,
           updated_at = now()
     where user_id = v_user;
  end if;

  update public.lesson_sessions
     set score = v_score, correct_answers = v_correct, xp_earned = v_xp
   where id = v_session_id;

  return jsonb_build_object(
    'session_id', v_session_id::text,
    'score', v_score,
    'correct_answers', v_correct,
    'graded_exercises', v_graded,
    'xp_awarded', v_xp,
    'first_completion', not v_already_completed,
    'current_streak', v_current,
    'best_score', coalesce(v_best, v_score));
end;
$$;

revoke all on function public.submit_lesson(text, jsonb) from public, anon;
grant execute on function public.submit_lesson(text, jsonb) to authenticated;

commit;

-- Let the REST API see the new function right away.
notify pgrst, 'reload schema';

-- Check (read-only): should list submit_lesson(p_lesson_id text, p_answers jsonb) SECURITY DEFINER,
-- executable by authenticated only.
select p.proname, pg_get_function_identity_arguments(p.oid) as args, p.prosecdef as security_definer,
       has_function_privilege('authenticated', p.oid, 'EXECUTE') as authenticated_can_execute,
       has_function_privilege('anon', p.oid, 'EXECUTE') as anon_can_execute
from pg_proc p
where p.pronamespace = 'public'::regnamespace and p.proname = 'submit_lesson';
