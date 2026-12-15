-- Sawtak Beidak: READ-ONLY inspection before installing account deletion (09). Changes nothing.
-- Run the whole file in the Supabase SQL editor and review every result (the editor shows the last one; run the
-- sections one at a time if needed).

-- A. Every foreign key that points at a user (auth.users or public.profiles), in ANY schema, with its delete rule.
--    A shared-content table here with NO ACTION / RESTRICT would block the final Auth deletion.
select con.conrelid::regclass::text as table_name,
       string_agg(att.attname::text, ', ') as columns,
       con.confrelid::regclass::text as references_table,
       case con.confdeltype when 'c' then 'CASCADE' when 'n' then 'SET NULL' when 'r' then 'RESTRICT'
                            when 'a' then 'NO ACTION' when 'd' then 'SET DEFAULT' end as on_delete
from pg_constraint con
join pg_attribute att on att.attrelid = con.conrelid and att.attnum = any (con.conkey)
where con.contype = 'f'
  and con.confrelid in ('auth.users'::regclass, 'public.profiles'::regclass)
group by con.conrelid, con.confrelid, con.confdeltype
order by 1;

-- B. Public tables with a user-looking column (any type).
select table_name, column_name, data_type
from information_schema.columns
where table_schema = 'public' and column_name in ('user_id', 'owner_id', 'profile_id', 'created_by', 'author_id')
order by 1, 2;

-- C. Foreign keys BETWEEN per-user tables (deletion order).
select con.conrelid::regclass::text as child, con.confrelid::regclass::text as parent,
       case con.confdeltype when 'c' then 'CASCADE' when 'n' then 'SET NULL' when 'r' then 'RESTRICT'
                            when 'a' then 'NO ACTION' when 'd' then 'SET DEFAULT' end as on_delete
from pg_constraint con
where con.contype = 'f' and con.connamespace = 'public'::regnamespace
order by 1, 2;

-- D. Triggers on auth.users and on profiles (e.g. a profile-creation trigger, or one that blocks deletes).
select event_object_schema || '.' || event_object_table as on_table, trigger_name, event_manipulation, action_statement
from information_schema.triggers
where (event_object_schema = 'auth' and event_object_table = 'users')
   or (event_object_schema = 'public' and event_object_table = 'profiles')
order by 1, 2;

-- E. Storage buckets, and which buckets hold files of users (counts only).
select b.id as bucket, b.public, count(o.id) as files
from storage.buckets b left join storage.objects o on o.bucket_id = b.id
group by b.id, b.public order by 1;

-- F. Is account deletion already (partly) installed?
select p.proname, pg_get_function_identity_arguments(p.oid) as args, p.prosecdef as security_definer
from pg_proc p where p.pronamespace = 'public'::regnamespace and p.proname = 'delete_user_data';
