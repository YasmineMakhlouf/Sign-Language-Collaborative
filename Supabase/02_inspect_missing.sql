-- Sawtak Beidak: SMALL read-only follow-up to 01_inspect_profile_features.sql (changes nothing).
-- Only the parts the Profile screen still needs; long values are shortened so the result fits in a message.

with
cols as (
  select '1 col' as s, table_name::text || '.' || column_name::text as item,
         left(case when data_type = 'USER-DEFINED' then udt_name::text else data_type::text end
              || case when is_nullable = 'NO' then ' NN' else '' end
              || coalesce(' =' || column_default::text, ''), 60) as detail
  from information_schema.columns
  where table_schema = 'public' and table_name in ('user_progress', 'xp_transactions', 'user_settings')
),
cons as (
  select '2 con', conrelid::regclass::text || '.' || conname::text, left(pg_get_constraintdef(oid), 110)
  from pg_constraint
  where connamespace = 'public'::regnamespace and contype in ('c', 'u')
    and conrelid::regclass::text in ('profiles', 'user_progress', 'xp_transactions', 'user_badges', 'badges', 'streaks')
),
uniq as (
  select '2 uidx', tablename::text || '.' || indexname::text, left(indexdef, 110)
  from pg_indexes
  where schemaname = 'public' and indexdef ilike 'create unique%'
    and tablename in ('profiles', 'user_progress', 'user_badges', 'badges')
),
pol as (
  select '3 pol', tablename::text || '.' || policyname::text,
         left(cmd || ' ' || array_to_string(roles::text[], ',') || ' U:' || coalesce(qual, '') || ' C:' || coalesce(with_check, ''), 110)
  from pg_policies
  where schemaname = 'public'
    and tablename in ('profiles', 'streaks', 'xp_transactions', 'user_progress', 'user_badges', 'badges', 'units', 'lessons')
),
rls as (
  select '3 rls', relname::text, relrowsecurity::text
  from pg_class
  where relnamespace = 'public'::regnamespace
    and relname in ('streaks', 'xp_transactions', 'user_progress', 'user_badges', 'badges', 'units', 'lessons')
),
spol as (
  select '4 storage pol', policyname::text,
         left(cmd || ' U:' || coalesce(qual, '') || ' C:' || coalesce(with_check, ''), 110)
  from pg_policies where schemaname = 'storage' and tablename = 'objects'
),
objs as (
  select '5 avatars', 'files', count(*)::text from storage.objects where bucket_id = 'avatars'
  union all
  select '5 avatars', 'sample', left(string_agg(name, ' | '), 110)
  from (select name from storage.objects where bucket_id = 'avatars' order by name limit 5) x
),
counts as (
  select '6 rows', 'units published', count(*)::text from public.units where is_published
  union all select '6 rows', 'lessons published', count(*)::text from public.lessons where is_published
  union all select '6 rows', 'badges', count(*)::text from public.badges
  union all select '6 rows', 'badge codes', left(coalesce(string_agg(code, ','), '-'), 110) from public.badges
)
select * from (
  select * from cols union all select * from cons union all select * from uniq
  union all select * from pol union all select * from rls union all select * from spol
  union all select * from objs union all select * from counts
) r
order by 1, 2;
