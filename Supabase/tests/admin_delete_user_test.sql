-- Rolled-back test of public.admin_delete_user (run AFTER manual/apply_admin_delete_user.sql).
-- SAFE TO RUN: only temporary test accounts created inside this transaction are deleted, and the transaction
-- ends with 'TEST REPORT' (rolled back). Expected: "... ALL PASSED".
create temp table if not exists t_report (n serial, ok boolean, line text);
create or replace function pg_temp.new_user(p_email text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '', now(), '{}', '{}', now(), now());
  return v;
end $$;
create or replace function pg_temp.q(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
  execute 'set local role authenticated';
  begin execute p_sql into v; exception when others then v := 'ERR ' || sqlstate || ' ' || sqlerrm; end;
  execute 'reset role';
  perform set_config('request.jwt.claims', '', true);
  return coalesce(v, 'NULL');
end $$;
create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns void language plpgsql as $$
begin
  insert into t_report (ok, line) values (p_actual like p_expected, case when p_actual like p_expected then 'PASS  ' || p_label
    else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end);
end $$;
do $$
declare o uuid := (select id from public.profiles where role = 'owner'); x uuid; y uuid; rep uuid; report text; users_before int;
begin
  users_before := (select count(*) from auth.users);
  x := pg_temp.new_user('del_x@example.invalid'); y := pg_temp.new_user('del_y@example.invalid');
  update public.profiles set username = 'DelTestX' where id = x;
  update public.profiles set username = 'DelTestY' where id = y;
  rep := (pg_temp.q(y, format($q$select public.report_user(%L, 'spam', 'test report')->>'report_id'$q$, x)))::uuid;

  perform pg_temp.chk('regular user cannot delete', pg_temp.q(y, format($q$select public.admin_delete_user(%L, 'DelTestX', 'test')::text$q$, x)), 'ERR 42501 not_authorized');
  perform pg_temp.chk('owner account protected', pg_temp.q(o, format($q$select public.admin_delete_user(%L, 'x', 'test')->>'error'$q$, o)), 'protected_account');
  perform pg_temp.chk('reason required', pg_temp.q(o, format($q$select public.admin_delete_user(%L, 'DelTestX', '')->>'error'$q$, x)), 'reason_required');
  perform pg_temp.chk('wrong confirmation refused', pg_temp.q(o, format($q$select public.admin_delete_user(%L, 'deltestx', 'test')->>'error'$q$, x)), 'confirmation_mismatch');
  perform pg_temp.chk('still exists after refusals', (select count(*)::text from auth.users where id = x), '1');
  perform pg_temp.chk('owner deletes test user', pg_temp.q(o, format($q$select public.admin_delete_user(%L, 'DelTestX', 'Test deletion')->>'deleted'$q$, x)), 'true');
  perform pg_temp.chk('auth user removed', (select count(*)::text from auth.users where id = x), '0');
  perform pg_temp.chk('profile removed', (select count(*)::text from public.profiles where id = x), '0');
  perform pg_temp.chk('history kept with username', (select target_username from public.moderation_actions where target_user_id = x and action = 'delete_account'), 'DelTestX');
  perform pg_temp.chk('audit record kept', (select count(*)::text from public.admin_audit_log where action = 'user.delete' and target_id = x::text), '1');
  perform pg_temp.chk('report about the deleted user kept', (select reported_username from public.user_reports where id = rep), 'DelTestX');
  perform pg_temp.chk('no real account touched', (select count(*)::text from auth.users), (users_before + 1)::text);

  select string_agg(line, E'\n' order by n) || E'\n' || case when bool_and(ok) then 'ALL PASSED (' || count(*) || ' checks)'
         else count(*) filter (where not ok) || ' FAILED of ' || count(*) end into report from t_report;
  raise exception '%', 'TEST REPORT (rolled back)' || E'\n' || report;
end $$;
