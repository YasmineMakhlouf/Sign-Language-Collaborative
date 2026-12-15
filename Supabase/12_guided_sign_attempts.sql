-- NOT APPLIED (not needed) - exercise_attempts.answer_data already stores recognition results and matching pairs. Kept as history only. DO NOT RUN.
-- ======================================================================
-- Sawtak Beidak: 12 — record guided-sign attempts and expose the learner's mistakes. REVIEW FIRST. NOT run automatically.
-- Requires 11_recognition_metadata.sql.
--
-- WHY
--   exercise_attempts (live: id, session_id, exercise_id, selected_option_id, is_correct, attempted_at) can only
--   store a chosen option. Guided-sign exercises need what the on-device recognizer reported, so the server can
--   grade it (13_submit_lesson_v2.sql) and the app can show mistakes later.
--
-- WHAT IT CHANGES
--   exercise_attempts: + recognition_model_key, model_version, recognized_label, recognition_confidence.
--     selected_option_id becomes nullable if it isn't already (a sign attempt has no option).
--     A row is either an option attempt or a sign attempt, never both.
--   view public.my_mistakes: the signed-in learner's exercises whose LATEST attempt was wrong.
--     Only confidently recognized WRONG signs and wrong options are mistakes; Unknown / no hand are never stored as
--     attempts at all (the app doesn't submit them).
--   SELECT policy so learners can read their own attempts (only if exercise_attempts has no SELECT policy yet).
--   No existing rows are changed. Writes still happen ONLY through submit_lesson (security definer).

begin;

do $$
begin
  if to_regclass('public.recognition_models') is null then
    raise exception 'Run 11_recognition_metadata.sql first. Nothing was changed.';
  end if;
  if exists (select 1 from information_schema.columns
             where table_schema = 'public' and table_name = 'exercise_attempts' and column_name = 'recognized_label') then
    raise exception 'exercise_attempts already has recognition columns. Nothing was changed.';
  end if;
end $$;

alter table public.exercise_attempts
  add column recognition_model_key text references public.recognition_models (key) on update cascade,
  add column model_version text,
  add column recognized_label text,
  add column recognition_confidence real check (recognition_confidence is null or (recognition_confidence >= 0 and recognition_confidence <= 1));

do $$
begin
  if exists (select 1 from information_schema.columns
             where table_schema = 'public' and table_name = 'exercise_attempts'
               and column_name = 'selected_option_id' and is_nullable = 'NO') then
    alter table public.exercise_attempts alter column selected_option_id drop not null;
  end if;
end $$;

alter table public.exercise_attempts
  add constraint exercise_attempts_kind_check
  check (not (selected_option_id is not null and recognition_model_key is not null)),
  add constraint exercise_attempts_sign_fields_check
  check ((recognition_model_key is null) = (recognized_label is null));

-- Own attempts are readable (through the session's owner). Added only when no SELECT policy exists.
do $$
begin
  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'exercise_attempts' and cmd in ('SELECT', 'ALL')) then
    execute $p$create policy "exercise_attempts_read_own" on public.exercise_attempts for select to authenticated
      using (exists (select 1 from public.lesson_sessions s where s.id = session_id and s.user_id = auth.uid()))$p$;
  end if;
  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'lesson_sessions' and cmd in ('SELECT', 'ALL')) then
    execute $p$create policy "lesson_sessions_read_own" on public.lesson_sessions for select to authenticated
      using (user_id = auth.uid())$p$;
  end if;
end $$;
grant select on public.exercise_attempts, public.lesson_sessions to authenticated;

-- The learner's current mistakes: exercises whose most recent attempt was wrong. security_invoker → RLS of the caller.
create view public.my_mistakes with (security_invoker = true) as
select distinct on (a.exercise_id)
       a.exercise_id,
       s.lesson_id,
       e.recognition_model_key,
       e.expected_label,
       a.recognized_label,
       a.selected_option_id,
       a.attempted_at as last_attempt_at
from public.exercise_attempts a
join public.lesson_sessions s on s.id = a.session_id
join public.exercises e on e.id = a.exercise_id
where s.user_id = auth.uid()
order by a.exercise_id, a.attempted_at desc
;
-- Keep only rows whose latest attempt is wrong (done in a second view so DISTINCT ON picks the latest first).
create view public.my_open_mistakes with (security_invoker = true) as
select m.* from public.my_mistakes m
where exists (select 1 from public.exercise_attempts a
              join public.lesson_sessions s on s.id = a.session_id
              where a.exercise_id = m.exercise_id and s.user_id = auth.uid()
                and a.attempted_at = m.last_attempt_at and a.is_correct = false);
grant select on public.my_mistakes, public.my_open_mistakes to authenticated;

commit;

notify pgrst, 'reload schema';

-- Check (read-only)
select column_name, data_type, is_nullable from information_schema.columns
where table_schema = 'public' and table_name = 'exercise_attempts' order by ordinal_position;
