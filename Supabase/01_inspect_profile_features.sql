-- Sawtak Beidak: READ-ONLY inspection for the Profile screen. Changes nothing.
-- Run in Supabase Dashboard > SQL Editor and review the full result grid (export as CSV is fine).
-- It contains no emails, passwords or tokens.
--
--   A  public tables + columns           where streak / XP / gems / progress / badges live
--   B  profiles constraints              username format & uniqueness, bio length, allowed age groups
--   C  enum types                        e.g. age_group / role values
--   D  RLS + policies on public tables   what a signed-in user may read/write
--   E  triggers on public tables
--   F  storage buckets                   avatar bucket name, public/private, mime types
--   G  storage objects (sample)          avatar file path structure (first 15 per bucket)
--   H  storage policies                  who can read avatar files
--   I  profiles.avatar_path samples      how existing paths are written
--   J  row counts                        units / lessons / badges data present?

with
a_columns as (
  select 'A column' as section,
         c.table_name::text || '.' || c.column_name::text as item,
         case when c.data_type = 'USER-DEFINED' then c.udt_name::text else c.data_type::text end
           || case when c.is_nullable = 'NO' then ' NOT NULL' else '' end
           || coalesce(' DEFAULT ' || c.column_default::text, '') as detail
  from information_schema.columns c
  join information_schema.tables t
    on t.table_schema = c.table_schema and t.table_name = c.table_name and t.table_type = 'BASE TABLE'
  where c.table_schema = 'public'
),
b_constraints as (
  select 'B constraint', conrelid::regclass::text || '.' || conname::text, pg_get_constraintdef(oid)
  from pg_constraint
  where connamespace = 'public'::regnamespace and contype in ('c', 'u', 'f', 'p')
),
b_indexes as (
  select 'B unique index', tablename::text || '.' || indexname::text, indexdef
  from pg_indexes
  where schemaname = 'public' and indexdef ilike 'create unique%'
),
c_enums as (
  select 'C enum', t.typname::text, string_agg(e.enumlabel::text, ', ' order by e.enumsortorder)
  from pg_type t join pg_enum e on e.enumtypid = t.oid
  join pg_namespace n on n.oid = t.typnamespace
  where n.nspname = 'public'
  group by t.typname
),
d_rls as (
  select 'D rls', c.relname::text, 'enabled=' || c.relrowsecurity
  from pg_class c
  where c.relnamespace = 'public'::regnamespace and c.relkind = 'r'
),
d_policies as (
  select 'D policy', tablename::text || '.' || policyname::text,
         cmd || ' to ' || array_to_string(roles::text[], ',')
           || ' USING (' || coalesce(qual, '') || ') CHECK (' || coalesce(with_check, '') || ')'
  from pg_policies where schemaname = 'public'
),
e_triggers as (
  select 'E trigger', c.relname::text || '.' || t.tgname::text, p.proname::text
  from pg_trigger t
  join pg_class c on c.oid = t.tgrelid
  join pg_proc p on p.oid = t.tgfoid
  where c.relnamespace = 'public'::regnamespace and not t.tgisinternal
),
f_buckets as (
  select 'F bucket', id::text,
         'public=' || public || ' size_limit=' || coalesce(file_size_limit::text, '-')
           || ' mime=' || coalesce(array_to_string(allowed_mime_types, ','), '-')
  from storage.buckets
),
g_objects as (
  select 'G object', bucket_id::text, name::text
  from (
    select bucket_id, name, row_number() over (partition by bucket_id order by name) as rn
    from storage.objects
  ) o
  where rn <= 15
),
g_counts as (
  select 'G object count', bucket_id::text, count(*)::text
  from storage.objects group by bucket_id
),
h_storage_policies as (
  select 'H storage policy', tablename::text || '.' || policyname::text,
         cmd || ' to ' || array_to_string(roles::text[], ',') || ' USING (' || coalesce(qual, '') || ')'
  from pg_policies where schemaname = 'storage'
),
i_avatar_paths as (
  select 'I avatar_path sample', coalesce(avatar_path, '(null)'), count(*)::text
  from public.profiles group by avatar_path
),
j_counts as (
  select 'J row count', c.relname::text, coalesce(s.n_live_tup, 0)::text
  from pg_class c
  left join pg_stat_user_tables s on s.relid = c.oid
  where c.relnamespace = 'public'::regnamespace and c.relkind = 'r'
)
select section, item, detail from (
  select * from a_columns
  union all select * from b_constraints
  union all select * from b_indexes
  union all select * from c_enums
  union all select * from d_rls
  union all select * from d_policies
  union all select * from e_triggers
  union all select * from f_buckets
  union all select * from g_objects
  union all select * from g_counts
  union all select * from h_storage_policies
  union all select * from i_avatar_paths
  union all select * from j_counts
) report
order by section, item, detail;
