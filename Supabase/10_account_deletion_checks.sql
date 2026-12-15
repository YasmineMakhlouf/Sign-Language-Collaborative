-- Sawtak Beidak: READ-ONLY checks for testing account deletion with a DISPOSABLE test account. Changes nothing.
--
-- 1. BEFORE deleting: put the test account's user id in BOTH places marked <<USER_ID>>, run section U (it should
--    show the account's rows, e.g. profiles 1, auth.users 1) and section S, and note the numbers.
--    (User id: Authentication > Users, or Settings > Session menu in the Editor.)
-- 2. Delete the account in the app.
-- 3. Run sections U and S again. Expected: every U count = 0; S counts identical to step 1.

-- U: everything left for the user. Besides the fixed Auth/Storage rows, it checks EVERY public table that has a
--    foreign key to auth.users or public.profiles (friendships, friend_requests, user_daily_challenges, ...)
--    plus exercise_attempts / sign_practice_attempts reached through the user's sessions.
with target as (select '<<USER_ID>>'::uuid as id),
fk as (
  select distinct cl.relname::text as tbl, att.attname::text as col
  from pg_constraint con
  join pg_class cl on cl.oid = con.conrelid and cl.relnamespace = 'public'::regnamespace
  join pg_attribute att on att.attrelid = con.conrelid and att.attnum = con.conkey[1]
  where con.contype = 'f' and cardinality(con.conkey) = 1
    and con.confrelid in ('auth.users'::regclass, 'public.profiles'::regclass)
)
select 'public.' || fk.tbl || '.' || fk.col as what,
       (xpath('/row/c/text()',
              query_to_xml(format('select count(*) as c from public.%I where %I = %L', fk.tbl, fk.col, t.id),
                           false, true, '')))[1]::text::bigint as remaining
from fk, target t
union all select 'auth.users', count(*) from auth.users, target where auth.users.id = target.id
union all select 'auth.identities', count(*) from auth.identities, target where auth.identities.user_id = target.id
union all select 'auth.sessions', count(*) from auth.sessions, target where auth.sessions.user_id = target.id
union all select 'auth.refresh_tokens', count(*) from auth.refresh_tokens, target where auth.refresh_tokens.user_id = target.id::text
union all select 'public.profiles.id', count(*) from public.profiles, target where profiles.id = target.id
union all select 'avatar files', count(*) from storage.objects, target
  where storage.objects.bucket_id = 'avatars' and storage.objects.name like target.id::text || '/%'
order by 1;

-- Attempts (no user column of their own; they hang off the user's sessions). Run after section U.
-- Before deletion this shows the user's attempts; afterwards both must be 0 (sessions are gone, and attempts
-- cascade with them). An orphan count > 0 would mean attempts survived without a session.
select 'exercise_attempts without a session' as what, count(*) as remaining
from public.exercise_attempts a
where not exists (select 1 from public.lesson_sessions s where s.id = a.session_id)
union all
select 'lesson_sessions of the user', count(*) from public.lesson_sessions where user_id = '<<USER_ID>>'::uuid;

-- S: shared learning content (must be identical before and after)
select 'units' as what, count(*) from public.units
union all select 'lessons', count(*) from public.lessons
union all select 'exercises', count(*) from public.exercises
union all select 'exercise_options', count(*) from public.exercise_options
union all select 'signs', count(*) from public.signs
union all select 'badges', count(*) from public.badges
union all select 'ai_model_versions', count(*) from public.ai_model_versions
order by 1;
