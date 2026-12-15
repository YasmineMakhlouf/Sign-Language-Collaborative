-- Sawtak Beidak: let signed-in users READ published learning content. REVIEW FIRST. NOT run automatically.
--
-- ONLY NEEDED IF section D of 05_inspect_learning_schema.sql shows NO SELECT policy for `authenticated` on one of:
--   units, lessons, exercises, exercise_options, signs
-- (symptom in the app: "[Roadmap] No published units are visible…" while units ARE published, or the
-- integration check reports 0 units/lessons/exercises).
--
-- What it adds, per table, and only when that table has no SELECT policy yet:
--   units             published units
--   lessons           published lessons of published units
--   exercises         exercises of those lessons
--   exercise_options  options of those exercises (including is_correct: used for instant feedback; the
--                     submit_lesson function grades on the server anyway)
--   signs             all signs (dictionary data, no personal information)
-- Read-only: no INSERT/UPDATE/DELETE is granted. anon (signed-out) still sees nothing.
-- If you'd rather hide is_correct from the app, say so: the app already falls back to server-only grading.

begin;

do $$
begin
  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'units' and cmd in ('SELECT', 'ALL')) then
    create policy "units_read_published" on public.units for select to authenticated
      using (is_published);
  end if;

  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'lessons' and cmd in ('SELECT', 'ALL')) then
    create policy "lessons_read_published" on public.lessons for select to authenticated
      using (is_published and exists (select 1 from public.units u where u.id = unit_id and u.is_published));
  end if;

  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'exercises' and cmd in ('SELECT', 'ALL')) then
    create policy "exercises_read_published" on public.exercises for select to authenticated
      using (exists (select 1 from public.lessons l join public.units u on u.id = l.unit_id
                     where l.id = lesson_id and l.is_published and u.is_published));
  end if;

  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'exercise_options' and cmd in ('SELECT', 'ALL')) then
    create policy "exercise_options_read_published" on public.exercise_options for select to authenticated
      using (exists (select 1 from public.exercises e
                     join public.lessons l on l.id = e.lesson_id
                     join public.units u on u.id = l.unit_id
                     where e.id = exercise_id and l.is_published and u.is_published));
  end if;

  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'signs' and cmd in ('SELECT', 'ALL')) then
    create policy "signs_read_authenticated" on public.signs for select to authenticated using (true);
  end if;
end $$;

grant select on public.units, public.lessons, public.exercises, public.exercise_options, public.signs to authenticated;

commit;

-- Check (read-only)
select tablename, policyname, cmd, roles::text, qual
from pg_policies
where schemaname = 'public' and tablename in ('units', 'lessons', 'exercises', 'exercise_options', 'signs')
order by tablename, policyname;
