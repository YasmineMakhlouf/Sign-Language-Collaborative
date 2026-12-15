-- Sawtak Beidak: let each user READ their own user_settings row (for the Progress page's timezone).
-- REVIEW FIRST. Not run automatically. Only needed if the Progress page logs
--   "[Progress] Couldn't read user_settings.timezone ..."  or  "No user_settings row visible ..."
-- (without it, the app uses the column default Asia/Beirut, which is usually correct).
--
-- Step 1 (read-only): what exists today?
select policyname, cmd, roles::text, coalesce(qual, '') as using_condition
from pg_policies
where schemaname = 'public' and tablename = 'user_settings';

select relrowsecurity as rls_enabled from pg_class where oid = 'public.user_settings'::regclass;

select grantee, string_agg(privilege_type, ', ') as privileges
from information_schema.role_table_grants
where table_schema = 'public' and table_name = 'user_settings' and grantee in ('anon', 'authenticated')
group by grantee;

-- Step 2 (only if step 1 shows NO select policy for authenticated): add a read-own-row policy.
-- It is read-only: users still can't insert, update or delete settings rows through this policy.
-- begin;
-- do $$
-- begin
--   if not exists (
--     select 1 from pg_policies
--     where schemaname = 'public' and tablename = 'user_settings' and cmd in ('SELECT', 'ALL')
--   ) then
--     create policy "user_settings_read_self"
--       on public.user_settings for select
--       to authenticated
--       using ((select auth.uid()) = user_id);
--   end if;
-- end $$;
-- grant select on table public.user_settings to authenticated;
-- commit;
