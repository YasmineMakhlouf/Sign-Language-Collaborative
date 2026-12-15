-- Rolled-back test of migration sign_universe_guest_names: the OWNER signs guests' names in, letter by letter.
-- RUN IT AFTER THE MIGRATION IS APPLIED. Ends with 'TEST REPORT' (everything rolled back). Expected: "... ALL PASSED".
-- Temporary learner + temporary admin (both refused). Owner steps act as the real owner account (found by role) inside this
-- rolled-back transaction; no role is changed. No DROP / DELETE.
create temp table if not exists t_report (n serial, ok boolean, line text);
create or replace function pg_temp.new_user(p_email text, p_username text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '', now(), '{}',
          jsonb_build_object('display_name', p_username), now(), now());
  update public.profiles set username = p_username where id = v;
  return v;
end $$;
create or replace function pg_temp.q(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  if p_user is null then execute 'set local role anon';
  else
    perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
    execute 'set local role authenticated';
  end if;
  begin execute p_sql into v; exception when others then v := 'ERR ' || sqlstate || ' ' || sqlerrm; end;
  execute 'reset role';
  perform set_config('request.jwt.claims', '', true);
  return coalesce(v, 'NULL');
end $$;
create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns void language plpgsql as $$
begin
  insert into t_report (ok, line) values (coalesce(p_actual like p_expected, false), case when p_actual like p_expected then 'PASS  ' || p_label
    else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end);
end $$;
create or replace function pg_temp.j(p_user uuid, p_sql text) returns jsonb language plpgsql as $$
declare v text := pg_temp.q(p_user, p_sql);
begin
  if v like 'ERR%' then return jsonb_build_object('ok', false, 'error', v); end if;
  return v::jsonb;
end $$;
create or replace function pg_temp.results(p_attempt jsonb, p_conf numeric default 0.9) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('i', o - 1, 'label', x, 'model_key', p_attempt ->> 'model_key',
                                               'model_version', p_attempt ->> 'model_version', 'confidence', p_conf) order by o), '[]')
    from jsonb_array_elements_text(p_attempt -> 'letters') with ordinality t(x, o) $$;
create or replace function pg_temp.age(p_attempt jsonb) returns void language sql as $$
  update public.sign_universe_attempts set started_at = now() - interval '30 seconds' where id = (p_attempt ->> 'attempt_id')::uuid $$;
create or replace function pg_temp.gstart(p_user uuid, p_name text, p_id uuid default null) returns jsonb language plpgsql as $$
begin return pg_temp.j(p_user, format('select public.admin_sign_universe_guest_start(%L, %L::uuid)::text', p_name, p_id)); end $$;
create or replace function pg_temp.gsubmit(p_user uuid, p_attempt jsonb, p_results jsonb) returns jsonb language plpgsql as $$
begin return pg_temp.j(p_user, format('select public.admin_sign_universe_guest_submit(%L::uuid, %L::jsonb)::text', p_attempt ->> 'attempt_id', p_results)); end $$;
create or replace function pg_temp.psubmit(p_user uuid, p_attempt jsonb, p_results jsonb) returns jsonb language plpgsql as $$
begin return pg_temp.j(p_user, format('select public.sign_universe_submit(%L::uuid, %L::jsonb)::text', p_attempt ->> 'attempt_id', p_results)); end $$;

do $$
declare u uuid; adm uuid; own uuid; s jsonb; s2 jsonb; p jsonb; r jsonb; v jsonb; gid uuid; pos1 text; k int; before_ids uuid[];
begin
  before_ids := (select coalesce(array_agg(user_id), '{}') from public.sign_universe_entries);
  own := (select id from public.profiles where role = 'owner');
  u   := pg_temp.new_user('sug_u_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'sugu' || substr(md5(random()::text), 1, 6));
  adm := pg_temp.new_user('sug_a_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'suga' || substr(md5(random()::text), 1, 6));
  update public.profiles set role = 'admin' where id = adm;

  -- Owner only
  perform pg_temp.chk('learner cannot start a guest name', pg_temp.q(u, 'select public.admin_sign_universe_guest_start(''نور'', null)::text'), 'ERR 42501%');
  perform pg_temp.chk('admin cannot start a guest name', pg_temp.q(adm, 'select public.admin_sign_universe_guest_start(''نور'', null)::text'), 'ERR 42501%');
  perform pg_temp.chk('anon cannot start a guest name', pg_temp.q(null, 'select public.admin_sign_universe_guest_start(''نور'', null)::text'), 'ERR 42501%');
  perform pg_temp.chk('learner cannot submit a guest name',
    pg_temp.q(u, format('select public.admin_sign_universe_guest_submit(%L, ''[]'')::text', gen_random_uuid())), 'ERR 42501%');
  perform pg_temp.chk('admin cannot submit a guest name',
    pg_temp.q(adm, format('select public.admin_sign_universe_guest_submit(%L, ''[]'')::text', gen_random_uuid())), 'ERR 42501%');

  -- No more names without signing
  perform pg_temp.chk('owner: adding without signing is switched off',
    pg_temp.j(own, 'select public.admin_sign_universe_name_save(null, ''نور'')::text') ->> 'error', 'signing_required');
  perform pg_temp.chk('learner still refused there', pg_temp.q(u, 'select public.admin_sign_universe_name_save(null, ''نور'')::text'), 'ERR 42501%');

  -- Signing a guest's name: the same rules as a personal name
  perform pg_temp.chk('same name rules: أ refused with a suggestion', (pg_temp.gstart(own, 'أحمد') ->> 'error') || ' ' || (pg_temp.gstart(own, 'أحمد') ->> 'suggestion'),
    'unsupported_letters احمد');
  s := pg_temp.gstart(own, 'ياسمين');
  perform pg_temp.chk('owner starts a guest name: the server decides the letters', (s ->> 'ok') || ' ' || (s -> 'letters')::text,
    'true ["ya", "aleff", "seen", "meem", "ya", "nun"]');
  perform pg_temp.chk('...with the Alphabet model 1.0.0', (s ->> 'model_key') || ' ' || (s ->> 'model_version'), 'alphabet_v2_combined 1.0.0');
  perform pg_temp.chk('submitted at once -> too_fast', pg_temp.gsubmit(own, s, pg_temp.results(s)) ->> 'error', 'too_fast');
  perform pg_temp.age(s);
  perform pg_temp.chk('wrong letter -> wrong_letter', pg_temp.gsubmit(own, s, jsonb_set(pg_temp.results(s), '{2,label}', '"sheen"')) ->> 'error', 'wrong_letter');
  perform pg_temp.chk('missing letter -> letters_incomplete', pg_temp.gsubmit(own, s, pg_temp.results(s) - 5) ->> 'error', 'letters_incomplete');
  perform pg_temp.chk('Numbers model -> wrong_model',
    pg_temp.gsubmit(own, s, jsonb_set(pg_temp.results(s), '{0,model_key}', '"numbers_v2_handcount"')) ->> 'error', 'wrong_model');
  perform pg_temp.chk('low confidence -> low_confidence', pg_temp.gsubmit(own, s, pg_temp.results(s, 0.4)) ->> 'error', 'low_confidence');
  perform pg_temp.chk('a guest attempt cannot be submitted as a personal name', pg_temp.psubmit(own, s, pg_temp.results(s)) ->> 'error', 'attempt_not_found');
  r := pg_temp.gsubmit(own, s, pg_temp.results(s));
  perform pg_temp.chk('all six letters signed -> saved as a guest name',
    (r ->> 'ok') || ' ' || (r -> 'entry' ->> 'kind') || ' ' || (r -> 'entry' ->> 'name') || ' ' || (r -> 'entry' ->> 'verified'), 'true guest ياسمين true');
  gid := (r -> 'entry' ->> 'id')::uuid;
  perform pg_temp.chk('the same attempt can''t be used twice', pg_temp.gsubmit(own, s, pg_temp.results(s)) ->> 'error', 'attempt_closed');
  perform pg_temp.chk('guest name: no account, never "me"', ((r -> 'entry' ->> 'user_id') is null)::text || ' ' || (r -> 'entry' ->> 'me'), 'true false');
  perform pg_temp.chk('guest name stores its verification (model, version, confidence)',
    (select model_key || ' ' || model_version || ' ' || (abs(mean_confidence - 0.9) < 0.0001)::text || ' ' || (verified_at is not null)::text
       from public.sign_universe_curated where id = gid), 'alphabet_v2_combined 1.0.0 true true');
  perform pg_temp.chk('the owner''s personal name is not touched by a guest name',
    (select count(*)::text from public.sign_universe_entries where user_id = own and display_name = 'ياسمين' and verified_at > now() - interval '1 minute'), '0');
  perform pg_temp.chk('audited as a guest name', (select count(*)::text from public.admin_audit_log
    where action = 'sign_universe_guest_add' and actor_id = own and target_id = gid::text), '1');

  -- Everyone sees it as a guest name
  v := pg_temp.j(u, 'select public.sign_universe_list(0, 1000, null)::text');
  perform pg_temp.chk('learner sees the guest name, marked guest',
    (select (i ->> 'kind') || ' ' || (i ->> 'me') from jsonb_array_elements(v -> 'items') i where i ->> 'id' = gid::text), 'guest false');
  perform pg_temp.chk('Sima can play it', (pg_temp.j(u, format('select public.sign_universe_get_curated(%L)::text', gid)) -> 'entry' -> 'letters')::text,
    '["ya", "aleff", "seen", "meem", "ya", "nun"]');
  perform pg_temp.chk('management list says it was signed',
    (select i ->> 'verified' from jsonb_array_elements(pg_temp.j(own, 'select public.admin_sign_universe_names(0, 500)::text') -> 'items') i where i ->> 'id' = gid::text), 'true');

  -- Renaming means signing again
  pos1 := (select lat::text || lon::text from public.sign_universe_curated where id = gid);
  perform pg_temp.chk('re-signing an unknown name -> not_found', pg_temp.gstart(own, 'نور', gen_random_uuid()) ->> 'error', 'not_found');
  s := pg_temp.gstart(own, 'نور', gid);
  perform pg_temp.age(s);
  r := pg_temp.gsubmit(own, s, pg_temp.results(s));
  perform pg_temp.chk('rename by signing: same id, same place, new name',
    (r -> 'entry' ->> 'id') || ' ' || (r -> 'entry' ->> 'name') || ' ' || (select lat::text || lon::text from public.sign_universe_curated where id = gid),
    gid::text || ' نور ' || pos1);
  perform pg_temp.chk('...audited as a guest edit', (select count(*)::text from public.admin_audit_log
    where action = 'sign_universe_guest_edit' and actor_id = own and target_id = gid::text), '1');

  -- Guest and personal attempts don't interfere
  s := pg_temp.gstart(own, 'سارة');
  p := pg_temp.j(own, 'select public.sign_universe_start(''علي'', true)::text');
  perform pg_temp.chk('starting a personal name keeps the pending guest attempt',
    (select status from public.sign_universe_attempts where id = (s ->> 'attempt_id')::uuid), 'active');
  perform pg_temp.chk('a personal attempt cannot be submitted as a guest name', pg_temp.gsubmit(own, p, pg_temp.results(p)) ->> 'error', 'attempt_not_found');
  s2 := pg_temp.gstart(own, 'ليان');
  perform pg_temp.chk('a new guest attempt expires the previous guest attempt',
    (select status from public.sign_universe_attempts where id = (s ->> 'attempt_id')::uuid), 'expired');
  for k in 1 .. 25 loop perform pg_temp.gstart(own, 'نور'); end loop;
  perform pg_temp.chk('guest attempts don''t use up the personal limit',
    pg_temp.j(own, 'select public.sign_universe_start(''علي'', true)::text') ->> 'ok', 'true');
  perform pg_temp.chk('a learner''s personal flow is unchanged',
    pg_temp.j(u, 'select public.sign_universe_start(''نور'', true)::text') ->> 'ok', 'true');

  perform pg_temp.chk('existing entries preserved',
    ((select count(*) from public.sign_universe_entries where user_id = any (before_ids)) = cardinality(before_ids))::text, 'true');
end $$;

do $$
declare v text; f int;
begin
  select string_agg(line, E'\n' order by n), count(*) filter (where not ok) into v, f from t_report;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', v, (select count(*) from t_report), f, case when f = 0 then ' -- ALL PASSED' else '' end;
end $$;
