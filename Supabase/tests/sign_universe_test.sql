-- Rolled-back test of migration sign_universe (Sign Universe / عالم الإشارات).
-- RUN IT AFTER THE MIGRATION IS APPLIED. Temporary users only; ends with 'TEST REPORT' (everything rolled back).
-- Expected last line: "... ALL PASSED".
-- The name and position vectors are the same as the app's standalone test (Assets/Tests/SignUniverse), so this also
-- proves that the server's rules equal the app's ArabicNameSpeller / UniversePlacement.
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
-- Results for every letter of an attempt, as the app sends them.
create or replace function pg_temp.results(p_attempt jsonb, p_conf numeric default 0.9) returns jsonb language sql as $$
  select coalesce(jsonb_agg(jsonb_build_object('i', o - 1, 'label', x, 'model_key', p_attempt ->> 'model_key',
                                               'model_version', p_attempt ->> 'model_version', 'confidence', p_conf) order by o), '[]')
    from jsonb_array_elements_text(p_attempt -> 'letters') with ordinality t(x, o) $$;
-- Pretend the attempt started p_seconds ago (the server measures the time itself).
create or replace function pg_temp.age(p_attempt jsonb, p_seconds int) returns void language sql as $$
  update public.sign_universe_attempts set started_at = now() - make_interval(secs => p_seconds) where id = (p_attempt ->> 'attempt_id')::uuid $$;
create or replace function pg_temp.submit(p_user uuid, p_attempt jsonb, p_results jsonb) returns jsonb language plpgsql as $$
begin return pg_temp.j(p_user, format('select public.sign_universe_submit(%L::uuid, %L::jsonb)::text', p_attempt ->> 'attempt_id', p_results)); end $$;
create or replace function pg_temp.start(p_user uuid, p_name text, p_public boolean default true) returns jsonb language plpgsql as $$
begin return pg_temp.j(p_user, format('select public.sign_universe_start(%L, %L)::text', p_name, p_public)); end $$;
-- The names p_viewer sees on the sphere (comma separated, sorted).
create or replace function pg_temp.seen(p_viewer uuid) returns text language plpgsql as $$
declare v jsonb := pg_temp.j(p_viewer, 'select public.sign_universe_list(0, 1000, null)::text');
begin return coalesce((select string_agg(i ->> 'name', ',' order by i ->> 'name') from jsonb_array_elements(v -> 'items') i), ''); end $$;

do $$
declare a uuid; b uuid; c uuid; d uuid; s jsonb; r jsonb; v jsonb; lat1 text; ch bigint; xp_before bigint; k int;
        blocked_seen text; blocked_changes text;
begin
  a := pg_temp.new_user('su_a_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'sutesta' || substr(md5(random()::text), 1, 6));
  b := pg_temp.new_user('su_b_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'sutestb' || substr(md5(random()::text), 1, 6));
  c := pg_temp.new_user('su_c_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'sutestc' || substr(md5(random()::text), 1, 6));
  d := pg_temp.new_user('su_d_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'sutestd' || substr(md5(random()::text), 1, 6));
  update public.profiles set role = 'admin' where id = c;

  -- Same name rules as the app
  v := public.sign_universe_letters(E'نور');
  perform pg_temp.chk('letters نور -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok nun,waw,ra');
  v := public.sign_universe_letters(E'ياسمين');
  perform pg_temp.chk('letters ياسمين -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok ya,aleff,seen,meem,ya,nun');
  v := public.sign_universe_letters(E'سارة');
  perform pg_temp.chk('letters سارة -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok seen,aleff,ra,toot');
  v := public.sign_universe_letters(E'محمد');
  perform pg_temp.chk('letters محمد -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok meem,haa,meem,dal');
  v := public.sign_universe_letters(E'علا');
  perform pg_temp.chk('letters علا -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok ain,la');
  v := public.sign_universe_letters(E'لانا');
  perform pg_temp.chk('letters لانا -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok la,nun,aleff');
  v := public.sign_universe_letters(E'الياس');
  perform pg_temp.chk('letters الياس -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok aleff,laam,ya,aleff,seen');
  v := public.sign_universe_letters(E'ليان');
  perform pg_temp.chk('letters ليان -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok laam,ya,aleff,nun');
  v := public.sign_universe_letters(E'تالا');
  perform pg_temp.chk('letters تالا -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok taa,aleff,la');
  v := public.sign_universe_letters(E'ظافر');
  perform pg_temp.chk('letters ظافر -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok dha,aleff,fa,ra');
  v := public.sign_universe_letters(E'طه');
  perform pg_temp.chk('letters طه -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok ta,ha');
  v := public.sign_universe_letters(E'  نور   الهدى ');
  perform pg_temp.chk('letters   نور   الهدى  -> unsupported_letters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'unsupported_letters نور الهدي');
  v := public.sign_universe_letters(E'نور الهدي');
  perform pg_temp.chk('letters نور الهدي -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok nun,waw,ra,aleff,laam,ha,dal,ya');
  v := public.sign_universe_letters(E'مُحَمَّد');
  perform pg_temp.chk('letters مُحَمَّد -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok meem,haa,meem,dal');
  v := public.sign_universe_letters(E'نــور');
  perform pg_temp.chk('letters نــور -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok nun,waw,ra');
  v := public.sign_universe_letters(E'نور\tعلي');
  perform pg_temp.chk('letters نور\tعلي -> ok', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'ok nun,waw,ra,ain,laam,ya');
  v := public.sign_universe_letters(E'أحمد');
  perform pg_temp.chk('letters أحمد -> unsupported_letters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'unsupported_letters احمد');
  v := public.sign_universe_letters(E'إيمان');
  perform pg_temp.chk('letters إيمان -> unsupported_letters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'unsupported_letters ايمان');
  v := public.sign_universe_letters(E'آدم');
  perform pg_temp.chk('letters آدم -> unsupported_letters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'unsupported_letters ادم');
  v := public.sign_universe_letters(E'مصطفى');
  perform pg_temp.chk('letters مصطفى -> unsupported_letters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'unsupported_letters مصطفي');
  v := public.sign_universe_letters(E'هناء');
  perform pg_temp.chk('letters هناء -> unsupported_letters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'unsupported_letters ');
  v := public.sign_universe_letters(E'رئيف');
  perform pg_temp.chk('letters رئيف -> unsupported_letters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'unsupported_letters ');
  v := public.sign_universe_letters(E'مؤمن');
  perform pg_temp.chk('letters مؤمن -> unsupported_letters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'unsupported_letters ');
  v := public.sign_universe_letters(E'کریم');
  perform pg_temp.chk('letters کریم -> unsupported_letters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'unsupported_letters كريم');
  v := public.sign_universe_letters(E'Yasmine');
  perform pg_temp.chk('letters Yasmine -> invalid_characters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'invalid_characters ');
  v := public.sign_universe_letters(E'نور1');
  perform pg_temp.chk('letters نور1 -> invalid_characters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'invalid_characters ');
  v := public.sign_universe_letters(E'نور!');
  perform pg_temp.chk('letters نور! -> invalid_characters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'invalid_characters ');
  v := public.sign_universe_letters(E'نور😀');
  perform pg_temp.chk('letters نور😀 -> invalid_characters', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'invalid_characters ');
  v := public.sign_universe_letters(E'');
  perform pg_temp.chk('letters  -> empty', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'empty ');
  v := public.sign_universe_letters(E'    ');
  perform pg_temp.chk('letters      -> empty', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'empty ');
  v := public.sign_universe_letters(E'ـــ');
  perform pg_temp.chk('letters ـــ -> empty', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'empty ');
  v := public.sign_universe_letters(E'ن');
  perform pg_temp.chk('letters ن -> too_short', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'too_short ');
  v := public.sign_universe_letters(E'لا');
  perform pg_temp.chk('letters لا -> too_short', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'too_short ');
  v := public.sign_universe_letters(E'نور علي سارة محمد');
  perform pg_temp.chk('letters نور علي سارة محمد -> too_many_words', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'too_many_words ');
  v := public.sign_universe_letters(E'عبدالرحمنعبدالرحمن');
  perform pg_temp.chk('letters عبدالرحمنعبدالرحمن -> too_long', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'too_long ');
  v := public.sign_universe_letters(E'ابتثجحخدذرزسشصضطظعغفقكلمنهوي ابتثجحخدذرزسش');
  perform pg_temp.chk('letters ابتثجحخدذرزسشصضطظعغفقكلمنهوي ابتثجحخدذرزسش -> too_long', case when (v->>'ok')::boolean then 'ok ' || coalesce((select string_agg(x, ',' order by o) from jsonb_array_elements_text(v->'letters') with ordinality t(x,o)), '') else (v->>'error') || ' ' || coalesce(v->>'suggestion', '') end, 'too_long ');

  -- Same positions as the app
  v := public.sign_universe_position('6513270e-269e-0d37-f2a7-4de452e6b438'::uuid);
  perform pg_temp.chk('position 6513270e-269e-0d37-f2a7-4de452e6b438', (abs((v->>'lat')::float8 - 61.018252166) < 1e-6 and abs((v->>'lon')::float8 - 112.239357512) < 1e-6 and (v->>'tile')::int = 259)::text, 'true');
  v := public.sign_universe_position('d23f0824-128b-2f33-0c5c-7fd0a6a3a450'::uuid);
  perform pg_temp.chk('position d23f0824-128b-2f33-0c5c-7fd0a6a3a450', (abs((v->>'lat')::float8 - 17.752287453) < 1e-6 and abs((v->>'lon')::float8 - -17.082779584) < 1e-6 and (v->>'tile')::int = 178)::text, 'true');
  v := public.sign_universe_position('9531985d-5d9d-c9f8-1818-e811892f902b'::uuid);
  perform pg_temp.chk('position 9531985d-5d9d-c9f8-1818-e811892f902b', (abs((v->>'lat')::float8 - 14.531776414) < 1e-6 and abs((v->>'lon')::float8 - -22.685305271) < 1e-6 and (v->>'tile')::int = 154)::text, 'true');
  v := public.sign_universe_position('36f675cc-81e7-4ef5-e8e2-5d940ed90475'::uuid);
  perform pg_temp.chk('position 36f675cc-81e7-4ef5-e8e2-5d940ed90475', (abs((v->>'lat')::float8 - 21.605884198) < 1e-6 and abs((v->>'lon')::float8 - -15.789922066) < 1e-6 and (v->>'tile')::int = 178)::text, 'true');
  v := public.sign_universe_position('6b0d549b-6f03-675a-1600-a35a099950d8'::uuid);
  perform pg_temp.chk('position 6b0d549b-6f03-675a-1600-a35a099950d8', (abs((v->>'lat')::float8 - 46.309810790) < 1e-6 and abs((v->>'lon')::float8 - -74.800785352) < 1e-6 and (v->>'tile')::int = 223)::text, 'true');
  v := public.sign_universe_position('8d116ece-1738-f7d9-3d9c-172411e20b8f'::uuid);
  perform pg_temp.chk('position 8d116ece-1738-f7d9-3d9c-172411e20b8f', (abs((v->>'lat')::float8 - 7.385289526) < 1e-6 and abs((v->>'lon')::float8 - -0.879337415) < 1e-6 and (v->>'tile')::int = 155)::text, 'true');
  v := public.sign_universe_position('90c192cf-d3ac-94af-0f21-ddb66cad4a26'::uuid);
  perform pg_temp.chk('position 90c192cf-d3ac-94af-0f21-ddb66cad4a26', (abs((v->>'lat')::float8 - 4.202768036) < 1e-6 and abs((v->>'lon')::float8 - -36.699552163) < 1e-6 and (v->>'tile')::int = 153)::text, 'true');
  v := public.sign_universe_position('a170b338-3926-3059-f28c-105d1fb17c23'::uuid);
  perform pg_temp.chk('position a170b338-3926-3059-f28c-105d1fb17c23', (abs((v->>'lat')::float8 - 21.410734782) < 1e-6 and abs((v->>'lon')::float8 - 69.053390119) < 1e-6 and (v->>'tile')::int = 184)::text, 'true');

  -- Access
  perform pg_temp.chk('anon cannot list', pg_temp.q(null, 'select public.sign_universe_list(0, 10, null)::text'), 'ERR 42501%');
  perform pg_temp.chk('anon cannot start', pg_temp.q(null, 'select public.sign_universe_start(''نور'', true)::text'), 'ERR 42501%');
  perform pg_temp.chk('learner cannot read the entries table', pg_temp.q(a, 'select count(*)::text from public.sign_universe_entries'), 'ERR 42501%');
  perform pg_temp.chk('learner cannot insert an entry directly',
    pg_temp.q(a, format('insert into public.sign_universe_entries (user_id, display_name, letters, verified_at, lat, lon, tile) values (%L, ''x'', ''{nun,waw}'', now(), 0, 0, 0) returning 1', a)), 'ERR 42501%');
  perform pg_temp.chk('learner cannot read attempts', pg_temp.q(a, 'select count(*)::text from public.sign_universe_attempts'), 'ERR 42501%');
  perform pg_temp.chk('learner can read the feed (change numbers only)', pg_temp.q(a, 'select (count(*) >= 0)::text from public.sign_universe_feed'), 'true');
  perform pg_temp.chk('the feed has no name / user columns',
    (select string_agg(column_name::text, ',' order by ordinal_position) from information_schema.columns where table_schema = 'public' and table_name = 'sign_universe_feed'), 'seq,created_at');
  perform pg_temp.chk('the feed is published to Realtime',
    (select count(*)::text from pg_publication_tables where pubname = 'supabase_realtime' and tablename = 'sign_universe_feed'), '1');
  perform pg_temp.chk('non-staff cannot hide names', pg_temp.q(b, format('select public.admin_sign_universe_hide(%L, true, ''x'')::text', a)), 'ERR 42501%');

  -- Starting
  s := pg_temp.start(a, 'أحمد');
  perform pg_temp.chk('start refuses أ with a suggestion', (s ->> 'error') || ' ' || (s ->> 'suggestion'), 'unsupported_letters احمد');
  s := pg_temp.start(a, ' مُحَمَّد ');
  perform pg_temp.chk('start: the server decides the letters', (s ->> 'ok') || ' ' || (s -> 'letters')::text, 'true ["meem", "haa", "meem", "dal"]');
  perform pg_temp.chk('start: Alphabet model 1.0.0', (s ->> 'model_key') || ' ' || (s ->> 'model_version'), 'alphabet_v2_combined 1.0.0');
  perform pg_temp.chk('start: name kept with its diacritics, trimmed', s ->> 'name', 'مُحَمَّد');

  -- Evidence checks
  perform pg_temp.chk('submitted at once -> too_fast', pg_temp.submit(a, s, pg_temp.results(s)) ->> 'error', 'too_fast');
  perform pg_temp.age(s, 30);
  perform pg_temp.chk('missing letter -> letters_incomplete', pg_temp.submit(a, s, pg_temp.results(s) - 3) ->> 'error', 'letters_incomplete');
  perform pg_temp.chk('wrong letter -> wrong_letter', pg_temp.submit(a, s, jsonb_set(pg_temp.results(s), '{1,label}', '"ha"')) ->> 'error', 'wrong_letter');
  perform pg_temp.chk('Numbers model -> wrong_model',
    pg_temp.submit(a, s, jsonb_set(pg_temp.results(s), '{0,model_key}', '"numbers_v2_handcount"')) ->> 'error', 'wrong_model');
  perform pg_temp.chk('old version -> wrong_model', pg_temp.submit(a, s, jsonb_set(pg_temp.results(s), '{2,model_version}', '"0.9.0"')) ->> 'error', 'wrong_model');
  perform pg_temp.chk('confidence 0.5 -> low_confidence', pg_temp.submit(a, s, pg_temp.results(s, 0.5)) ->> 'error', 'low_confidence');
  perform pg_temp.chk('confidence 1.5 -> low_confidence', pg_temp.submit(a, s, pg_temp.results(s, 1.5)) ->> 'error', 'low_confidence');
  perform pg_temp.chk('B cannot submit A''s attempt', pg_temp.submit(b, s, pg_temp.results(s)) ->> 'error', 'attempt_not_found');
  r := pg_temp.submit(a, s, pg_temp.results(s));
  perform pg_temp.chk('correct letters -> saved', (r ->> 'ok') || ' ' || (r -> 'entry' ->> 'name'), 'true مُحَمَّد');
  perform pg_temp.chk('the same attempt can''t be used twice', pg_temp.submit(a, s, pg_temp.results(s)) ->> 'error', 'attempt_closed');
  perform pg_temp.chk('Unicode stored exactly', (select display_name from public.sign_universe_entries where user_id = a), 'مُحَمَّد');
  perform pg_temp.chk('normalized name without diacritics', (select normalized_name from public.sign_universe_entries where user_id = a), 'محمد');
  perform pg_temp.chk('stored position = sign_universe_position(user id)',
    (select (abs(lat - (public.sign_universe_position(a) ->> 'lat')::float8) < 1e-9)::text from public.sign_universe_entries where user_id = a), 'true');
  lat1 := (select lat::text || lon::text from public.sign_universe_entries where user_id = a);

  -- Visibility
  perform pg_temp.chk('B sees A''s name', pg_temp.seen(b), '%مُحَمَّد%');
  perform pg_temp.chk('list items carry no letters / email / confidence',
    (select string_agg(kk, ',' order by kk) from jsonb_object_keys((select i from jsonb_array_elements(pg_temp.j(b, 'select public.sign_universe_list(0, 1000, null)::text') -> 'items') i where i ->> 'id' = a::text)) kk),
    'change_seq,id,kind,lat,lon,me,name,seq,tile,user_id');
  v := pg_temp.j(b, 'select public.sign_universe_overview()::text');
  perform pg_temp.chk('overview counts A', ((v ->> 'total')::int >= 1)::text, 'true');
  perform pg_temp.chk('get returns the letters for Sima', (pg_temp.j(b, format('select public.sign_universe_get(%L)::text', a)) -> 'entry' -> 'letters')::text,
    '["meem", "haa", "meem", "dal"]');
  perform pg_temp.chk('A hides the name from others', pg_temp.j(a, 'select public.sign_universe_set_public(false)::text') ->> 'ok', 'true');
  perform pg_temp.chk('...B no longer sees it', (pg_temp.seen(b) like '%مُحَمَّد%')::text, 'false');
  perform pg_temp.chk('...B cannot get it', pg_temp.j(b, format('select public.sign_universe_get(%L)::text', a)) ->> 'error', 'not_found');
  perform pg_temp.chk('...A still sees it', pg_temp.seen(a), '%مُحَمَّد%');
  ch := (pg_temp.j(b, 'select public.sign_universe_overview()::text') ->> 'change_seq')::bigint;
  perform pg_temp.j(a, 'select public.sign_universe_set_public(true)::text');
  v := pg_temp.j(b, format('select public.sign_universe_changes(%s, 200)::text', ch));
  perform pg_temp.chk('changes report the update to B',
    (select count(*)::text from jsonb_array_elements(v -> 'items') i where i ->> 'user_id' = a::text and (i ->> 'visible')::boolean), '1');
  perform pg_temp.chk('the change reached the Realtime feed', (select (count(*) >= 1)::text from public.sign_universe_feed where seq > ch), 'true');
  -- The block lives only inside a sub-transaction that is rolled back; nothing to undo by hand.
  begin
    insert into public.user_blocks (blocker_id, blocked_id) values (b, a) on conflict do nothing;
    blocked_seen := (pg_temp.seen(b) like '%مُحَمَّد%')::text;
    v := pg_temp.j(b, format('select public.sign_universe_changes(%s, 200)::text', ch));
    blocked_changes := (select coalesce(string_agg(coalesce(i ->> 'name', '-') || ' ' || (i ->> 'visible'), ','), '')
                          from jsonb_array_elements(v -> 'items') i where i ->> 'user_id' = a::text);
    raise exception using errcode = 'P0099';
  exception when sqlstate 'P0099' then null;
  end;
  perform pg_temp.chk('blocked: B no longer sees A', blocked_seen, 'false');
  perform pg_temp.chk('blocked: changes give B no name for A', blocked_changes, '- false');
  perform pg_temp.chk('...block undone again', (pg_temp.seen(b) like '%مُحَمَّد%')::text, 'true');
  insert into public.account_moderation (user_id, status) values (a, 'banned') on conflict (user_id) do update set status = 'banned';
  perform pg_temp.chk('a banned user''s name is not shown', (pg_temp.seen(b) like '%مُحَمَّد%')::text, 'false');
  perform pg_temp.chk('a banned user cannot start', pg_temp.start(a, 'نور') ->> 'error', 'account_restricted');
  update public.account_moderation set status = 'active' where user_id = a;

  -- One entry per user, changing the name, removing, joining again
  s := pg_temp.start(a, 'نور'); perform pg_temp.age(s, 10);
  r := pg_temp.submit(a, s, pg_temp.results(s));
  perform pg_temp.chk('changing the name updates the same entry', (select count(*)::text || ' ' || max(display_name) from public.sign_universe_entries where user_id = a), '1 نور');
  perform pg_temp.chk('...same place on the sphere', (select lat::text || lon::text from public.sign_universe_entries where user_id = a), lat1);
  xp_before := coalesce((select sum(amount) from public.xp_transactions where user_id = a), 0);
  perform pg_temp.chk('remove my name', pg_temp.j(a, 'select public.sign_universe_remove()::text') ->> 'ok', 'true');
  perform pg_temp.chk('...not joined any more', pg_temp.j(a, 'select public.sign_universe_mine()::text') ->> 'joined', 'false');
  perform pg_temp.chk('...name erased from the row', (select status || ' [' || display_name || '] ' || cardinality(letters) from public.sign_universe_entries where user_id = a), 'removed [] 0');
  perform pg_temp.chk('...B no longer sees it', (pg_temp.seen(b) like '%نور%')::text, 'false');
  perform pg_temp.chk('...account and profile untouched', (select count(*)::text from public.profiles where id = a), '1');
  perform pg_temp.chk('...XP untouched', coalesce((select sum(amount) from public.xp_transactions where user_id = a), 0)::text, xp_before::text);
  s := pg_temp.start(a, 'نور'); perform pg_temp.age(s, 10);
  perform pg_temp.submit(a, s, pg_temp.results(s));
  perform pg_temp.chk('joining again keeps the same place', (select lat::text || lon::text from public.sign_universe_entries where user_id = a), lat1);

  -- Moderation
  perform pg_temp.chk('admin hides A', pg_temp.j(c, format('select public.admin_sign_universe_hide(%L, true, ''test'')::text', a)) ->> 'ok', 'true');
  perform pg_temp.chk('...hidden from B', (pg_temp.seen(b) like '%نور%')::text, 'false');
  perform pg_temp.chk('...A cannot re-add', pg_temp.start(a, 'نور') ->> 'error', 'hidden_by_moderator');
  perform pg_temp.chk('...removing keeps it hidden', (pg_temp.j(a, 'select public.sign_universe_remove()::text') ->> 'ok') || ' ' ||
    (select status from public.sign_universe_entries where user_id = a), 'true hidden');
  perform pg_temp.chk('...audited', (select count(*)::text from public.admin_audit_log where action = 'sign_universe_hide' and target_id = a::text), '1');

  -- Expiry, rate limit
  s := pg_temp.start(d, 'سارة');
  update public.sign_universe_attempts set expires_at = now() - interval '1 second', started_at = now() - interval '31 minutes' where id = (s ->> 'attempt_id')::uuid;
  perform pg_temp.chk('expired attempt refused', pg_temp.submit(d, s, pg_temp.results(s)) ->> 'error', 'attempt_expired');
  for k in 1 .. 19 loop perform pg_temp.start(d, 'سارة'); end loop;
  perform pg_temp.chk('21st attempt in an hour -> rate_limited', pg_temp.start(d, 'سارة') ->> 'error', 'rate_limited');
  perform pg_temp.chk('starting again expires the previous attempt', (select count(*)::text from public.sign_universe_attempts where user_id = d and status = 'active'), '1');

  -- Pagination
  -- Two visible names (B and C join), then page through them one at a time.
  s := pg_temp.start(b, 'نور'); perform pg_temp.age(s, 10); perform pg_temp.submit(b, s, pg_temp.results(s));
  s := pg_temp.start(c, 'علي'); perform pg_temp.age(s, 10); perform pg_temp.submit(c, s, pg_temp.results(s));
  v := pg_temp.j(b, 'select public.sign_universe_list(0, 1, null)::text');
  perform pg_temp.chk('page 1: size 1, more to come', jsonb_array_length(v -> 'items')::text || ' ' || (v ->> 'has_more'), '1 true');
  r := pg_temp.j(b, format('select public.sign_universe_list(%s, 1, null)::text', v ->> 'next_after'));
  -- Real names may already exist in the database, so only "another name, no repeat" is checked (not an empty page 3).
  perform pg_temp.chk('page 2: another name', (jsonb_array_length(r -> 'items') = 1
    and (r -> 'items' -> 0 ->> 'id') <> (v -> 'items' -> 0 ->> 'id'))::text, 'true');
  perform pg_temp.chk('tile filter: no names outside the tiles', (select count(*)::text from jsonb_array_elements(
      pg_temp.j(b, 'select public.sign_universe_list(0, 1000, array[0]::smallint[])::text') -> 'items') i where (i ->> 'tile')::int <> 0), '0');
  perform pg_temp.chk('more than 64 tiles refused', pg_temp.q(b, 'select public.sign_universe_list(0, 10, array(select generate_series(0, 70))::smallint[])::text'), 'ERR 22023%');
end $$;

do $$
declare v text; f int;
begin
  select string_agg(line, E'\n' order by n), count(*) filter (where not ok) into v, f from t_report;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', v, (select count(*) from t_report), f, case when f = 0 then ' -- ALL PASSED' else '' end;
end $$;
