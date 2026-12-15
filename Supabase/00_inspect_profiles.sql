-- Sawtak Beidak: READ-ONLY verification of public.profiles and sign-up behavior. Changes nothing.
-- Run in Supabase Dashboard > SQL Editor BEFORE the migration (users_auth_setup.sql), then review:
--
--   01 columns           id uuid? role type + default? any other NOT NULL column without a default?
--   02 constraints       id primary key? foreign key id -> auth.users(id)? unique username?
--   03 indexes
--   04 auth.users trg    does a trigger already create profiles? does its source set display_name, and from
--                        which metadata key ('name' / 'display_name' / 'full_name')?
--   05 profiles trg      e.g. updated_at maintenance, role guards
--   06 RLS               enabled?
--   07 policies          which exist? any USING (true) that exposes private profiles?
--   08/09 privileges     can "authenticated" update the role column today?
--   10 health            auth users without a profile, profiles without display_name, orphans
--   11 recent sign-ups   did the last sign-ups get a profile with a display_name? (no emails shown)

with
cols as (
  select '01 column' as section,
         column_name::text as item,
         case when data_type = 'USER-DEFINED' then udt_name::text else data_type::text end
           || case when is_nullable = 'NO' then ' NOT NULL' else '' end
           || coalesce(' DEFAULT ' || column_default::text, '') as detail,
         ordinal_position::int as ord
  from information_schema.columns
  where table_schema = 'public' and table_name = 'profiles'
),
cons as (
  select '02 constraint', conname::text, pg_get_constraintdef(oid), 0
  from pg_constraint where conrelid = 'public.profiles'::regclass
),
idx as (
  select '03 index', indexname::text, indexdef, 0
  from pg_indexes where schemaname = 'public' and tablename = 'profiles'
),
auth_trg as (
  select '04 trigger on auth.users', t.tgname::text,
         n.nspname || '.' || p.proname || '()'
           || case when p.prosrc ilike '%profiles%' then '  [WRITES PROFILES]' else '' end
           || case when p.prosrc ilike '%display_name%' then '  [SETS display_name]' else '' end
           || '  src: ' || regexp_replace(left(p.prosrc, 600), '\s+', ' ', 'g'), 0
  from pg_trigger t
  join pg_proc p on p.oid = t.tgfoid
  join pg_namespace n on n.oid = p.pronamespace
  where t.tgrelid = 'auth.users'::regclass and not t.tgisinternal
),
prof_trg as (
  select '05 trigger on profiles', t.tgname::text,
         n.nspname || '.' || p.proname || '()  src: ' || regexp_replace(left(p.prosrc, 400), '\s+', ' ', 'g'), 0
  from pg_trigger t
  join pg_proc p on p.oid = t.tgfoid
  join pg_namespace n on n.oid = p.pronamespace
  where t.tgrelid = 'public.profiles'::regclass and not t.tgisinternal
),
rls as (
  select '06 RLS', 'profiles', 'enabled=' || relrowsecurity || ' forced=' || relforcerowsecurity, 0
  from pg_class where oid = 'public.profiles'::regclass
),
pol as (
  select '07 policy', policyname::text,
         cmd || ' ' || permissive || ' to ' || array_to_string(roles::text[], ',')
           || ' USING (' || coalesce(qual, '') || ') WITH CHECK (' || coalesce(with_check, '') || ')', 0
  from pg_policies where schemaname = 'public' and tablename = 'profiles'
),
tpriv as (
  select '08 table privileges', grantee::text,
         string_agg(privilege_type::text, ', ' order by privilege_type::text), 0
  from information_schema.role_table_grants
  where table_schema = 'public' and table_name = 'profiles' and grantee in ('anon', 'authenticated')
  group by grantee
),
cpriv as (
  select '09 column privileges', grantee::text || ' ' || privilege_type::text,
         string_agg(column_name::text, ', ' order by column_name::text), 0
  from information_schema.column_privileges
  where table_schema = 'public' and table_name = 'profiles'
    and grantee in ('anon', 'authenticated') and privilege_type in ('INSERT', 'UPDATE')
  group by grantee, privilege_type
),
health as (
  select '10 health', 'auth users', count(*)::text, 1 from auth.users
  union all
  select '10 health', 'profiles', count(*)::text, 2 from public.profiles
  union all
  select '10 health', 'auth users WITHOUT a profile', count(*)::text, 3
  from auth.users u where not exists (select 1 from public.profiles p where p.id = u.id)
  union all
  select '10 health', 'profiles WITHOUT an auth user (orphans)', count(*)::text, 4
  from public.profiles p where not exists (select 1 from auth.users u where u.id = p.id)
  union all
  select '10 health', 'profiles with empty display_name', count(*)::text, 5
  from public.profiles where coalesce(trim(display_name), '') = ''
),
recent as (
  select '11 recent sign-up', left(u.id::text, 8) || '…  ' || to_char(u.created_at, 'YYYY-MM-DD HH24:MI'),
         case when p.id is null then 'NO PROFILE' else 'profile ok' end
           || '  display_name=' || coalesce(p.display_name, '(null)')
           || '  meta keys=' || coalesce((select string_agg(k, ',') from jsonb_object_keys(u.raw_user_meta_data) k), '(none)')
           || '  confirmed=' || (u.email_confirmed_at is not null),
         row_number() over (order by u.created_at desc)::int
  from auth.users u
  left join public.profiles p on p.id = u.id
  order by u.created_at desc
  limit 10
)
select section, item, detail
from (
  select * from cols
  union all select * from cons
  union all select * from idx
  union all select * from auth_trg
  union all select * from prof_trg
  union all select * from rls
  union all select * from pol
  union all select * from tpriv
  union all select * from cpriv
  union all select * from health
  union all select * from recent
) report
order by section, ord, item;
