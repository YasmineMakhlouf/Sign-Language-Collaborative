-- SUPERSEDED - an adjusted version was applied as migrations/20261108222328_recognition_metadata.sql (live). Kept as history only. DO NOT RUN.
-- ======================================================================
-- Sawtak Beidak: 11 — which recognition model checks each guided-sign exercise. REVIEW FIRST. NOT run automatically.
--
-- WHY
--   Live probe (2026-11-06): units, lessons, exercises and signs have NO field that names an AI model or the
--   expected class. lessons.lesson_type is 'learn' for Numbers 0–5, so it can't select a model, and the app must
--   not guess from titles. This adds explicit metadata:
--
--   public.recognition_models   one row per finalized model (key, package version, its classes, active flag).
--   exercises.recognition_model_key   which model checks the exercise (FK → recognition_models.key).
--   exercises.expected_label          the class the learner must sign ("0".."10" or a letter name like "ain").
--
--   Stored on EXERCISES (not lessons): the exercise is what gets checked and graded, a future review lesson may mix
--   numbers and letters, and the server-side grading in 13_submit_lesson_v2.sql needs both values per exercise.
--
-- WHAT IT CHANGES
--   Adds 1 table, 2 nullable columns, 1 validation trigger, 1 read policy. Existing rows are untouched until you run
--   STEP 3 yourself with the ids you confirmed in STEP 2. The app keeps working before and after (it reads the new
--   columns only when they exist).

-- =====================================================================================================
-- STEP 1 — schema (one transaction)
-- =====================================================================================================
begin;

do $$
begin
  if exists (select 1 from information_schema.columns
             where table_schema = 'public' and table_name = 'exercises'
               and column_name in ('recognition_model_key', 'expected_label')) then
    raise exception 'exercises already has recognition columns. Review before re-running. Nothing was changed.';
  end if;
  if to_regclass('public.recognition_models') is not null then
    raise exception 'public.recognition_models already exists. Nothing was changed.';
  end if;
end $$;

create table public.recognition_models (
  key          text primary key check (key ~ '^[a-z0-9_]+$'),
  version      text not null,
  classes      text[] not null check (cardinality(classes) > 0),
  is_active    boolean not null default true,
  description  text,
  created_at   timestamptz not null default now()
);

insert into public.recognition_models (key, version, classes, description) values
  ('numbers_v2_handcount', '1.0.0',
   array['0','1','2','3','4','5','6','7','8','9','10'],
   'LSL numbers 0-10, one or two hands; Unknown Level 2 + finger check + temporal smoothing (package numbers_v2_handcount_unknown_l2 1.0.0)'),
  ('alphabet_v2_combined', '1.0.0',
   array['ain','al','aleff','bb','dal','dha','dhad','fa','gaaf','ghain','ha','haa','jeem','kaaf','khaa','la','laam',
         'meem','nun','ra','saad','seen','sheen','ta','taa','thaa','thal','toot','waw','ya','zay'],
   'LSL alphabet, 31 letters; Unknown check + temporal smoothing (package alphabet_v2_combined_unknown_l2 1.0.0)');

alter table public.recognition_models enable row level security;
create policy "recognition_models_read" on public.recognition_models for select to authenticated using (true);
grant select on public.recognition_models to authenticated;

alter table public.exercises
  add column recognition_model_key text references public.recognition_models (key) on update cascade,
  add column expected_label text;

alter table public.exercises
  add constraint exercises_recognition_pair_check
  check ((recognition_model_key is null) = (expected_label is null));

-- expected_label must be one of the model's classes.
create function public.exercises_check_expected_label()
returns trigger
language plpgsql
set search_path = ''
as $$
begin
  if new.recognition_model_key is not null and not exists (
       select 1 from public.recognition_models m
       where m.key = new.recognition_model_key and new.expected_label = any (m.classes)) then
    raise exception 'expected_label % is not a class of %', new.expected_label, new.recognition_model_key
      using errcode = '23514';
  end if;
  return new;
end;
$$;

create trigger exercises_expected_label_valid
  before insert or update of recognition_model_key, expected_label on public.exercises
  for each row execute function public.exercises_check_expected_label();

commit;

notify pgrst, 'reload schema';

-- =====================================================================================================
-- STEP 2 — READ-ONLY preview: guided-sign exercises and what they currently say. Check every row by eye.
-- =====================================================================================================
select u.title as unit, l.title as lesson, l.id::text as lesson_id, e.id::text as exercise_id, e.sort_order,
       e.type, e.prompt, e.content::text as content, s.label as sign_label
from public.exercises e
join public.lessons l on l.id = e.lesson_id
join public.units u on u.id = l.unit_id
left join public.signs s on s.id = e.sign_id
where e.type::text = 'guided_sign'
order by u.sort_order, l.sort_order, e.sort_order;

-- =====================================================================================================
-- STEP 3 — fill the Numbers 0–5 exercises. Replace the placeholders with the exercise ids from STEP 2 and the
-- number each one teaches (as you confirmed in STEP 2), then run. One row per exercise; nothing is guessed.
-- =====================================================================================================
-- begin;
-- update public.exercises e
--    set recognition_model_key = 'numbers_v2_handcount', expected_label = v.label
--   from (values
--     ('<exercise id for 0>', '0'),
--     ('<exercise id for 1>', '1'),
--     ('<exercise id for 2>', '2'),
--     ('<exercise id for 3>', '3'),
--     ('<exercise id for 4>', '4'),
--     ('<exercise id for 5>', '5')
--   ) as v(id, label)
--  where e.id::text = v.id;
-- -- Expect exactly 6 rows updated; otherwise ROLLBACK instead of COMMIT.
-- commit;

-- Check (read-only)
-- select e.id::text, e.sort_order, e.recognition_model_key, e.expected_label from public.exercises e
-- where e.recognition_model_key is not null order by e.lesson_id, e.sort_order;
