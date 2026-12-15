-- Sawtak Beidak: profiles privileges + RLS migration (v3)
-- Written against the live schema reported by 00_inspect_profiles.sql:
--   * profiles.id uuid PRIMARY KEY -> auth.users(id) ON DELETE CASCADE
--   * trigger on_auth_user_created -> public.handle_new_user() creates the profile
--     (display_name from raw_user_meta_data ->> 'display_name', default 'Learner')
--     and also initializes public.user_settings and public.streaks
--   * RLS enabled; only policy: profiles_read_self (SELECT)
--   * anon/authenticated have broad table + column privileges (including role)
--
-- REVIEW, THEN RUN ONCE in Supabase Dashboard > SQL Editor. Not run automatically.
-- Runs in ONE transaction. Step 0 checks the setup; Step 4 verifies the effective permissions with
-- has_column_privilege()/has_table_privilege(). If anything is wrong, it raises an error and NOTHING changes.
--
-- CHANGES (only for roles anon + authenticated, only on public.profiles)
--   1. Revokes table-level INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER.
--   2. Revokes column-level INSERT, UPDATE, REFERENCES on EVERY column (incl. role, id, created_at,
--      updated_at), explicitly, in addition to the table-level revoke.
--   3. Grants authenticated UPDATE on: display_name, avatar_path, age_group, username, bio, is_public.
--   4. Adds RLS policies profiles_update_own (UPDATE own row) and profiles_read_public (SELECT is_public).
--   SELECT privileges are unchanged.
--
-- NOT CHANGED
--   handle_new_user(), on_auth_user_created, user_settings, streaks, profiles_read_self, table structure,
--   column types/defaults (role keeps its type and default), existing rows, PUBLIC grants, role memberships,
--   and privileges of service_role / postgres / supabase_auth_admin (used by the trigger and the Dashboard).

begin;

-- =============================================================================
-- Step 0: confirm the live setup matches what this migration assumes
-- =============================================================================
do $$
declare
  other_profile_triggers text;
  read_self_qual text;
  bypass_roles text;
  owner_name text;
  public_privs text;
begin
  if to_regclass('public.profiles') is null then
    raise exception 'public.profiles not found. Nothing was changed.';
  end if;

  if not exists (
    select 1 from pg_constraint
    where conrelid = 'public.profiles'::regclass and contype = 'p'
      and pg_get_constraintdef(oid) ilike 'PRIMARY KEY (id)%'
  ) then
    raise exception 'profiles.id is not the primary key. Nothing was changed.';
  end if;

  -- The existing sign-up trigger must be present and enabled: profiles are created only by it.
  if not exists (
    select 1
    from pg_trigger t
    join pg_proc p on p.oid = t.tgfoid
    join pg_namespace n on n.oid = p.pronamespace
    where t.tgrelid = 'auth.users'::regclass
      and t.tgname = 'on_auth_user_created'
      and n.nspname = 'public' and p.proname = 'handle_new_user'
      and t.tgenabled <> 'D'
  ) then
    raise exception 'Trigger on_auth_user_created -> public.handle_new_user() not found or disabled. Nothing was changed.';
  end if;

  -- No second trigger should also create profiles.
  select string_agg(t.tgname::text || ' -> ' || p.proname::text, ', ')
    into other_profile_triggers
  from pg_trigger t
  join pg_proc p on p.oid = t.tgfoid
  where t.tgrelid = 'auth.users'::regclass and not t.tgisinternal
    and t.tgname <> 'on_auth_user_created'
    and p.prosrc ilike '%profiles%';
  if other_profile_triggers is not null then
    raise exception 'Another trigger on auth.users also writes profiles: %. Nothing was changed.', other_profile_triggers;
  end if;

  -- Existing read policy is kept; sanity-check it is "own row only".
  select qual into read_self_qual
  from pg_policies
  where schemaname = 'public' and tablename = 'profiles' and policyname = 'profiles_read_self';
  if read_self_qual is null then
    raise exception 'Policy profiles_read_self not found. Nothing was changed.';
  end if;
  if read_self_qual not ilike '%auth.uid()%' then
    raise warning 'profiles_read_self is USING (%), which does not look like "auth.uid() = id". Review it.', read_self_qual;
  end if;

  -- RLS bypass paths: BYPASSRLS on anon/authenticated (directly or through a role they inherit from),
  -- or anon/authenticated owning the table (owners bypass RLS unless FORCE is set).
  select string_agg(distinct r.rolname::text, ', ')
    into bypass_roles
  from pg_roles r
  where r.rolbypassrls
    and (r.rolname in ('anon', 'authenticated')
         or pg_has_role('anon', r.oid, 'USAGE')
         or pg_has_role('authenticated', r.oid, 'USAGE'));
  if bypass_roles is not null then
    raise exception 'anon/authenticated have BYPASSRLS through: %. RLS would not protect profiles. Nothing was changed.',
      bypass_roles;
  end if;

  select pg_get_userbyid(relowner) into owner_name from pg_class where oid = 'public.profiles'::regclass;
  if owner_name in ('anon', 'authenticated') or pg_has_role('authenticated', owner_name, 'USAGE')
     or pg_has_role('anon', owner_name, 'USAGE') then
    raise exception 'profiles is owned by % (reachable from anon/authenticated); owners bypass RLS and grants. '
      'Nothing was changed.', owner_name;
  end if;

  -- Write privileges granted to PUBLIC apply to every role and would survive the revokes below.
  -- This script does not revoke PUBLIC grants (other roles might rely on them); it stops instead.
  select string_agg(distinct x.priv, ', ')
    into public_privs
  from (
    select a.privilege_type::text as priv
    from pg_class c, aclexplode(c.relacl) a
    where c.oid = 'public.profiles'::regclass and a.grantee = 0
      and a.privilege_type in ('INSERT', 'UPDATE', 'DELETE', 'TRUNCATE', 'REFERENCES', 'TRIGGER')
    union all
    select a.privilege_type::text || '(' || att.attname::text || ')'
    from pg_attribute att, aclexplode(att.attacl) a
    where att.attrelid = 'public.profiles'::regclass and att.attnum > 0 and not att.attisdropped
      and a.grantee = 0 and a.privilege_type in ('INSERT', 'UPDATE', 'REFERENCES')
  ) x;
  if public_privs is not null then
    raise exception 'PUBLIC has write privileges on profiles: %. Review/revoke them first. Nothing was changed.',
      public_privs;
  end if;
end $$;

-- =============================================================================
-- Step 1: revoke table-level privileges
-- =============================================================================
revoke insert, update, delete, truncate, references, trigger
  on table public.profiles
  from anon, authenticated;

-- =============================================================================
-- Step 2: revoke column-level INSERT / UPDATE / REFERENCES on every column, explicitly
--         (covers role, id, created_at, updated_at and any column not listed here by name)
-- =============================================================================
do $$
declare
  col text;
begin
  for col in
    select attname::text
    from pg_attribute
    where attrelid = 'public.profiles'::regclass and attnum > 0 and not attisdropped
    order by attnum
  loop
    execute format(
      'revoke insert (%1$I), update (%1$I), references (%1$I) on table public.profiles from anon, authenticated',
      col);
  end loop;
end $$;

-- =============================================================================
-- Step 3: the only columns a signed-in user may change (rows limited to their own by RLS)
-- =============================================================================
grant update (display_name, avatar_path, age_group, username, bio, is_public)
  on table public.profiles
  to authenticated;

-- =============================================================================
-- Step 3b: RLS policies (profiles_read_self already covers reading your own profile)
-- =============================================================================
alter table public.profiles enable row level security;  -- already enabled; no-op

drop policy if exists "profiles_update_own" on public.profiles;
create policy "profiles_update_own"
  on public.profiles for update
  to authenticated
  using ((select auth.uid()) = id)
  with check ((select auth.uid()) = id);

drop policy if exists "profiles_read_public" on public.profiles;
create policy "profiles_read_public"
  on public.profiles for select
  to authenticated
  using (is_public is true);

-- =============================================================================
-- Step 4: verify EFFECTIVE permissions before committing.
-- has_*_privilege() includes grants via PUBLIC and inherited role memberships, so any remaining path
-- (column grant, PUBLIC, another role) shows up here. Any mismatch -> error -> full rollback.
-- =============================================================================
do $$
declare
  editable constant text[] := array['display_name', 'avatar_path', 'age_group', 'username', 'bio', 'is_public'];
  problems text := '';
  r text;
  col text;
  p text;
begin
  foreach r in array array['anon', 'authenticated'] loop
    -- Table-level write privileges must be gone.
    foreach p in array array['INSERT', 'UPDATE', 'DELETE', 'TRUNCATE', 'REFERENCES', 'TRIGGER'] loop
      if has_table_privilege(r, 'public.profiles', p) then
        problems := problems || format(E'\n  %s still has table-level %s', r, p);
      end if;
    end loop;

    for col in
      select attname::text from pg_attribute
      where attrelid = 'public.profiles'::regclass and attnum > 0 and not attisdropped
    loop
      if has_column_privilege(r, 'public.profiles', col, 'INSERT') then
        problems := problems || format(E'\n  %s can INSERT column %s', r, col);
      end if;

      if has_column_privilege(r, 'public.profiles', col, 'UPDATE') then
        if r = 'anon' or not (col = any (editable)) then
          problems := problems || format(E'\n  %s can UPDATE column %s', r, col);
        end if;
      elsif r = 'authenticated' and col = any (editable) then
        problems := problems || format(E'\n  authenticated cannot UPDATE column %s (expected to)', col);
      end if;
    end loop;
  end loop;

  -- Explicit checks for the sensitive columns named in the requirements.
  foreach col in array array['role', 'id', 'created_at', 'updated_at'] loop
    if has_column_privilege('authenticated', 'public.profiles', col, 'UPDATE') then
      problems := problems || format(E'\n  authenticated can UPDATE %s', col);
    end if;
  end loop;

  if problems <> '' then
    raise exception 'Effective permissions are not as intended; NOTHING was changed:% %',
      problems,
      E'\nLikely source: a grant to PUBLIC or to a role that anon/authenticated inherit from.';
  end if;

  raise notice 'Verified: anon has no write access; authenticated can UPDATE only %.', array_to_string(editable, ', ');
end $$;

commit;

-- =============================================================================
-- Result grid (read-only): effective permissions per column + policies + sign-up trigger
-- =============================================================================
select 'column' as kind,
       a.attname::text as name,
       format('authenticated: select=%s insert=%s update=%s | anon: select=%s insert=%s update=%s',
              has_column_privilege('authenticated', 'public.profiles', a.attname::text, 'SELECT'),
              has_column_privilege('authenticated', 'public.profiles', a.attname::text, 'INSERT'),
              has_column_privilege('authenticated', 'public.profiles', a.attname::text, 'UPDATE'),
              has_column_privilege('anon', 'public.profiles', a.attname::text, 'SELECT'),
              has_column_privilege('anon', 'public.profiles', a.attname::text, 'INSERT'),
              has_column_privilege('anon', 'public.profiles', a.attname::text, 'UPDATE')) as detail
from pg_attribute a
where a.attrelid = 'public.profiles'::regclass and a.attnum > 0 and not a.attisdropped
union all
select 'policy', policyname::text,
       cmd || ' to ' || array_to_string(roles::text[], ',')
         || ' USING (' || coalesce(qual, '') || ') WITH CHECK (' || coalesce(with_check, '') || ')'
from pg_policies
where schemaname = 'public' and tablename = 'profiles'
union all
select 'trigger on auth.users', t.tgname::text, p.proname::text
from pg_trigger t join pg_proc p on p.oid = t.tgfoid
where t.tgrelid = 'auth.users'::regclass and not t.tgisinternal;

-- Expected:
--   column rows:  update=true for authenticated ONLY on display_name, avatar_path, age_group, username,
--                 bio, is_public; update=false on id, role, created_at, updated_at; insert=false everywhere;
--                 anon insert/update=false everywhere. (select = unchanged from before.)
--   policies:     profiles_read_self (SELECT), profiles_read_public (SELECT), profiles_update_own (UPDATE)
--   trigger:      on_auth_user_created -> handle_new_user


-- -----------------------------------------------------------------------------
-- OPTIONAL (not run): keep updated_at current, since users can no longer set it.
-- Only add this if section 05 of 00_inspect_profiles.sql shows NO existing trigger on profiles doing it.
-- -----------------------------------------------------------------------------
-- create or replace function public.profiles_set_updated_at()
-- returns trigger language plpgsql set search_path = '' as $$
-- begin
--   new.updated_at := now();
--   return new;
-- end;
-- $$;
-- create trigger profiles_set_updated_at
--   before update on public.profiles
--   for each row execute function public.profiles_set_updated_at();
