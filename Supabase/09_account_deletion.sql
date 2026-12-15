-- Sawtak Beidak: server-side account data deletion, used ONLY by the delete-account Edge Function.
-- REVIEW FIRST. NOT run automatically. Run 09a_account_deletion_inspect.sql (read-only) first and review its output.
--
-- WHY
--   Deleting an account must remove the Supabase Auth user AND the user's own data, while keeping shared learning
--   content. The Auth user can only be deleted with a server key, which must never be in the app, so the deletion
--   runs in the delete-account Edge Function (Supabase/functions/delete-account). That function calls
--   public.delete_user_data(user id) below to remove the user's rows in ONE transaction, then deletes the Auth user.
--
-- WHAT IS DELETED (only rows of that one user), in this order
--   1. exercise_attempts of the user's lesson_sessions (attempts have no user_id column);
--   2. the known per-user tables: lesson_sessions, user_progress, xp_transactions, user_badges, streaks,
--      user_settings, notifications, sign_practice_attempts (each only if it exists with a user_id column);
--   3. EVERY other public table that has a foreign key to auth.users(id) or public.profiles(id) — found from the
--      database's own constraints, whatever the column is called — plus any table with a uuid user_id column;
--   4. finally the profiles row.
--   Avatar files are removed by the Edge Function (Storage API), and the Auth user (sessions, refresh tokens,
--   identities) by the Edge Function with auth.admin.deleteUser.
-- WHAT IS PRESERVED
--   units, lessons, exercises, exercise_options, signs, badges, recognition_models, ai_model_versions: never
--   touched, even if they reference a user.
--
-- SECURITY
--   SECURITY DEFINER with search_path = ''. EXECUTE is revoked from PUBLIC, anon and authenticated and granted
--   only to service_role, so the app (or anyone with the publishable key) cannot call it, even for themselves.
--   No table, column, policy or existing function is changed.
--
-- PARTIAL FAILURES
--   Everything here is one transaction: either all of the user's rows go, or none. Any error (e.g. an unexpected
--   foreign key) aborts it, the Edge Function answers data_cleanup_failed, and the app says the account still exists.
--   Running it again for the same user is safe (it just deletes 0 rows).

begin;

do $$
begin
  if exists (select 1 from pg_proc where pronamespace = 'public'::regnamespace and proname = 'delete_user_data') then
    raise exception 'public.delete_user_data already exists. Review it first (drop it if it is an older version). Nothing was changed.';
  end if;
end $$;

create function public.delete_user_data(p_user_id uuid)
returns jsonb
language plpgsql
security definer
set search_path = ''
as $$
declare
  shared constant text[] := array['units', 'lessons', 'exercises', 'exercise_options', 'signs', 'badges',
                                  'recognition_models', 'ai_model_versions', 'profiles'];
  ordered constant text[] := array['lesson_sessions', 'user_progress', 'xp_transactions', 'user_badges', 'streaks',
                                   'user_settings', 'notifications', 'sign_practice_attempts'];
  counts jsonb := '{}'::jsonb;
  n bigint;
  t text;
  r record;
begin
  if p_user_id is null then
    raise exception 'user_id_required' using errcode = '22023';
  end if;

  -- 1. Attempts belong to the user's sessions.
  if to_regclass('public.exercise_attempts') is not null and to_regclass('public.lesson_sessions') is not null then
    delete from public.exercise_attempts a
     using public.lesson_sessions s
     where a.session_id = s.id and s.user_id = p_user_id;
    get diagnostics n = row_count;
    counts := counts || jsonb_build_object('exercise_attempts', n);
  end if;

  -- 2. Known per-user tables (children before parents), when they have a user_id column.
  foreach t in array ordered loop
    if exists (select 1 from information_schema.columns c
               where c.table_schema = 'public' and c.table_name = t and c.column_name = 'user_id') then
      execute format('delete from public.%I where user_id = $1', t) using p_user_id;
      get diagnostics n = row_count;
      counts := counts || jsonb_build_object(t, n);
    end if;
  end loop;

  -- 3a. Every other public table that references the user through a single-column foreign key.
  for r in
    select distinct cl.relname::text as tbl, att.attname::text as col
    from pg_constraint con
    join pg_class cl on cl.oid = con.conrelid and cl.relnamespace = 'public'::regnamespace
    join pg_attribute att on att.attrelid = con.conrelid and att.attnum = con.conkey[1]
    where con.contype = 'f' and cardinality(con.conkey) = 1
      and con.confrelid in ('auth.users'::regclass, 'public.profiles'::regclass)
      and not (cl.relname::text = any (shared)) and not (cl.relname::text = any (ordered))
  loop
    execute format('delete from public.%I where %I = $1', r.tbl, r.col) using p_user_id;
    get diagnostics n = row_count;
    counts := counts || jsonb_build_object(r.tbl || '.' || r.col, n);
  end loop;

  -- 3b. Tables with a uuid user_id column but no foreign key.
  for t in
    select c.table_name::text
    from information_schema.columns c
    join information_schema.tables tb on tb.table_schema = c.table_schema and tb.table_name = c.table_name
    where c.table_schema = 'public' and c.column_name = 'user_id' and c.data_type = 'uuid'
      and tb.table_type = 'BASE TABLE'
      and not (c.table_name = any (shared)) and not (c.table_name = any (ordered))
  loop
    execute format('delete from public.%I where user_id = $1', t) using p_user_id;
    get diagnostics n = row_count;
    counts := counts || jsonb_build_object(t, n);
  end loop;

  -- 4. The profile last (other rows may reference it).
  if to_regclass('public.profiles') is not null then
    delete from public.profiles where id = p_user_id;
    get diagnostics n = row_count;
    counts := counts || jsonb_build_object('profiles', n);
  end if;

  return counts;
end;
$$;

revoke all on function public.delete_user_data(uuid) from public, anon, authenticated;
grant execute on function public.delete_user_data(uuid) to service_role;

commit;

notify pgrst, 'reload schema';

-- Check (read-only): only service_role may execute it.
select p.proname,
       p.prosecdef as security_definer,
       has_function_privilege('anon', p.oid, 'EXECUTE') as anon_can_execute,
       has_function_privilege('authenticated', p.oid, 'EXECUTE') as authenticated_can_execute,
       has_function_privilege('service_role', p.oid, 'EXECUTE') as service_role_can_execute
from pg_proc p
where p.pronamespace = 'public'::regnamespace and p.proname = 'delete_user_data';
-- Expected: security_definer=true, anon=false, authenticated=false, service_role=true.
