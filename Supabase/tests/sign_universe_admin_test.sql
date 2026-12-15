-- Rolled-back test of migrations sign_universe_admin_names + sign_universe_guest_names: extra names are OWNER-only and
-- signed in letter by letter (guest names); every account has one personal name.
-- RUN IT AFTER THE MIGRATION IS APPLIED. Ends with 'TEST REPORT' (everything rolled back). Expected: "... ALL PASSED".
-- Temporary learners and a temporary ADMIN (who must be refused). The owner role can't be given to a temporary user
-- (unique index profiles_single_owner + trigger profiles_protect_role), so the owner steps act as the real owner account,
-- found by its role, inside this rolled-back transaction. No role is changed for any real account. No DROP / DELETE.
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
create or replace function pg_temp.results(p_attempt jsonb) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('i', o - 1, 'label', x, 'model_key', p_attempt ->> 'model_key',
                                               'model_version', p_attempt ->> 'model_version', 'confidence', 0.9) order by o), '[]')
    from jsonb_array_elements_text(p_attempt -> 'letters') with ordinality t(x, o) $$;
-- Signs a personal name the normal way (start, wait, submit all letters).
create or replace function pg_temp.sign_name(p_user uuid, p_name text) returns jsonb language plpgsql as $$
declare s jsonb := pg_temp.j(p_user, format('select public.sign_universe_start(%L, true)::text', p_name));
begin
  if not coalesce((s ->> 'ok')::boolean, false) then return s; end if;
  update public.sign_universe_attempts set started_at = now() - interval '30 seconds' where id = (s ->> 'attempt_id')::uuid;
  return pg_temp.j(p_user, format('select public.sign_universe_submit(%L::uuid, %L::jsonb)::text', s ->> 'attempt_id', pg_temp.results(s)));
end $$;
-- Since sign_universe_guest_names, the owner adds / renames an extra name only by SIGNING it (guest start + submit).
create or replace function pg_temp.save(p_user uuid, p_id uuid, p_name text) returns jsonb language plpgsql as $$
declare s jsonb := pg_temp.j(p_user, format('select public.admin_sign_universe_guest_start(%L, %L::uuid)::text', p_name, p_id));
begin
  if not coalesce((s ->> 'ok')::boolean, false) then return s; end if;
  update public.sign_universe_attempts set started_at = now() - interval '30 seconds' where id = (s ->> 'attempt_id')::uuid;
  return pg_temp.j(p_user, format('select public.admin_sign_universe_guest_submit(%L::uuid, %L::jsonb)::text', s ->> 'attempt_id', pg_temp.results(s)));
end $$;
-- Visible items for a viewer: "kind:name" sorted.
create or replace function pg_temp.seen(p_viewer uuid) returns text language plpgsql as $$
declare v jsonb := pg_temp.j(p_viewer, 'select public.sign_universe_list(0, 1000, null)::text');
begin return coalesce((select string_agg((i ->> 'kind') || ':' || (i ->> 'name'), ',' order by i ->> 'kind', i ->> 'name') from jsonb_array_elements(v -> 'items') i), ''); end $$;

do $$
declare u uuid; u2 uuid; adm uuid; own uuid; v jsonb; r jsonb; n1 jsonb; n2 jsonb; id1 uuid; id2 uuid; pos1 text; ch bigint;
        before_ids uuid[]; feed_before bigint; extra_before int; p1 jsonb; p2 jsonb; p3 jsonb; all_ids text; k int;
begin
  before_ids := (select coalesce(array_agg(user_id), '{}') from public.sign_universe_entries);
  own := (select id from public.profiles where role = 'owner');
  extra_before := (select count(*) from public.sign_universe_curated where status <> 'removed');
  perform pg_temp.chk('exactly one owner account exists', (select count(*)::text from public.profiles where role = 'owner'), '1');
  u   := pg_temp.new_user('sua_u_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'suau' || substr(md5(random()::text), 1, 6));
  u2  := pg_temp.new_user('sua_v_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'suav' || substr(md5(random()::text), 1, 6));
  adm := pg_temp.new_user('sua_a_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'suaa' || substr(md5(random()::text), 1, 6));
  update public.profiles set role = 'admin' where id = adm;  -- A temporary ADMIN: must be refused like a learner.
  perform pg_temp.chk('a temporary user can be admin', (select role from public.profiles where id = adm), 'admin');
  begin
    update public.profiles set role = 'owner' where id = u;
    perform pg_temp.chk('a second owner is impossible', 'allowed', 'refused');
  exception when others then
    perform pg_temp.chk('a second owner is impossible', 'refused', 'refused');
  end;

  -- Who may manage extra names: the owner only
  perform pg_temp.chk('learner: can_manage_names false', pg_temp.j(u, 'select public.sign_universe_mine()::text') ->> 'can_manage_names', 'false');
  perform pg_temp.chk('admin: can_manage_names false', pg_temp.j(adm, 'select public.sign_universe_mine()::text') ->> 'can_manage_names', 'false');
  perform pg_temp.chk('owner: can_manage_names true', pg_temp.j(own, 'select public.sign_universe_mine()::text') ->> 'can_manage_names', 'true');
  for k in 1 .. 2 loop
    perform pg_temp.chk(case k when 1 then 'learner' else 'admin' end || ' cannot list extra names',
      pg_temp.q(case k when 1 then u else adm end, 'select public.admin_sign_universe_names(0, 10)::text'), 'ERR 42501%');
    perform pg_temp.chk(case k when 1 then 'learner' else 'admin' end || ' cannot add a name',
      pg_temp.q(case k when 1 then u else adm end, 'select public.admin_sign_universe_name_save(null, ''نور'')::text'), 'ERR 42501%');
    perform pg_temp.chk(case k when 1 then 'learner' else 'admin' end || ' cannot hide a name',
      pg_temp.q(case k when 1 then u else adm end, format('select public.admin_sign_universe_name_set_hidden(%L, true)::text', gen_random_uuid())), 'ERR 42501%');
    perform pg_temp.chk(case k when 1 then 'learner' else 'admin' end || ' cannot remove a name',
      pg_temp.q(case k when 1 then u else adm end, format('select public.admin_sign_universe_name_remove(%L)::text', gen_random_uuid())), 'ERR 42501%');
    perform pg_temp.chk(case k when 1 then 'learner' else 'admin' end || ' cannot read the extra-names table',
      pg_temp.q(case k when 1 then u else adm end, 'select count(*)::text from public.sign_universe_curated'), 'ERR 42501%');
  end loop;
  perform pg_temp.chk('anon cannot add a name', pg_temp.q(null, 'select public.admin_sign_universe_name_save(null, ''نور'')::text'), 'ERR 42501%');
  perform pg_temp.chk('even the owner cannot write the table directly',
    pg_temp.q(own, 'insert into public.sign_universe_curated (display_name, letters, lat, lon, tile) values (''x'', ''{nun,waw}'', 0, 0, 0) returning 1'), 'ERR 42501%');

  -- Learners: one personal name
  r := pg_temp.sign_name(u, 'نور');
  perform pg_temp.chk('learner signs a personal name', (r ->> 'ok') || ' ' || (r -> 'entry' ->> 'kind'), 'true personal');
  r := pg_temp.sign_name(u, 'سارة');
  perform pg_temp.chk('signing again updates the same single entry', (select count(*)::text || ' ' || max(display_name) from public.sign_universe_entries where user_id = u), '1 سارة');

  -- Owner: unlimited extra (guest) names, each signed letter by letter
  feed_before := (select count(*) from public.sign_universe_feed);
  n1 := pg_temp.save(own, null, 'ياسمين');
  n2 := pg_temp.save(own, null, 'ليان');
  perform pg_temp.chk('owner adds a name', (n1 ->> 'ok') || ' ' || (n1 -> 'entry' ->> 'kind') || ' ' || (n1 -> 'entry' ->> 'name'), 'true guest ياسمين');
  id1 := (n1 -> 'entry' ->> 'id')::uuid; id2 := (n2 -> 'entry' ->> 'id')::uuid;
  for k in 1 .. 25 loop perform pg_temp.save(own, null, 'نور'); end loop;
  perform pg_temp.chk('owner adds many names (no limit)',
    ((pg_temp.j(own, 'select public.admin_sign_universe_names(0, 500)::text') ->> 'total')::int - extra_before)::text, '27');
  perform pg_temp.chk('each extra name has its own id', (id1 <> id2)::text, 'true');
  perform pg_temp.chk('same name rules: unsupported letters refused with a suggestion',
    (pg_temp.save(own, null, 'أحمد') ->> 'error') || ' ' || (pg_temp.save(own, null, 'أحمد') ->> 'suggestion'), 'unsupported_letters احمد');
  perform pg_temp.chk('same name rules: Latin refused', pg_temp.save(own, null, 'Ali') ->> 'error', 'invalid_characters');
  perform pg_temp.chk('extra name has no account and is not "me"',
    (select (created_by = own)::text || ' ' || (n1 -> 'entry' ->> 'user_id' is null)::text || ' ' || (n1 -> 'entry' ->> 'me') from public.sign_universe_curated where id = id1),
    'true true false');
  perform pg_temp.chk('stable place from its own id',
    (select (abs(lat - (public.sign_universe_position_seed('sign-universe:curated:' || id1::text) ->> 'lat')::float8) < 1e-9)::text
       from public.sign_universe_curated where id = id1), 'true');
  perform pg_temp.chk('extra names reach the Realtime feed', ((select count(*) from public.sign_universe_feed) >= feed_before + 27)::text, 'true');
  perform pg_temp.chk('audited as the owner', (select count(*)::text || ' ' || min(actor_role) from public.admin_audit_log
    where action = 'sign_universe_guest_add' and actor_id = own and created_at >= now()), '27 owner');

  -- Everyone sees both kinds, clearly marked
  perform pg_temp.chk('learner sees personal and extra names', pg_temp.seen(u2), '%guest:ياسمين%personal:سارة%');
  v := pg_temp.j(u2, 'select public.sign_universe_list(0, 1000, null)::text');
  perform pg_temp.chk('extra names never carry a user id or "me"',
    (select count(*)::text from jsonb_array_elements(v -> 'items') i where i ->> 'kind' in ('curated', 'guest') and (i ->> 'user_id' is not null or (i ->> 'me')::boolean)), '0');
  perform pg_temp.chk('the owner''s own extra names are not "me" either',
    (select count(*)::text from jsonb_array_elements(pg_temp.j(own, 'select public.sign_universe_list(0, 1000, null)::text') -> 'items') i
      where i ->> 'kind' in ('curated', 'guest') and (i ->> 'me')::boolean), '0');
  perform pg_temp.chk('overview counts both kinds',
    (pg_temp.j(u2, 'select public.sign_universe_overview()::text') ->> 'total'),
    (27 + extra_before + (select count(*) from public.sign_universe_entries e where public.sign_universe_visible(e.user_id, e.status, e.is_public, u2)))::text);
  perform pg_temp.chk('Sima can play an extra name', (pg_temp.j(u2, format('select public.sign_universe_get_curated(%L)::text', id1)) -> 'entry' -> 'letters')::text,
    '["ya", "aleff", "seen", "meem", "ya", "nun"]');

  -- Paging across both kinds: every item exactly once
  p1 := pg_temp.j(u2, 'select public.sign_universe_list(0, 10, null)::text');
  p2 := pg_temp.j(u2, format('select public.sign_universe_list(%s, 10, null)::text', p1 ->> 'next_after'));
  p3 := pg_temp.j(u2, format('select public.sign_universe_list(%s, 1000, null)::text', p2 ->> 'next_after'));
  select string_agg(x, ',' order by x) into all_ids from (
    select i ->> 'id' x from jsonb_array_elements((p1 -> 'items') || (p2 -> 'items') || (p3 -> 'items')) i) t;
  perform pg_temp.chk('paging: no duplicates and nothing missing',
    ((select count(distinct x) from unnest(string_to_array(all_ids, ',')) x) = jsonb_array_length(v -> 'items')
     and jsonb_array_length((p1 -> 'items') || (p2 -> 'items') || (p3 -> 'items')) = jsonb_array_length(v -> 'items'))::text, 'true');
  perform pg_temp.chk('paging: page 1 says there is more', p1 ->> 'has_more', 'true');

  -- Edit, hide, show, remove
  pos1 := (select lat::text || lon::text from public.sign_universe_curated where id = id1);
  ch := (pg_temp.j(u2, 'select public.sign_universe_overview()::text') ->> 'change_seq')::bigint;
  r := pg_temp.save(own, id1, 'تالا');
  perform pg_temp.chk('rename keeps the id and the place', (r -> 'entry' ->> 'id') || ' ' || (select lat::text || lon::text from public.sign_universe_curated where id = id1),
    id1::text || ' ' || pos1);
  v := pg_temp.j(u2, format('select public.sign_universe_changes(%s, 200)::text', ch));
  perform pg_temp.chk('rename reaches other users as a change', (select string_agg((i ->> 'kind') || ':' || (i ->> 'name') || ':' || (i ->> 'visible'), ',')
    from jsonb_array_elements(v -> 'items') i where i ->> 'id' = id1::text), 'guest:تالا:true');
  perform pg_temp.chk('hide', pg_temp.j(own, format('select public.admin_sign_universe_name_set_hidden(%L, true)::text', id1)) ->> 'status', 'hidden');
  perform pg_temp.chk('...hidden from everyone', (pg_temp.seen(u2) like '%تالا%')::text, 'false');
  perform pg_temp.chk('...playback refused', pg_temp.j(u2, format('select public.sign_universe_get_curated(%L)::text', id1)) ->> 'error', 'not_found');
  v := pg_temp.j(u2, format('select public.sign_universe_changes(%s, 200)::text', ch));
  perform pg_temp.chk('...change says "not visible" without the name',
    (select string_agg(coalesce(i ->> 'name', '-') || ':' || (i ->> 'visible'), ',') from jsonb_array_elements(v -> 'items') i where i ->> 'id' = id1::text), '-:false');
  perform pg_temp.chk('...still in the owner''s list as hidden',
    (select i ->> 'status' from jsonb_array_elements(pg_temp.j(own, 'select public.admin_sign_universe_names(0, 500)::text') -> 'items') i where i ->> 'id' = id1::text), 'hidden');
  perform pg_temp.chk('show again', pg_temp.j(own, format('select public.admin_sign_universe_name_set_hidden(%L, false)::text', id1)) ->> 'status', 'active');
  perform pg_temp.chk('...visible again', (pg_temp.seen(u2) like '%guest:تالا%')::text, 'true');
  perform pg_temp.chk('remove', pg_temp.j(own, format('select public.admin_sign_universe_name_remove(%L)::text', id2)) ->> 'ok', 'true');
  perform pg_temp.chk('...gone for everyone', (pg_temp.seen(u2) like '%ليان%')::text, 'false');
  perform pg_temp.chk('...gone from the owner''s list', ((pg_temp.j(own, 'select public.admin_sign_universe_names(0, 500)::text') ->> 'total')::int - extra_before)::text, '26');
  perform pg_temp.chk('...row kept empty (for the feed)', (select status || ' [' || display_name || '] ' || cardinality(letters) from public.sign_universe_curated where id = id2), 'removed [] 0');
  perform pg_temp.chk('...a removed name cannot be edited', pg_temp.save(own, id2, 'نور') ->> 'error', 'not_found');
  perform pg_temp.chk('...or removed twice', pg_temp.j(own, format('select public.admin_sign_universe_name_remove(%L)::text', id2)) ->> 'error', 'not_found');
  perform pg_temp.chk('hide / show / edit / remove audited',
    (select count(*)::text from public.admin_audit_log where actor_id = own and created_at >= now()
       and action in ('sign_universe_guest_edit', 'sign_universe_name_hide', 'sign_universe_name_show', 'sign_universe_name_remove')), '4');

  -- Every role has ONE personal name, separate from extra names
  r := pg_temp.sign_name(adm, 'علي');
  perform pg_temp.chk('admin signs one personal name like everyone', (r ->> 'ok') || ' ' || (r -> 'entry' ->> 'kind'), 'true personal');
  r := pg_temp.sign_name(own, 'محمد');
  perform pg_temp.chk('owner signs a personal name too', (r ->> 'ok') || ' ' || (r -> 'entry' ->> 'kind') || ' ' || (r -> 'entry' ->> 'me'), 'true personal true');
  r := pg_temp.sign_name(own, 'ياسمين');
  perform pg_temp.chk('...owner still has ONE personal entry (updated), separate from the extra names',
    (select count(*)::text || ' ' || max(display_name) from public.sign_universe_entries where user_id = own) || ' ' ||
    (pg_temp.j(own, 'select public.sign_universe_mine()::text') -> 'entry' ->> 'kind'), '1 ياسمين personal');
  -- Remove first, then read in a separate statement (one statement sees one snapshot).
  r := pg_temp.j(u, 'select public.sign_universe_remove()::text');
  perform pg_temp.chk('a learner can only remove their own personal name',
    (r ->> 'ok') || ' ' ||
    (select status from public.sign_universe_entries where user_id = own) || ' ' ||
    (select status from public.sign_universe_entries where user_id = u), 'true active removed');

  -- Nothing existing was lost
  perform pg_temp.chk('existing entries preserved',
    ((select count(*) from public.sign_universe_entries where user_id = any (before_ids)) = cardinality(before_ids))::text, 'true');
end $$;

do $$
declare v text; f int;
begin
  select string_agg(line, E'\n' order by n), count(*) filter (where not ok) into v, f from t_report;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', v, (select count(*) from t_report), f, case when f = 0 then ' -- ALL PASSED' else '' end;
end $$;
