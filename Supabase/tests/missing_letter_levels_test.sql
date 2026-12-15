-- Rolled-back test of Supabase/manual/apply_missing_letter_vocabulary_levels_v2.sql (Guess the Missing Letter levels):
-- level selection data, server-side unlocking, completion rules, replay, rate limit, privacy.
-- SAFE TO RUN: temporary users only; ends with 'TEST REPORT' (everything rolled back). Expected: "... ALL PASSED".
-- Needs the v2 SQL applied first (or prepended in the same run, which is also rolled back).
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
create or replace function pg_temp.lvl(n int) returns uuid language sql as $$ select md5('sawtak-vocab:level:missing_letter:' || n)::uuid $$;
-- The answers the app sends for a level. p_mode: correct | skip3 (3 skips: out of hearts) | two_wrong (wrong letter +
-- low confidence, then correct) | five (only 5 answers) | wrong_model (1st answer claims the Numbers model) | dup
create or replace function pg_temp.ans(n int, p_mode text) returns jsonb language plpgsql as $$
declare a jsonb := '[]'::jsonb; i record; k int := 0; item jsonb;
begin
  for i in select * from public.game_level_items where level_id = pg_temp.lvl(n) order by sort_order loop
    k := k + 1;
    item := jsonb_build_object('item_id', i.id, 'result', 'recognized', 'model_key', i.recognition_model_key,
                               'model_version', '1.0.0', 'label', i.expected_label, 'confidence', 0.85);
    if p_mode = 'skip3' then exit when k > 3; item := jsonb_build_object('item_id', i.id, 'result', 'skipped'); end if;
    if p_mode = 'two_wrong' and k = 1 then item := item || jsonb_build_object('label', case when i.expected_label = 'bb' then 'taa' else 'bb' end); end if;
    if p_mode = 'two_wrong' and k = 2 then item := item || '{"confidence":0.5}'; end if;
    if p_mode = 'wrong_model' and k = 1 then item := item || '{"model_key":"numbers_v2_handcount"}'; end if;
    if p_mode = 'five' then exit when k > 5; end if;
    a := a || item;
    if p_mode = 'dup' and k = 1 then a := a || item; end if;
  end loop;
  return a;
end $$;
create or replace function pg_temp.submit(p_user uuid, n int, p_mode text) returns text language plpgsql as $$
begin
  return pg_temp.q(p_user, format('select public.submit_game_level(%L::uuid, %L::jsonb)::text', pg_temp.lvl(n), pg_temp.ans(n, p_mode)));
end $$;
-- The 5-second rate limit uses the transaction time; move this user's last attempt back between submissions.
create or replace function pg_temp.rewind(p_user uuid) returns void language sql as $$
  update public.game_level_progress set last_played_at = now() - interval '1 minute' where user_id = p_user $$;
create or replace function pg_temp.levels(p_user uuid) returns jsonb language plpgsql as $$
declare v text := pg_temp.q(p_user, 'select public.get_missing_letter_levels()::text');
begin
  if v like 'ERR%' then return jsonb_build_object('error', v); end if;
  return v::jsonb -> 'levels';
end $$;
create or replace function pg_temp.states(p_user uuid) returns text language sql as $$
  select string_agg((l->>'level') || ':' || case when (l->>'unlocked')::boolean then 'U' else 'L' end || ':' || (l->>'status'), ' ' order by (l->>'level')::int)
    from jsonb_array_elements(pg_temp.levels(p_user)) l $$;

do $$
declare a uuid; b uuid; v jsonb; r text; lp_before bigint;
begin
  lp_before := (select count(*) from public.lesson_progress);
  a := pg_temp.new_user('ml_a_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'mltesta' || substr(md5(random()::text), 1, 6));
  b := pg_temp.new_user('ml_b_' || substr(md5(random()::text), 1, 8) || '@test.invalid', 'mltestb' || substr(md5(random()::text), 1, 6));

  -- Content
  perform pg_temp.chk('48 vocabulary words', (select count(*)::text from public.vocabulary_words), '48');
  perform pg_temp.chk('6 published levels', (select count(*)::text from public.game_levels where game = 'missing_letter' and is_published), '6');
  perform pg_temp.chk('8 items per level', (select string_agg(c::text, ',' order by lv) from (select l.level lv, count(i.*) c from public.game_levels l join public.game_level_items i on i.level_id = l.id group by l.level) x), '8,8,8,8,8,8');
  perform pg_temp.chk('items never hide أ آ إ ء ئ ؤ ى', (select count(*)::text from public.game_level_items where missing_char in ('أ','آ','إ','ء','ئ','ؤ','ى')), '0');

  -- Level selection data for a new learner
  v := pg_temp.levels(a);
  perform pg_temp.chk('get_missing_letter_levels returns 6 levels', jsonb_array_length(v)::text, '6');
  perform pg_temp.chk('card titles', (select string_agg(l->>'title', '|' order by (l->>'level')::int) from jsonb_array_elements(v) l),
                      'Home|Kitchen & Bathroom|School|Nature|Animals|Fruits & Vegetables');
  perform pg_temp.chk('card pictures', (select string_agg(l->>'cover_image_key', ',' order by (l->>'level')::int) from jsonb_array_elements(v) l),
                      'house,fridge,school,tree,cat,apple');
  perform pg_temp.chk('new learner: only Level 1 unlocked', pg_temp.states(a),
                      '1:U:not_started 2:L:not_started 3:L:not_started 4:L:not_started 5:L:not_started 6:L:not_started');
  perform pg_temp.chk('anon cannot read levels', pg_temp.q(null, 'select public.get_missing_letter_levels()::text'), 'ERR 42501%');

  -- Locked levels can't be saved (server-side, not just the UI)
  perform pg_temp.chk('submit Level 2 while locked -> level_locked', pg_temp.submit(a, 2, 'correct'), 'ERR 42501 level_locked');
  perform pg_temp.chk('submit Level 6 while locked -> level_locked', pg_temp.submit(a, 6, 'correct'), 'ERR 42501 level_locked');
  perform pg_temp.chk('learner cannot write progress directly',
                      pg_temp.q(a, format('insert into public.game_level_progress (user_id, level_id, status) values (%L, %L, ''completed'') returning 1', a, pg_temp.lvl(2))), 'ERR 42501%');

  -- Not completing Level 1 does not unlock Level 2
  perform pg_temp.chk('Level 1, 3 skips (out of hearts) -> in_progress', pg_temp.submit(a, 1, 'skip3')::jsonb->>'status', 'in_progress');
  perform pg_temp.chk('...Level 2 still locked', pg_temp.states(a), '1:U:in_progress 2:L:%');
  perform pg_temp.chk('resubmit within 5 s -> submitted_too_recently', pg_temp.submit(a, 1, 'correct'), 'ERR P0001 submitted_too_recently');
  perform pg_temp.rewind(a);
  perform pg_temp.chk('only 5 answers without losing hearts -> level_incomplete', pg_temp.submit(a, 1, 'five'), 'ERR 22023 level_incomplete');
  perform pg_temp.chk('duplicate answers -> duplicate_items', pg_temp.submit(a, 1, 'dup'), 'ERR 22023 duplicate_items');
  perform pg_temp.chk('Numbers model claimed -> counted as a mistake', pg_temp.submit(a, 1, 'wrong_model')::jsonb->>'mistakes', '1');
  perform pg_temp.chk('...but 7/8 with 1 mistake completes Level 1', pg_temp.states(a), '1:U:completed 2:U:not_started 3:L:%');

  -- Completing Level 2 (2 mistakes: wrong letter + low confidence) unlocks Level 3
  r := pg_temp.submit(a, 2, 'two_wrong');
  perform pg_temp.chk('Level 2 with 2 mistakes -> completed, next unlocked', (r::jsonb->>'status') || ' ' || (r::jsonb->>'correct') || ' ' || (r::jsonb->>'next_level_unlocked'), 'completed 6 true');
  perform pg_temp.chk('...Level 3 unlocked, 4-6 locked', pg_temp.states(a), '1:U:completed 2:U:completed 3:U:not_started 4:L:% 5:L:% 6:L:%');

  -- Replaying a completed level never locks it again
  perform pg_temp.rewind(a);
  perform pg_temp.chk('replay Level 1, out of hearts -> attempt in_progress', pg_temp.submit(a, 1, 'skip3')::jsonb->>'status', 'in_progress');
  perform pg_temp.chk('...Level 1 stays completed, Level 2 stays unlocked', pg_temp.states(a), '1:U:completed 2:U:completed 3:U:%');
  perform pg_temp.chk('...best score kept, attempts counted', (select best_correct || '/' || attempts from public.game_level_progress where user_id = a and level_id = pg_temp.lvl(1)), '7/3');

  -- Levels 3-6 in order; the last one reports no next level
  perform pg_temp.chk('Level 3 completed', pg_temp.submit(a, 3, 'correct')::jsonb->>'status', 'completed');
  perform pg_temp.chk('Level 4 completed', pg_temp.submit(a, 4, 'correct')::jsonb->>'status', 'completed');
  perform pg_temp.chk('Level 5 completed', pg_temp.submit(a, 5, 'correct')::jsonb->>'status', 'completed');
  r := pg_temp.submit(a, 6, 'correct');
  perform pg_temp.chk('Level 6 completed, no next level', (r::jsonb->>'status') || ' ' || (r::jsonb->>'next_level_unlocked'), 'completed false');
  perform pg_temp.chk('all six completed and unlocked', pg_temp.states(a),
                      '1:U:completed 2:U:completed 3:U:completed 4:U:completed 5:U:completed 6:U:completed');

  -- Another learner is unaffected and can't see A's progress
  perform pg_temp.chk('learner B: only Level 1 unlocked', pg_temp.states(b), '1:U:not_started 2:L:% 3:L:% 4:L:% 5:L:% 6:L:%');
  perform pg_temp.chk('learner B cannot read A''s progress', pg_temp.q(b, format('select count(*)::text from public.game_level_progress where user_id = %L', a)), '0');
  perform pg_temp.chk('learner A reads own progress (6 rows)', pg_temp.q(a, 'select count(*)::text from public.game_level_progress'), '6');
  perform pg_temp.chk('learning progress untouched', (select count(*) from public.lesson_progress)::text, lp_before::text);
end $$;

do $$
declare v text; f int;
begin
  select string_agg(line, E'\n' order by n), count(*) filter (where not ok) into v, f from t_report;
  raise exception E'TEST REPORT\n%\n% checks, % failed%', v, (select count(*) from t_report), f, case when f = 0 then ' -- ALL PASSED' else '' end;
end $$;
