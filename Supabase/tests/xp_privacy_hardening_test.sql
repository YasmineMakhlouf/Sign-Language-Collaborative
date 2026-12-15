-- Rolled-back test of ../manual/proposed_xp_privacy_hardening.sql. Run it in ONE request AFTER pasting the proposal above
-- it (or after applying it). Ends with 'TEST REPORT' (everything rolled back).
create temp table if not exists t_report (n serial, ok boolean, line text);
do $$
declare a uuid := gen_random_uuid(); b uuid := gen_random_uuid(); r1 text; r2 text; r3 text; r4 text; r5 text; r6 text;
begin
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (a, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', 'ph_a_' || substr(md5(random()::text),1,8) || '@test.invalid', '', now(), '{}', '{}', now(), now()),
         (b, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', 'ph_b_' || substr(md5(random()::text),1,8) || '@test.invalid', '', now(), '{}', '{}', now(), now());
  update public.profiles set username = 'phtest' || substr(md5(id::text),1,6), username_chosen = true, show_on_leaderboard = false where id = a;
  update public.profiles set username = 'phtest' || substr(md5(id::text),1,6), username_chosen = true where id = b;
  insert into public.xp_transactions (user_id, source_type, amount, award_key) values (a, 'adjustment', 50, 'phtest:' || a), (b, 'adjustment', 20, 'phtest:' || b);

  perform set_config('request.jwt.claims', json_build_object('sub', b, 'role', 'authenticated')::text, true);
  execute 'set local role authenticated';
  begin perform public.get_leaderboard('all_time', false, 100); r1 := 'allowed'; exception when insufficient_privilege then r1 := 'refused'; end;
  select count(*)::text into r2 from public.xp_transactions where user_id = b;
  select (public.get_my_stats() ->> 'total_xp') into r3;
  select (public.get_weekly_leaderboard(0, 50, 0) -> 'me' ->> 'weekly_xp') into r4;
  select count(*)::text into r5 from jsonb_array_elements(public.get_weekly_leaderboard(0, 50, 0) -> 'items') i where (i ->> 'user_id')::uuid = a;
  begin insert into public.xp_transactions (user_id, source_type, amount, award_key) values (b, 'bonus', 5, 'phtest2:' || b); r6 := 'allowed';
  exception when insufficient_privilege then r6 := 'refused'; end;
  execute 'reset role';
  perform set_config('request.jwt.claims', '', true);
  insert into t_report (ok, line) values
    (r1 = 'refused', 'legacy get_leaderboard refused for learners: ' || r1),
    (r2 = '1', 'learner still reads own XP rows (Progress page): ' || r2),
    (r3 = '20', 'get_my_stats still works: ' || r3),
    (r4 = '20', 'weekly leaderboard still works: ' || r4),
    (r5 = '0', 'opted-out learner still hidden there: ' || r5),
    (r6 = 'refused', 'learner insert into the ledger refused: ' || r6),
    (has_function_privilege('authenticated', 'public.submit_game_session(uuid, jsonb)', 'execute'), 'XP-awarding functions still executable by learners');
end $$;
do $$
declare v text; f int;
begin
  select string_agg(case when ok then 'PASS  ' else 'FAIL  ' end || line, E'\n' order by n), count(*) filter (where not ok) into v, f from t_report;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', v, (select count(*) from t_report), f, case when f = 0 then ' -- ALL PASSED' else '' end;
end $$;
