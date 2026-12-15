-- SUPERSEDED - never applied. Replaced by migrations/20261108222623_submit_lesson_v3.sql (live). Kept as history only. DO NOT RUN.
-- ======================================================================
-- Sawtak Beidak: 13 — public.submit_lesson (v2): saves a finished lesson with correct guided-sign grading.
-- REVIEW FIRST. NOT run automatically. REPLACES the never-installed 07_submit_lesson_function.sql — do NOT run 07.
-- Requires 11_recognition_metadata.sql and 12_guided_sign_attempts.sql.
--
-- WHAT WAS WRONG WITH 07
--   07 graded only exercises WITH OPTIONS. Guided-sign exercises have no options, so a lesson made only of guided
--   signs had 0 graded items, scored 100 and awarded XP even if the learner never produced one recognized sign.
--
-- WHAT v2 DOES, in one transaction, for auth.uid() only
--   1. Lesson and unit must be published, and the lesson must be UNLOCKED for this learner: completed before, or the
--      first lesson, or the previous published lesson (unit sort_order, unit id, lesson sort_order, lesson id — the
--      same order as the app's RoadmapRules) is completed. A modified app can't skip ahead.
--   2. Graded items:
--        option exercise   (has exercise_options)        → correct iff the chosen option's is_correct.
--        sign exercise     (has recognition_model_key)   → correct iff the app reports, for that exercise, a result
--                          with model_key = the exercise's key, model_version = recognition_models.version,
--                          recognized_label = expected_label and confidence >= 0.6 (the packages' own minimum).
--        learn card        (neither)                     → not graded.
--      Every option exercise needs an answer. A sign exercise without a matching result counts as not yet correct
--      (skipping is allowed, it just isn't credited). Unknown / no hand / uncertain are never sent, never mistakes.
--   3. Records lesson_sessions + one exercise_attempts row per graded item that has an answer/result.
--   4. Completion: graded > 0 and score >= lessons.passing_score (default 0 when null). A lesson with NO graded
--      items can't be completed through this function (so no XP without at least one verified answer or sign).
--   5. XP (lessons.xp_reward) only on the FIRST completion; replays never award XP twice.
--   6. user_progress: one row per (user, lesson); best score kept; status 'completed' only when passed.
--      A failed attempt records 'in_progress' (if no better status exists) so the attempt still shows.
--   7. Streak: +1 when the last active day was yesterday (user_settings.timezone, default Asia/Beirut), unchanged if
--      already active today, else 1. Updated on every submission (practice counts as activity).
--   8. Abuse limits: at most one submission per lesson per 10 seconds; at most 500 answers / results.
--
-- HONEST LIMITATION
--   Recognition runs on the phone. The server can check that a reported result is consistent (right model, right
--   version, right class, plausible confidence, lesson unlocked, XP once) but it cannot prove the camera saw the
--   sign. A modified app could still report fake recognitions. Mitigations here: XP is bounded per lesson and only
--   once, lessons unlock in order, and attempts are logged for review.

begin;

do $$
declare
  missing text;
begin
  select string_agg(req.t || '.' || req.c, ', ') into missing
  from (values
    ('units','id'), ('units','is_published'), ('units','sort_order'),
    ('lessons','id'), ('lessons','unit_id'), ('lessons','is_published'), ('lessons','sort_order'), ('lessons','xp_reward'),
    ('lessons','passing_score'), ('lessons','title'),
    ('exercises','id'), ('exercises','lesson_id'), ('exercises','recognition_model_key'), ('exercises','expected_label'),
    ('exercise_options','id'), ('exercise_options','exercise_id'), ('exercise_options','is_correct'),
    ('recognition_models','key'), ('recognition_models','version'),
    ('lesson_sessions','id'), ('lesson_sessions','user_id'), ('lesson_sessions','lesson_id'), ('lesson_sessions','started_at'),
    ('lesson_sessions','completed_at'), ('lesson_sessions','status'), ('lesson_sessions','score'),
    ('lesson_sessions','correct_answers'), ('lesson_sessions','xp_earned'),
    ('exercise_attempts','session_id'), ('exercise_attempts','exercise_id'), ('exercise_attempts','selected_option_id'),
    ('exercise_attempts','is_correct'), ('exercise_attempts','attempted_at'), ('exercise_attempts','recognition_model_key'),
    ('exercise_attempts','model_version'), ('exercise_attempts','recognized_label'), ('exercise_attempts','recognition_confidence'),
    ('user_progress','user_id'), ('user_progress','lesson_id'), ('user_progress','status'), ('user_progress','best_score'),
    ('user_progress','updated_at'),
    ('xp_transactions','user_id'), ('xp_transactions','amount'), ('xp_transactions','source_type'),
    ('xp_transactions','source_id'), ('xp_transactions','description'),
    ('streaks','user_id'), ('streaks','current_streak'), ('streaks','longest_streak'), ('streaks','last_active_date'),
    ('user_settings','user_id'), ('user_settings','timezone')
  ) as req(t, c)
  where not exists (select 1 from information_schema.columns col
                    where col.table_schema = 'public' and col.table_name = req.t and col.column_name = req.c);
  if missing is not null then
    raise exception 'Missing columns: %. Run 11 and 12 first. Nothing was changed.', missing;
  end if;
  if exists (select 1 from pg_proc where pronamespace = 'public'::regnamespace and proname = 'submit_lesson') then
    raise exception 'public.submit_lesson already exists (was 07 installed?). Review it before replacing. Nothing was changed.';
  end if;
  if exists (select 1 from pg_trigger t join pg_class c on c.oid = t.tgrelid join pg_proc p on p.oid = t.tgfoid
             where c.relnamespace = 'public'::regnamespace and not t.tgisinternal
               and c.relname in ('lesson_sessions','exercise_attempts','user_progress','xp_transactions','streaks')
               and p.proname not ilike '%updated_at%') then
    raise exception 'Triggers exist on progress tables; they may already award XP/streaks. Send 05 output first. Nothing was changed.';
  end if;
end $$;

create function public.submit_lesson(p_lesson_id text, p_answers jsonb default '[]'::jsonb, p_signs jsonb default '[]'::jsonb)
returns jsonb
language plpgsql
security definer
set search_path = ''
as $$
declare
  c_min_confidence constant real := 0.6;
  v_user uuid := auth.uid();
  v_lesson public.lessons%rowtype;
  v_prev_id text;
  v_session_id public.lesson_sessions.id%type;
  v_graded int := 0;
  v_unanswered int := 0;
  v_correct int := 0;
  v_score numeric := 0;
  v_pass numeric;
  v_passed boolean;
  v_already_completed boolean;
  v_xp int := 0;
  v_best numeric;
  v_tz text;
  v_today date;
  v_streak public.streaks%rowtype;
  v_current int;
begin
  if v_user is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if p_lesson_id is null or btrim(p_lesson_id) = '' then raise exception 'lesson_required' using errcode = '22023'; end if;
  p_answers := coalesce(p_answers, '[]'::jsonb);
  p_signs := coalesce(p_signs, '[]'::jsonb);
  if jsonb_typeof(p_answers) <> 'array' or jsonb_typeof(p_signs) <> 'array'
     or jsonb_array_length(p_answers) > 500 or jsonb_array_length(p_signs) > 500 then
    raise exception 'invalid_answers' using errcode = '22023';
  end if;

  select l.* into v_lesson
  from public.lessons l join public.units u on u.id = l.unit_id
  where l.id::text = p_lesson_id and l.is_published and u.is_published;
  if not found then raise exception 'lesson_not_found' using errcode = 'P0002'; end if;

  perform pg_advisory_xact_lock(hashtextextended(v_user::text || ':' || v_lesson.id::text, 0));

  -- 8. one submission per lesson per 10 s
  if exists (select 1 from public.lesson_sessions s
             where s.user_id = v_user and s.lesson_id = v_lesson.id and s.completed_at > now() - interval '10 seconds') then
    raise exception 'too_many_submissions' using errcode = '54000';
  end if;

  -- 1. unlocked? (same order as the app's RoadmapRules)
  v_already_completed := exists (select 1 from public.user_progress p
                                 where p.user_id = v_user and p.lesson_id = v_lesson.id and p.status::text = 'completed');
  if not v_already_completed then
    select prev_id into v_prev_id from (
      select l.id::text as id,
             lag(l.id::text) over (order by u.sort_order nulls last, u.id::text collate "C", l.sort_order nulls last, l.id::text collate "C") as prev_id
      from public.lessons l join public.units u on u.id = l.unit_id
      where l.is_published and u.is_published) ordered
    where ordered.id = v_lesson.id::text;
    if v_prev_id is not null and not exists (
         select 1 from public.user_progress p
         where p.user_id = v_user and p.lesson_id::text = v_prev_id and p.status::text = 'completed') then
      raise exception 'lesson_locked' using errcode = '42501';
    end if;
  end if;

  -- 2. every option exercise must be answered with one of its own options
  select count(*) filter (where not exists (
           select 1 from jsonb_array_elements(p_answers) a
           join public.exercise_options o on o.id::text = a ->> 'selected_option_id' and o.exercise_id = e.id
           where a ->> 'exercise_id' = e.id::text))
    into v_unanswered
  from public.exercises e
  where e.lesson_id = v_lesson.id and exists (select 1 from public.exercise_options o where o.exercise_id = e.id);
  if v_unanswered > 0 then
    raise exception 'lesson_incomplete: % question(s) unanswered', v_unanswered using errcode = '22023';
  end if;

  select count(*) into v_graded
  from public.exercises e
  where e.lesson_id = v_lesson.id
    and (e.recognition_model_key is not null or exists (select 1 from public.exercise_options o where o.exercise_id = e.id));

  insert into public.lesson_sessions (user_id, lesson_id, started_at, completed_at, status, score, correct_answers, xp_earned)
  values (v_user, v_lesson.id, now(), now(), 'completed', 0, 0, 0)
  returning id into v_session_id;

  -- 3a. option attempts: first valid answer per exercise
  insert into public.exercise_attempts (session_id, exercise_id, selected_option_id, is_correct, attempted_at)
  select v_session_id, e.id, o.id, coalesce(o.is_correct, false), now()
  from public.exercises e
  join lateral (
    select a ->> 'selected_option_id' as option_id
    from jsonb_array_elements(p_answers) with ordinality as x(a, n)
    where a ->> 'exercise_id' = e.id::text order by n limit 1) answer on true
  join public.exercise_options o on o.id::text = answer.option_id and o.exercise_id = e.id
  where e.lesson_id = v_lesson.id;

  -- 3b. sign attempts: per sign exercise, a correct consistent result if one was reported, else the first result
  insert into public.exercise_attempts (session_id, exercise_id, is_correct, attempted_at,
                                        recognition_model_key, model_version, recognized_label, recognition_confidence)
  select v_session_id, e.id, r.ok, now(), e.recognition_model_key, r.model_version, r.label, r.confidence
  from public.exercises e
  join public.recognition_models m on m.key = e.recognition_model_key
  join lateral (
    select s ->> 'model_version' as model_version,
           left(s ->> 'recognized_label', 40) as label,
           least(greatest(coalesce((s ->> 'confidence')::real, 0), 0), 1) as confidence,
           coalesce(s ->> 'model_key' = e.recognition_model_key
            and s ->> 'model_version' = m.version
            and s ->> 'recognized_label' = e.expected_label
            and coalesce((s ->> 'confidence')::real, 0) >= c_min_confidence, false) as ok
    from jsonb_array_elements(p_signs) with ordinality as x(s, n)
    where s ->> 'exercise_id' = e.id::text
      and s ->> 'model_key' = e.recognition_model_key
      and s ->> 'recognized_label' = any (m.classes)
    order by 4 desc, n
    limit 1) r on true
  where e.lesson_id = v_lesson.id and e.recognition_model_key is not null;

  select count(*) filter (where is_correct) into v_correct from public.exercise_attempts where session_id = v_session_id;

  -- 4. pass?
  v_pass := coalesce(v_lesson.passing_score, 0);
  if v_graded > 0 then v_score := round(100.0 * v_correct / v_graded, 2); end if;
  v_passed := v_graded > 0 and v_score >= v_pass;

  -- 5. XP only on the first completion
  if v_passed and not v_already_completed and not exists (
       select 1 from public.xp_transactions x
       where x.user_id = v_user and x.source_type::text = 'lesson' and x.source_id::text = v_lesson.id::text) then
    v_xp := greatest(coalesce(v_lesson.xp_reward, 0), 0);
    if v_xp > 0 then
      insert into public.xp_transactions (user_id, amount, source_type, source_id, description)
      values (v_user, v_xp, 'lesson', v_lesson.id, 'Completed lesson: ' || coalesce(v_lesson.title, ''));
    end if;
  end if;

  -- 6. progress
  update public.user_progress
     set status = case when v_passed or status::text = 'completed' then 'completed' else 'in_progress' end,
         best_score = greatest(coalesce(best_score, 0), v_score),
         updated_at = now()
   where user_id = v_user and lesson_id = v_lesson.id;
  if not found then
    insert into public.user_progress (user_id, lesson_id, status, best_score, updated_at)
    values (v_user, v_lesson.id, case when v_passed then 'completed' else 'in_progress' end, v_score, now());
  end if;
  select max(best_score) into v_best from public.user_progress where user_id = v_user and lesson_id = v_lesson.id;

  -- 7. streak
  select timezone into v_tz from public.user_settings where user_id = v_user;
  if v_tz is null or not exists (select 1 from pg_catalog.pg_timezone_names where name = v_tz) then v_tz := 'Asia/Beirut'; end if;
  v_today := (now() at time zone v_tz)::date;
  select * into v_streak from public.streaks where user_id = v_user for update;
  if not found then
    insert into public.streaks (user_id, current_streak, longest_streak, last_active_date) values (v_user, 1, 1, v_today);
    v_current := 1;
  elsif v_streak.last_active_date = v_today then
    v_current := coalesce(v_streak.current_streak, 1);
  else
    v_current := case when v_streak.last_active_date = v_today - 1 then coalesce(v_streak.current_streak, 0) + 1 else 1 end;
    update public.streaks
       set current_streak = v_current, longest_streak = greatest(coalesce(longest_streak, 0), v_current),
           last_active_date = v_today, updated_at = now()
     where user_id = v_user;
  end if;

  update public.lesson_sessions
     set score = v_score, correct_answers = v_correct, xp_earned = v_xp,
         status = case when v_passed then 'completed' else 'failed' end
   where id = v_session_id;

  return jsonb_build_object(
    'session_id', v_session_id::text,
    'score', v_score,
    'passed', v_passed,
    'passing_score', v_pass,
    'correct_answers', v_correct,
    'graded_exercises', v_graded,
    'xp_awarded', v_xp,
    'first_completion', v_passed and not v_already_completed,
    'current_streak', v_current,
    'best_score', coalesce(v_best, v_score));
end;
$$;

revoke all on function public.submit_lesson(text, jsonb, jsonb) from public, anon;
grant execute on function public.submit_lesson(text, jsonb, jsonb) to authenticated;

commit;

notify pgrst, 'reload schema';

-- NOTE: lesson_sessions.status gets 'failed' for a non-passing attempt. If 05 shows a CHECK constraint or enum on
-- lesson_sessions.status that doesn't allow 'failed', resolve that first; the function will be adjusted (not the table).

-- Check (read-only)
select p.proname, pg_get_function_identity_arguments(p.oid) as args, p.prosecdef as security_definer,
       has_function_privilege('authenticated', p.oid, 'EXECUTE') as authenticated_can_execute,
       has_function_privilege('anon', p.oid, 'EXECUTE') as anon_can_execute
from pg_proc p where p.pronamespace = 'public'::regnamespace and p.proname = 'submit_lesson';
