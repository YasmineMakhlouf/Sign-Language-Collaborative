-- Rolled-back test of Community migration 1 (usernames + Community profile settings).
-- SAFE TO RUN: creates two temporary auth users inside the transaction and ends by raising
-- 'TEST REPORT', which rolls everything back. Real accounts are never touched.
-- Expected result: an error whose message starts with "TEST REPORT" and ends with "ALL PASSED".

create or replace function pg_temp.new_user(p_email text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at,
                          raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '',
          now(), '{}', jsonb_build_object('display_name', split_part(p_email, '@', 1)), now(), now());
  return v;
end $$;

-- Runs one statement as the given user (role authenticated, auth.uid() = p_user). Returns 'ok' or the SQLSTATE.
create or replace function pg_temp.as_user(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v_state text;
begin
  perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
  execute 'set local role authenticated';
  begin
    execute p_sql;
    v_state := 'ok';
  exception when others then
    v_state := sqlstate || ' ' || sqlerrm;
  end;
  execute 'reset role';
  return v_state;
end $$;

create or replace function pg_temp.as_user_value(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
  execute 'set local role authenticated';
  begin
    execute p_sql into v;
  exception when others then
    v := 'ERR ' || sqlstate;
  end;
  execute 'reset role';
  return coalesce(v, 'NULL');
end $$;

do $$
declare
  a uuid; b uuid;
  report text := '';
  fails int := 0;
  existing_before text := (select string_agg(id || ':' || coalesce(username, '-'), ',' order by id) from public.profiles);
  r text;
  procedure_check text;
begin
  a := pg_temp.new_user('community_test_a@example.invalid');
  b := pg_temp.new_user('community_test_b@example.invalid');

  -- helper: expected prefix comparison
  -- each check: label, actual, expected prefix
  for procedure_check in
    select unnest(array[
      'A sets Sima123|' || pg_temp.as_user(a, format('update public.profiles set username = %L where id = %L', 'Sima123', a)) || '|ok',
      'B sets sima123 (case conflict)|' || pg_temp.as_user(b, format('update public.profiles set username = %L where id = %L', 'sima123', b)) || '|23505',
      'B sets SIMA123 (case conflict)|' || pg_temp.as_user(b, format('update public.profiles set username = %L where id = %L', 'SIMA123', b)) || '|23505',
      'B sets reserved Admin_Lina|' || pg_temp.as_user(b, format('update public.profiles set username = %L where id = %L', 'Admin_Lina', b)) || '|23514 username_reserved',
      'B sets reserved Sima|' || pg_temp.as_user(b, format('update public.profiles set username = %L where id = %L', 'Sima', b)) || '|23514 username_reserved',
      'B sets too short ab|' || pg_temp.as_user(b, format('update public.profiles set username = %L where id = %L', 'ab', b)) || '|23514',
      'B sets digit first 1abc|' || pg_temp.as_user(b, format('update public.profiles set username = %L where id = %L', '1abc', b)) || '|23514',
      'B sets hyphen lina-x|' || pg_temp.as_user(b, format('update public.profiles set username = %L where id = %L', 'lina-x', b)) || '|23514',
      'B sets 21 chars|' || pg_temp.as_user(b, format('update public.profiles set username = %L where id = %L', 'abcdefghijklmnopqrstu', b)) || '|23514',
      'availability SIMA123 for B|' || pg_temp.as_user_value(b, 'select public.check_username_available(''SIMA123'')') || '|taken',
      'availability @sima123 for A|' || pg_temp.as_user_value(a, 'select public.check_username_available(''@sima123'')') || '|yours',
      'availability helpdesk|' || pg_temp.as_user_value(b, 'select public.check_username_available(''helpdesk'')') || '|reserved',
      'availability x|' || pg_temp.as_user_value(b, 'select public.check_username_available(''x'')') || '|invalid',
      'availability Good_Name|' || pg_temp.as_user_value(b, 'select public.check_username_available(''Good_Name'')') || '|available',
      'A renames to Sima_Signs|' || pg_temp.as_user(a, format('update public.profiles set username = %L where id = %L', 'Sima_Signs', a)) || '|ok',
      'B can now take sima123|' || pg_temp.as_user(b, format('update public.profiles set username = %L where id = %L', 'sima123', b)) || '|ok',
      'stored as typed|' || pg_temp.as_user_value(a, format('select username from public.profiles where id = %L', a)) || '|Sima_Signs',
      'A sets interests|' || pg_temp.as_user(a, format('update public.profiles set learning_interests = %L where id = %L', '{numbers,alphabet}', a)) || '|ok',
      'A sets unknown interest|' || pg_temp.as_user(a, format('update public.profiles set learning_interests = %L where id = %L', '{football}', a)) || '|23514',
      'A sets allow_messages_from nobody|' || pg_temp.as_user(a, format('update public.profiles set allow_messages_from = %L where id = %L', 'nobody', a)) || '|ok',
      'A sets allow_messages_from everyone|' || pg_temp.as_user(a, format('update public.profiles set allow_messages_from = %L where id = %L', 'everyone', a)) || '|23514',
      'A opts out of suggestions|' || pg_temp.as_user(a, format('update public.profiles set show_in_suggestions = false where id = %L', a)) || '|ok',
      'B edits A (RLS: 0 rows)|' || pg_temp.as_user_value(b, format('with u as (update public.profiles set bio = %L where id = %L returning 1) select count(*)::text from u', 'hacked', a)) || '|0',
      'B cannot change role|' || pg_temp.as_user(b, format('update public.profiles set role = %L where id = %L', 'admin', b)) || '|42501',
      'B cannot read reserved list|' || pg_temp.as_user(b, 'select count(*) from public.reserved_usernames') || '|42501',
      'B cannot call username_problem|' || pg_temp.as_user(b, 'select public.username_problem(''x'')') || '|42501',
      'defaults for new user|' || pg_temp.as_user_value(b, format('select concat_ws('','', show_in_suggestions::text, allow_messages_from, cardinality(learning_interests), is_public::text) from public.profiles where id = %L', b)) || '|true,friends,0,false'
    ])
  loop
    procedure_check := coalesce(procedure_check, 'unlabelled check|NULL|x');
    r := split_part(procedure_check, '|', 2);
    if left(r, length(split_part(procedure_check, '|', 3))) = split_part(procedure_check, '|', 3) then
      report := report || 'PASS  ' || split_part(procedure_check, '|', 1) || E'\n';
    else
      fails := fails + 1;
      report := report || 'FAIL  ' || split_part(procedure_check, '|', 1) || '  got: ' || r
                       || '  expected: ' || split_part(procedure_check, '|', 3) || E'\n';
    end if;
  end loop;

  -- anon cannot call the availability check
  begin
    execute 'set local role anon';
    perform public.check_username_available('anything');
    execute 'reset role';
    fails := fails + 1; report := report || 'FAIL  anon availability check was allowed' || E'\n';
  exception when insufficient_privilege then
    execute 'reset role';
    report := report || 'PASS  anon cannot call check_username_available' || E'\n';
  end;

  -- real users' usernames unchanged (only the two temporary users are new)
  if (select string_agg(id || ':' || coalesce(username, '-'), ',' order by id) from public.profiles where id not in (a, b))
     is distinct from existing_before then
    fails := fails + 1; report := report || 'FAIL  existing profiles changed' || E'\n';
  else
    report := report || 'PASS  existing profiles unchanged' || E'\n';
  end if;

  raise exception '%', 'TEST REPORT (rolled back)' || E'\n' || report
    || case when fails = 0 then 'ALL PASSED' else fails || ' FAILED' end;
end $$;
