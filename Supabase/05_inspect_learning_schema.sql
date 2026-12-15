-- Sawtak Beidak: READ-ONLY inspection of the learning tables (units -> lessons -> exercises) and progress tables.
-- Changes nothing. Run in Supabase Dashboard > SQL Editor and review the full result grid (CSV export is fine).
-- It contains no emails, passwords or tokens (user ids are shortened).
--
-- Why: the app now reads units/lessons/exercises and will save lesson completion through
-- 07_submit_lesson_function.sql. Before installing that, these results confirm the column types,
-- constraints, RLS policies and triggers it relies on, and show the current Numbers content.
--
--   A  columns (type, nullability, default)      for every learning/progress table
--   B  constraints (PK, FK, UNIQUE, CHECK)        e.g. allowed exercises.type / status values
--   C  enum types
--   D  RLS enabled + policies                     can signed-in users read content / write progress?
--   E  table privileges for anon / authenticated
--   F  triggers on these tables                   would anything double-award XP or streaks?
--   G  public functions                           existing RPCs (e.g. XP / streak helpers)
--   H  storage buckets                            where lesson media / sign videos live
--   I  row counts
--   J  exercise types in use
--   K  NUMBERS unit content                       units -> lessons -> exercises -> options (+ sign label)
--   L  data health                                problems the app would skip or that break progress

with
tbl(name) as (
  values ('units'), ('lessons'), ('exercises'), ('exercise_options'), ('signs'), ('lesson_sessions'),
         ('exercise_attempts'), ('user_progress'), ('xp_transactions'), ('streaks'), ('badges'),
         ('user_badges'), ('user_settings'), ('notifications')
),
a_cols as (
  select 'A col' as s, c.table_name::text || '.' || c.column_name::text as item,
         left(case when c.data_type = 'USER-DEFINED' then c.udt_name::text else c.data_type::text end
              || case when c.is_nullable = 'NO' then ' NOT NULL' else '' end
              || coalesce(' DEFAULT ' || c.column_default::text, ''), 160) as detail
  from information_schema.columns c join tbl on tbl.name = c.table_name
  where c.table_schema = 'public'
),
b_cons as (
  select 'B con', conrelid::regclass::text || '.' || conname::text, left(pg_get_constraintdef(oid), 200)
  from pg_constraint
  where connamespace = 'public'::regnamespace and conrelid::regclass::text in (select name from tbl)
),
b_uidx as (
  select 'B unique index', tablename::text || '.' || indexname::text, left(indexdef, 200)
  from pg_indexes
  where schemaname = 'public' and indexdef ilike 'create unique%' and tablename in (select name from tbl)
),
c_enums as (
  select 'C enum', t.typname::text, string_agg(e.enumlabel::text, ', ' order by e.enumsortorder)
  from pg_type t join pg_enum e on e.enumtypid = t.oid
  where t.typnamespace = 'public'::regnamespace
  group by t.typname
),
d_rls as (
  select 'D rls', relname::text, 'enabled=' || relrowsecurity || ' forced=' || relforcerowsecurity
  from pg_class
  where relnamespace = 'public'::regnamespace and relkind = 'r' and relname in (select name from tbl)
),
d_pol as (
  select 'D policy', tablename::text || '.' || policyname::text,
         left(cmd || ' to ' || array_to_string(roles::text[], ',') || ' USING (' || coalesce(qual, '') ||
              ') CHECK (' || coalesce(with_check, '') || ')', 250)
  from pg_policies where schemaname = 'public' and tablename in (select name from tbl)
),
e_priv as (
  select 'E privilege', table_name::text || ' ' || grantee::text,
         string_agg(privilege_type::text, ', ' order by privilege_type::text)
  from information_schema.role_table_grants
  where table_schema = 'public' and grantee in ('anon', 'authenticated') and table_name in (select name from tbl)
  group by table_name, grantee
),
f_trg as (
  select 'F trigger', c.relname::text || '.' || t.tgname::text,
         left(p.proname::text || '()  ' || regexp_replace(p.prosrc, '\s+', ' ', 'g'), 250)
  from pg_trigger t
  join pg_class c on c.oid = t.tgrelid
  join pg_proc p on p.oid = t.tgfoid
  where c.relnamespace = 'public'::regnamespace and not t.tgisinternal and c.relname in (select name from tbl)
),
g_fn as (
  select 'G function', p.proname::text || '(' || pg_get_function_identity_arguments(p.oid) || ')',
         'returns ' || pg_get_function_result(p.oid) || case when p.prosecdef then '  SECURITY DEFINER' else '' end
  from pg_proc p
  where p.pronamespace = 'public'::regnamespace and p.prokind = 'f'
),
h_buckets as (
  select 'H bucket', id::text,
         'public=' || public || ' size_limit=' || coalesce(file_size_limit::text, '-')
           || ' mime=' || coalesce(array_to_string(allowed_mime_types, ','), '-')
           || ' files=' || (select count(*) from storage.objects o where o.bucket_id = b.id)
  from storage.buckets b
),
i_counts as (
  select 'I rows', 'units (published / all)', (select count(*) filter (where is_published) || ' / ' || count(*) from public.units)
  union all select 'I rows', 'lessons (published / all)', (select count(*) filter (where is_published) || ' / ' || count(*) from public.lessons)
  union all select 'I rows', 'exercises', (select count(*)::text from public.exercises)
  union all select 'I rows', 'exercise_options', (select count(*)::text from public.exercise_options)
  union all select 'I rows', 'signs', (select count(*)::text from public.signs)
  union all select 'I rows', 'lesson_sessions', (select count(*)::text from public.lesson_sessions)
  union all select 'I rows', 'user_progress', (select count(*)::text from public.user_progress)
  union all select 'I rows', 'xp_transactions', (select count(*)::text from public.xp_transactions)
),
j_types as (
  select 'J exercise type', coalesce(e.type::text, '(null)'),
         count(*) || ' exercise(s), ' || count(*) filter (where exists (select 1 from public.exercise_options o where o.exercise_id = e.id))
           || ' with options'
  from public.exercises e group by e.type
),
k_numbers as (
  select 'K numbers' as s,
         lpad(coalesce(u.sort_order::text, '?'), 3, '0') || '.' || lpad(coalesce(l.sort_order::text, '?'), 3, '0') || '.'
           || lpad(coalesce(e.sort_order::text, '?'), 3, '0') as item,
         left('unit="' || u.title || '" pub=' || u.is_published
           || ' | lesson="' || coalesce(l.title, '(no lessons)') || '" pub=' || coalesce(l.is_published::text, '-')
           || ' xp=' || coalesce(l.xp_reward::text, '-') || ' type=' || coalesce(l.lesson_type::text, '-')
           || ' | ex type=' || coalesce(e.type::text, '-') || ' prompt="' || coalesce(e.prompt, '') || '"'
           || ' sign=' || coalesce(sg.label, '-') || ' media=' || coalesce(e.media_path, '-')
           || ' options=' || coalesce((select string_agg(coalesce(o.option_text, o.media_path, '?')
                                                         || case when o.is_correct then '*' else '' end, ' | ' order by o.sort_order)
                                       from public.exercise_options o where o.exercise_id = e.id), '-')
           || ' content=' || coalesce(left(e.content::text, 80), '-'), 400)
  from public.units u
  left join public.lessons l on l.unit_id = u.id
  left join public.exercises e on e.lesson_id = l.id
  left join public.signs sg on sg.id = e.sign_id
  where u.title ilike '%number%'
),
l_health as (
  select 'L health', 'published lessons with no exercises',
         coalesce(string_agg(l.title, ', '), 'none')
  from public.lessons l
  where l.is_published and not exists (select 1 from public.exercises e where e.lesson_id = l.id)
  union all
  select 'L health', 'exercises with options but no correct option',
         count(*)::text
  from public.exercises e
  where exists (select 1 from public.exercise_options o where o.exercise_id = e.id)
    and not exists (select 1 from public.exercise_options o where o.exercise_id = e.id and o.is_correct)
  union all
  select 'L health', 'exercises with exactly 1 option', count(*)::text
  from public.exercises e
  where (select count(*) from public.exercise_options o where o.exercise_id = e.id) = 1
  union all
  select 'L health', 'exercises with more than 1 correct option', count(*)::text
  from public.exercises e
  where (select count(*) from public.exercise_options o where o.exercise_id = e.id and o.is_correct) > 1
  union all
  select 'L health', 'duplicate sort_order inside a lesson', count(*)::text
  from (select lesson_id, sort_order from public.exercises group by 1, 2 having count(*) > 1) d
  union all
  select 'L health', 'units / lessons with null sort_order',
         (select count(*) from public.units where sort_order is null) || ' / ' || (select count(*) from public.lessons where sort_order is null)
  union all
  select 'L health', 'duplicate user_progress (user, lesson) pairs', count(*)::text
  from (select user_id, lesson_id from public.user_progress group by 1, 2 having count(*) > 1) d
  union all
  select 'L health', 'user_progress status values', coalesce(string_agg(distinct status::text, ', '), '-')
  from public.user_progress
  union all
  select 'L health', 'lesson_sessions status values', coalesce(string_agg(distinct status::text, ', '), '-')
  from public.lesson_sessions
  union all
  select 'L health', 'xp_transactions source_type values', coalesce(string_agg(distinct source_type::text, ', '), '-')
  from public.xp_transactions
  union all
  select 'L health', 'best_score range (min..max)', coalesce(min(best_score)::text || '..' || max(best_score)::text, 'no scores')
  from public.user_progress
)
select * from (
  select * from a_cols
  union all select * from b_cons
  union all select * from b_uidx
  union all select * from c_enums
  union all select * from d_rls
  union all select * from d_pol
  union all select * from e_priv
  union all select * from f_trg
  union all select * from g_fn
  union all select * from h_buckets
  union all select * from i_counts
  union all select * from j_types
  union all select * from k_numbers
  union all select * from l_health
) report
order by 1, 2;
