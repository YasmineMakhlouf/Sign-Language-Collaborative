-- Mixed sign games (2026-11-20): Numbers, Letters and Health in the same round; Easy / Medium / Hard for Guess the
-- Sign, Match the Signs, Camera Challenge and Memory Game; Speed Challenge modes Watch and Guess / See and Sign;
-- configurable timers. ADDITIVE / BACKWARD COMPATIBLE: no table is dropped, no row is changed or deleted, RLS and grants
-- of the tables are unchanged. The only DROP replaces game_sessions_deck_check by a superset of itself.
--
-- Schema (game_sessions):
--   deck             numbers | letters | health | mixed (was numbers | letters).
--   model_key        NULL exactly when deck = 'mixed' (a mixed round has no single model). Each question of a round
--                    created by the new start function stores its own category and model_key; the server writes
--                    them from public.recognition_models, and submit validates camera answers against them.
--   mode             Speed Challenge only: watch_and_guess | see_and_sign (NULL = rounds created before this
--                    migration, which were all Watch and Guess).
--   question_seconds Guess the Sign / Camera Challenge time per question (5-60 s).
--   round_seconds    Match the Signs / Memory Game / Speed Challenge time per round (20-180 s).
--   NULL timers = rounds created before this migration (scored exactly as before).
--
-- start_game_session(game, deck, difficulty, mode, settings): new 5-argument function. The old 3-argument function is
-- kept unchanged for older app builds. settings = {choices, pairs, question_seconds, round_seconds} requested by the
-- app (Unity assets); every value is clamped to a safe range and stored, missing values use the defaults.
-- submit_game_session: same signature; old rounds are scored exactly as before.
-- achievement_metric('speed_best'): only Speed Challenge rounds of 60 s or less count (Quick Hands). Badges already
-- earned are never removed (award_achievements only inserts).

alter table public.game_sessions drop constraint if exists game_sessions_deck_check;
alter table public.game_sessions add constraint game_sessions_deck_check
  check (deck in ('numbers', 'letters', 'health', 'mixed'));

alter table public.game_sessions alter column model_key drop not null;
alter table public.game_sessions add column if not exists mode text;
alter table public.game_sessions add column if not exists question_seconds int;
alter table public.game_sessions add column if not exists round_seconds int;

do $$
begin
  if not exists (select 1 from pg_constraint where conname = 'game_sessions_model_key_check' and conrelid = 'public.game_sessions'::regclass) then
    alter table public.game_sessions add constraint game_sessions_model_key_check check ((deck = 'mixed') = (model_key is null));
  end if;
  if not exists (select 1 from pg_constraint where conname = 'game_sessions_mode_check' and conrelid = 'public.game_sessions'::regclass) then
    alter table public.game_sessions add constraint game_sessions_mode_check
      check (mode is null or (game = 'speed_challenge' and mode in ('watch_and_guess', 'see_and_sign')));
  end if;
  if not exists (select 1 from pg_constraint where conname = 'game_sessions_question_seconds_check' and conrelid = 'public.game_sessions'::regclass) then
    alter table public.game_sessions add constraint game_sessions_question_seconds_check
      check (question_seconds is null or question_seconds between 5 and 60);
  end if;
  if not exists (select 1 from pg_constraint where conname = 'game_sessions_round_seconds_check' and conrelid = 'public.game_sessions'::regclass) then
    alter table public.game_sessions add constraint game_sessions_round_seconds_check
      check (round_seconds is null or round_seconds between 20 and 180);
  end if;
end $$;

-- The recognition model of a sign category.
create or replace function public.game_category_model(p_category text) returns text
language sql immutable set search_path = '' as $$
  select case p_category when 'numbers' then 'numbers_v2_handcount' when 'letters' then 'alphabet_v2_combined'
                         when 'health' then 'health_v1_handshape' end $$;

-- The signs of a category: the classes of its ACTIVE recognition model (Sima has a verified clip for each).
create or replace function public.game_category_pool(p_category text) returns text[]
language sql stable security definer set search_path = '' as $$
  select m.classes::text[] from public.recognition_models m where m.key = public.game_category_model(p_category) and m.is_active $$;

-- Signs whose final hand poses are nearly identical (measured on Sima's clips): never offered together.
create or replace function public.game_confusable(p_a text, p_b text) returns boolean
language sql immutable set search_path = '' as $$
  select p_a || '|' || p_b = any (array['dhad|saad', 'dha|ta', 'seen|sheen', 'haa|khaa', 'meem|ya', 'fa|gaaf'])
      or p_b || '|' || p_a = any (array['dhad|saad', 'dha|ta', 'seen|sheen', 'haa|khaa', 'meem|ya', 'fa|gaaf']) $$;

-- An app setting kept inside [p_min, p_max]; p_default when the app did not send it.
create or replace function public.game_setting(p_settings jsonb, p_key text, p_default int, p_min int, p_max int) returns int
language sql immutable set search_path = '' as $$
  select case when jsonb_typeof(p_settings -> p_key) = 'number'
              then greatest(p_min, least(p_max, round((p_settings ->> p_key)::numeric)))::int else p_default end $$;

-- p_count targets [{target, category, model_key}]. Categories take turns (shuffled blocks, so none dominates), a sign
-- is not repeated before its category's signs were all used, never twice in a row. p_distinct: every sign once and no
-- two look-alike signs (Match / Memory); p_hard: Letters appear twice as often (more similar signs together).
create or replace function public.game_round_targets(p_deck text, p_count int, p_distinct boolean, p_hard boolean) returns jsonb
language plpgsql volatile set search_path = '' as $$
declare
  v_cats text[] := case p_deck when 'mixed' then array['numbers', 'letters', 'health'] else array[p_deck] end;
  v_plan text[] := case when p_deck = 'mixed' and p_hard then array['letters', 'letters', 'numbers', 'health'] else v_cats end;
  v_order text[] := '{}'; v_block text[]; v_out jsonb := '[]'::jsonb; v_used text[] := '{}'; v_pool text[];
  v_prev text; v_cat text; v_pick text; v_i int; v_cycle boolean;
begin
  while coalesce(array_length(v_order, 1), 0) < p_count loop
    select array_agg(c order by random()) into v_block from unnest(v_plan) c;
    if coalesce(array_length(v_order, 1), 0) > 0 and array_length(v_block, 1) > 1 and v_block[1] = v_order[array_length(v_order, 1)] then
      v_block := v_block[2:] || v_block[1:1];
    end if;
    v_order := v_order || v_block;
  end loop;

  for v_i in 1 .. p_count loop
    v_pick := null;
    v_cycle := false;
    for v_cat in select c from (select v_order[v_i] as c, 0 as o union all select x, 1 from unnest(v_cats) x where x <> v_order[v_i]) t
                 order by o, random() loop
      v_pool := public.game_category_pool(v_cat);
      select l into v_pick from unnest(v_pool) l
       where l is distinct from v_prev and not (l = any (v_used))
         and (not p_distinct or not exists (select 1 from unnest(v_used) u where public.game_confusable(u, l)))
       order by random() limit 1;
      if v_pick is null and not p_distinct then
        select l into v_pick from unnest(v_pool) l where l is distinct from v_prev order by random() limit 1;
        v_cycle := v_pick is not null;
      end if;
      exit when v_pick is not null;
    end loop;
    exit when v_pick is null;
    if v_cycle then v_used := array(select u from unnest(v_used) u where not (u = any (v_pool))); end if;
    v_used := v_used || v_pick;
    v_prev := v_pick;
    v_out := v_out || jsonb_build_array(jsonb_build_object('target', v_pick, 'category', v_cat,
                                                           'model_key', public.game_category_model(v_cat)));
  end loop;
  return v_out;
end $$;

-- p_choices options: the target and other signs of the round's deck, all different, no look-alikes together.
-- p_same_category: the other options come from the target's category first (Hard).
create or replace function public.game_round_options(p_target text, p_category text, p_deck text, p_choices int, p_same_category boolean)
returns jsonb language plpgsql volatile set search_path = '' as $$
declare
  v_opts text[] := array[p_target]; v_cand text;
  v_cats text[] := case p_deck when 'mixed' then array['numbers', 'letters', 'health'] else array[p_deck] end;
begin
  for v_cand in
    select l from (select c, unnest(public.game_category_pool(c)) as l from unnest(v_cats) c) pool
     order by case when p_same_category and c <> p_category then 1 else 0 end, random()
  loop
    exit when array_length(v_opts, 1) >= p_choices;
    continue when v_cand = any (v_opts) or exists (select 1 from unnest(v_opts) o where public.game_confusable(o, v_cand));
    v_opts := v_opts || v_cand;
  end loop;
  return (select jsonb_agg(o order by random()) from unnest(v_opts) o);
end $$;

create or replace function public.start_game_session(p_game text, p_deck text, p_difficulty text, p_mode text, p_settings jsonb)
returns jsonb language plpgsql volatile security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_settings jsonb := coalesce(p_settings, '{}'::jsonb);
  v_cats text[]; v_cat text; v_model text; v_targets jsonb; v_questions jsonb; v_cards jsonb;
  v_qsec int; v_rsec int; v_choices int; v_pairs int; v_n int; v_count int;
  v_session public.game_sessions%rowtype;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if p_game not in ('guess_sign', 'match_signs', 'camera_challenge', 'speed_challenge', 'memory') then
    raise exception 'unknown_game' using errcode = '22023';
  end if;
  if coalesce(p_deck, '') not in ('numbers', 'letters', 'health', 'mixed') then raise exception 'unknown_deck' using errcode = '22023'; end if;
  if p_game = 'speed_challenge' then
    if coalesce(p_mode, '') not in ('watch_and_guess', 'see_and_sign') then raise exception 'unknown_mode' using errcode = '22023'; end if;
    p_difficulty := null;
  else
    if p_mode is not null then raise exception 'unknown_mode' using errcode = '22023'; end if;
    if coalesce(p_difficulty, '') not in ('easy', 'medium', 'hard') then raise exception 'unknown_difficulty' using errcode = '22023'; end if;
  end if;
  if jsonb_typeof(v_settings) <> 'object' then raise exception 'invalid_settings' using errcode = '22023'; end if;

  v_cats := case p_deck when 'mixed' then array['numbers', 'letters', 'health'] else array[p_deck] end;
  foreach v_cat in array v_cats loop
    if coalesce(array_length(public.game_category_pool(v_cat), 1), 0) < 4 then raise exception 'deck_unavailable' using errcode = 'P0002'; end if;
  end loop;
  v_model := case when p_deck = 'mixed' then null else public.game_category_model(p_deck) end;

  v_choices := public.game_setting(v_settings, 'choices', case p_difficulty when 'easy' then 3 else 4 end, 2, 6);
  if p_game in ('guess_sign', 'camera_challenge') then
    v_qsec := public.game_setting(v_settings, 'question_seconds',
                                  case p_difficulty when 'easy' then 20 when 'medium' then 12 else 7 end, 5, 60);
  else
    v_rsec := public.game_setting(v_settings, 'round_seconds', case p_game
                when 'match_signs' then case p_difficulty when 'easy' then 60 when 'medium' then 45 else 30 end
                when 'memory' then case p_difficulty when 'easy' then 90 when 'medium' then 60 else 45 end
                else 60 end, 20, 180);
  end if;
  if p_game = 'match_signs' then
    v_pairs := public.game_setting(v_settings, 'pairs', case p_difficulty when 'easy' then 3 when 'medium' then 4 else 5 end, 2, 6);
  elsif p_game = 'memory' then
    v_pairs := public.game_setting(v_settings, 'pairs', case p_difficulty when 'easy' then 3 when 'medium' then 5 else 8 end, 2, 8);
  end if;

  perform pg_advisory_xact_lock(hashtextextended('game-start:' || v_me::text, 0));
  select count(*) into v_count from public.game_sessions where user_id = v_me and started_at > now() - interval '10 minutes';
  if v_count >= 40 then raise exception 'too_many_sessions' using errcode = 'P0001'; end if;
  update public.game_sessions set status = 'abandoned' where user_id = v_me and game = p_game and status = 'active';

  if p_game = 'guess_sign' or (p_game = 'speed_challenge' and p_mode = 'watch_and_guess') then
    v_n := case when p_game = 'guess_sign' then 10 else least(400, ceil(v_rsec / 0.35)::int + 5) end;
    v_targets := public.game_round_targets(p_deck, v_n, false, false);
    select jsonb_agg(t || jsonb_build_object('options', public.game_round_options(t ->> 'target', t ->> 'category', p_deck, v_choices,
                                                                                  p_difficulty = 'hard')) order by n)
      into v_questions from jsonb_array_elements(v_targets) with ordinality as u(t, n);
  elsif p_game = 'camera_challenge' or p_game = 'speed_challenge' then
    v_n := case when p_game = 'camera_challenge' then 5 else least(400, v_rsec + 5) end;
    v_targets := public.game_round_targets(p_deck, v_n, false, false);
    select jsonb_agg(t || jsonb_build_object('options', '[]'::jsonb) order by n)
      into v_questions from jsonb_array_elements(v_targets) with ordinality as u(t, n);
  else
    v_targets := public.game_round_targets(p_deck, v_pairs, true, p_difficulty = 'hard');
    if jsonb_array_length(v_targets) < 2 then raise exception 'deck_unavailable' using errcode = 'P0002'; end if;
    select jsonb_agg(t || jsonb_build_object('options', '[]'::jsonb) order by n)
      into v_questions from jsonb_array_elements(v_targets) with ordinality as u(t, n);
    if p_game = 'memory' then
      select jsonb_agg(c order by random()) into v_cards from (
        select jsonb_build_object('label', t ->> 'target', 'sign', true) c from jsonb_array_elements(v_targets) t
        union all
        select jsonb_build_object('label', t ->> 'target', 'sign', false) from jsonb_array_elements(v_targets) t) cards;
    end if;
  end if;
  if v_questions is null or jsonb_array_length(v_questions) = 0 then raise exception 'deck_unavailable' using errcode = 'P0002'; end if;

  insert into public.game_sessions (user_id, game, deck, difficulty, mode, model_key, questions, cards, question_seconds, round_seconds)
  values (v_me, p_game, p_deck, p_difficulty, p_mode, v_model, v_questions, v_cards, v_qsec, v_rsec)
  returning * into v_session;

  return jsonb_build_object('ok', true, 'session_id', v_session.id, 'game', p_game, 'deck', p_deck, 'difficulty', p_difficulty,
                            'mode', p_mode, 'model_key', v_model, 'question_seconds', v_qsec, 'round_seconds', v_rsec,
                            'started_at', v_session.started_at, 'expires_at', v_session.expires_at,
                            'questions', v_questions, 'cards', coalesce(v_cards, '[]'::jsonb));
end $$;

create or replace function public.submit_game_session(p_session uuid, p_answers jsonb) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  s public.game_sessions%rowtype;
  v_elapsed numeric; v_n int; v_total int; v_correct int := 0; v_mistakes int := 0; v_answered int := 0;
  v_completed boolean := false; v_score int := 0; v_xp int := 0; v_moves int; v_today int; v_variant text;
  v_item jsonb; v_q jsonb; v_i int; v_ok boolean; v_matched text[] := '{}'; v_labels text[];
  v_up boolean[]; v_a int; v_b int; v_card_a jsonb; v_card_b jsonb; v_pairs int; v_found int := 0;
  v_best_before int; v_best_moves_before int; v_new_best boolean := false; v_awards jsonb; v_recognized int := 0;
  v_streak int; v_timeouts int := 0; v_model text; v_camera boolean; v_hearts boolean; v_timed_out boolean := false;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if p_answers is null or jsonb_typeof(p_answers) <> 'array' or jsonb_array_length(p_answers) > 400 then
    raise exception 'invalid_answers' using errcode = '22023';
  end if;
  select * into s from public.game_sessions where id = p_session and user_id = v_me for update;
  if not found then raise exception 'session_not_found' using errcode = 'P0002'; end if;
  if s.status <> 'active' then raise exception 'session_closed' using errcode = 'P0001'; end if;
  if now() > s.expires_at then
    update public.game_sessions set status = 'abandoned' where id = s.id;
    return jsonb_build_object('ok', false, 'error', 'session_expired');
  end if;
  v_elapsed := extract(epoch from now() - s.started_at);
  v_n := jsonb_array_length(p_answers);
  v_total := jsonb_array_length(s.questions);
  v_camera := s.game = 'camera_challenge' or (s.game = 'speed_challenge' and coalesce(s.mode, '') = 'see_and_sign');

  if s.game in ('guess_sign', 'speed_challenge') and not v_camera then
    -- [{q, choice}] in order from question 0; Guess the Sign with a timer also [{q, result: 'timeout'}] (a mistake).
    for v_i in 0 .. v_n - 1 loop
      v_item := p_answers -> v_i;
      if (v_item ->> 'q') is null or (v_item ->> 'q')::int <> v_i or v_i >= v_total then raise exception 'answers_out_of_order' using errcode = '22023'; end if;
      v_q := s.questions -> v_i;
      if s.game = 'guess_sign' and s.question_seconds is not null and v_item ->> 'result' = 'timeout' then
        v_timeouts := v_timeouts + 1;
        v_answered := v_answered + 1;
        v_mistakes := v_mistakes + 1;
      else
        if not ((v_q -> 'options') ? coalesce(v_item ->> 'choice', '')) then raise exception 'choice_not_offered' using errcode = '22023'; end if;
        v_answered := v_answered + 1;
        if v_item ->> 'choice' = v_q ->> 'target' then v_correct := v_correct + 1; else v_mistakes := v_mistakes + 1; end if;
      end if;
      if s.game = 'guess_sign' and v_mistakes = 3 and v_i < v_n - 1 then raise exception 'answers_after_last_heart' using errcode = '22023'; end if;
    end loop;
    if s.game = 'guess_sign' then
      if v_mistakes < 3 and v_answered < v_total then raise exception 'round_incomplete' using errcode = '22023'; end if;
      if v_elapsed < (v_answered - v_timeouts) * 0.6 + v_timeouts * greatest(s.question_seconds - 1, 0) then
        raise exception 'too_fast' using errcode = 'P0001';
      end if;
      v_completed := v_mistakes < 3;
      v_score := v_correct * 10;
      v_xp := v_correct + case when v_completed then 5 else 0 end;
    else
      if v_elapsed < coalesce(s.round_seconds - 2, 55) then raise exception 'round_not_finished' using errcode = 'P0001'; end if;
      if v_answered > floor(least(v_elapsed, coalesce(s.round_seconds + 2, 65)) / 0.35) then raise exception 'too_fast' using errcode = 'P0001'; end if;
      v_completed := true;
      v_score := v_correct;
      v_xp := least(v_correct, 20);
    end if;

  elsif s.game = 'match_signs' then
    -- [{target, choice}] every pairing attempt, in order. With a round timer, an unfinished round is a time-out.
    select array_agg(q ->> 'target') into v_labels from jsonb_array_elements(s.questions) q;
    for v_i in 0 .. v_n - 1 loop
      v_item := p_answers -> v_i;
      if not (coalesce(v_item ->> 'target', '') = any (v_labels)) or not (coalesce(v_item ->> 'choice', '') = any (v_labels))
         or (v_item ->> 'target') = any (v_matched) or (v_item ->> 'choice') = any (v_matched) then
        raise exception 'invalid_attempt' using errcode = '22023';
      end if;
      v_answered := v_answered + 1;
      if v_item ->> 'target' = v_item ->> 'choice' then v_matched := v_matched || (v_item ->> 'target'); v_correct := v_correct + 1;
      else v_mistakes := v_mistakes + 1; end if;
    end loop;
    v_completed := coalesce(array_length(v_matched, 1), 0) = v_total;
    if v_elapsed < v_answered * 0.8 then raise exception 'too_fast' using errcode = 'P0001'; end if;
    if s.round_seconds is null then
      if not v_completed then raise exception 'round_incomplete' using errcode = '22023'; end if;
    elsif not v_completed then
      if v_elapsed < s.round_seconds - 1 then raise exception 'round_incomplete' using errcode = '22023'; end if;
      v_timed_out := true;
    elsif v_elapsed > s.round_seconds + 20 + 2 * v_total then
      v_completed := false;
      v_timed_out := true;
    end if;
    if v_completed then
      v_score := greatest(0, 100 - 10 * v_mistakes);
      v_xp := 8 + case when v_mistakes = 0 then 2 else 0 end;
    else
      v_xp := v_correct;
    end if;

  elsif s.game = 'memory' then
    -- [{a, b}] every move, replayed on the server's board. With a round timer, an unfinished round is a time-out.
    v_pairs := jsonb_array_length(s.questions);
    v_up := array_fill(false, array[jsonb_array_length(s.cards)]);
    for v_i in 0 .. v_n - 1 loop
      v_item := p_answers -> v_i;
      v_a := (v_item ->> 'a')::int; v_b := (v_item ->> 'b')::int;
      if v_a is null or v_b is null or v_a = v_b or v_a < 0 or v_b < 0 or v_a >= jsonb_array_length(s.cards) or v_b >= jsonb_array_length(s.cards)
         or v_up[v_a + 1] or v_up[v_b + 1] or v_found = v_pairs then
        raise exception 'invalid_move' using errcode = '22023';
      end if;
      v_card_a := s.cards -> v_a; v_card_b := s.cards -> v_b;
      if v_card_a ->> 'label' = v_card_b ->> 'label' and (v_card_a ->> 'sign') <> (v_card_b ->> 'sign') then
        v_up[v_a + 1] := true; v_up[v_b + 1] := true; v_found := v_found + 1;
      else v_mistakes := v_mistakes + 1;
      end if;
    end loop;
    v_moves := v_n; v_answered := v_n; v_correct := v_found;
    v_completed := v_found = v_pairs;
    if v_elapsed < v_moves * 0.5 then raise exception 'too_fast' using errcode = 'P0001'; end if;
    if s.round_seconds is null then
      if not v_completed then raise exception 'round_incomplete' using errcode = '22023'; end if;
    elsif not v_completed then
      if v_elapsed < s.round_seconds - 1 then raise exception 'round_incomplete' using errcode = '22023'; end if;
      v_timed_out := true;
    elsif v_elapsed > s.round_seconds + 20 + 2 * v_pairs then
      v_completed := false;
      v_timed_out := true;
    end if;
    if v_completed then
      v_score := greatest(0, 1000 - 25 * (v_moves - v_pairs));
      v_xp := case s.difficulty when 'easy' then 6 when 'medium' then 9 else 12 end
              + case when v_moves <= v_pairs + 2 then 3 else 0 end;
    else
      v_xp := v_found;
    end if;

  else
    -- Camera Challenge (3 hearts) and Speed See and Sign (no hearts): [{q, result: recognized | skipped, model_key,
    -- model_version, label, confidence}]. A recognized answer counts only for the question's own model (stored by the
    -- server), that model's active version, the expected sign and a confidence of 0.6-1.
    v_hearts := s.game = 'camera_challenge';
    for v_i in 0 .. v_n - 1 loop
      v_item := p_answers -> v_i;
      if (v_item ->> 'q') is null or (v_item ->> 'q')::int <> v_i or v_i >= v_total then raise exception 'answers_out_of_order' using errcode = '22023'; end if;
      v_q := s.questions -> v_i;
      v_model := coalesce(v_q ->> 'model_key', s.model_key);
      if v_item ->> 'result' = 'skipped' then v_ok := false;
      elsif v_item ->> 'result' = 'recognized' then
        v_ok := v_model is not null and v_item ->> 'model_key' = v_model
            and v_item ->> 'model_version' = (select m.version from public.recognition_models m where m.key = v_model and m.is_active)
            and v_item ->> 'label' = v_q ->> 'target'
            and jsonb_typeof(v_item -> 'confidence') = 'number' and (v_item ->> 'confidence')::numeric between 0.6 and 1;
        if v_ok then v_recognized := v_recognized + 1; end if;
      else raise exception 'invalid_result' using errcode = '22023';
      end if;
      v_answered := v_answered + 1;
      if v_ok then v_correct := v_correct + 1; else v_mistakes := v_mistakes + 1; end if;
      if v_hearts and v_mistakes = 3 and v_i < v_n - 1 then raise exception 'answers_after_last_heart' using errcode = '22023'; end if;
    end loop;
    if v_elapsed < v_recognized * 1.0 then raise exception 'too_fast' using errcode = 'P0001'; end if;
    if v_hearts then
      if v_mistakes < 3 and v_answered < v_total then raise exception 'round_incomplete' using errcode = '22023'; end if;
      v_completed := v_mistakes < 3;
      v_score := v_correct * 20;
      v_xp := 2 * v_correct;
    else
      if v_elapsed < s.round_seconds - 2 then raise exception 'round_not_finished' using errcode = 'P0001'; end if;
      if v_recognized > s.round_seconds + 2 then raise exception 'too_fast' using errcode = 'P0001'; end if;
      v_completed := true;
      v_score := v_correct;
      v_xp := least(2 * v_correct, 20);
    end if;
  end if;

  v_today := public.game_xp_today(v_me, s.game);
  v_xp := greatest(0, least(v_xp, public.game_daily_xp_cap() - v_today));
  if v_xp > 0 then
    insert into public.xp_transactions (user_id, source_type, source_id, amount, award_key, description)
    values (v_me, 'bonus', s.id, v_xp, 'game:' || s.id::text, 'Game: ' || public.game_title(s.game))
    on conflict (award_key) do nothing;
  end if;

  update public.game_sessions set status = 'submitted', submitted_at = now(), answers = p_answers, completed = v_completed,
         correct = v_correct, mistakes = v_mistakes, answered = v_answered, moves = v_moves, score = v_score,
         duration_ms = (v_elapsed * 1000)::int, xp_awarded = v_xp
   where id = s.id;

  if v_answered > 0 then v_streak := public.record_learning_activity(v_me); end if;

  v_variant := s.deck || coalesce(':' || s.difficulty, '') || coalesce(':' || s.mode, '')
               || case when s.game = 'speed_challenge' and s.round_seconds is not null then ':' || s.round_seconds else '' end;
  select best_score, best_moves into v_best_before, v_best_moves_before from public.game_stats
   where user_id = v_me and game = s.game and variant = v_variant;
  if v_completed then
    v_new_best := case when s.game = 'memory' then v_best_moves_before is null or v_moves < v_best_moves_before
                       else v_best_before is null or v_score > v_best_before end;
  end if;
  insert into public.game_stats as gs (user_id, game, variant, plays, completions, best_score, best_moves, best_time_ms, last_played_at)
  values (v_me, s.game, v_variant, 1, case when v_completed then 1 else 0 end,
          case when v_completed then v_score end, case when v_completed then v_moves end,
          case when v_completed then (v_elapsed * 1000)::int end, now())
  on conflict (user_id, game, variant) do update set
    plays = gs.plays + 1, completions = gs.completions + excluded.completions,
    best_score = greatest(gs.best_score, excluded.best_score),
    best_moves = least(gs.best_moves, excluded.best_moves),
    best_time_ms = least(gs.best_time_ms, excluded.best_time_ms),
    last_played_at = now();

  v_awards := public.award_achievements(v_me);

  return jsonb_build_object('ok', true, 'game', s.game, 'completed', v_completed, 'timed_out', v_timed_out, 'correct', v_correct,
    'mistakes', v_mistakes, 'answered', v_answered, 'total', v_total, 'moves', v_moves, 'score', v_score,
    'duration_ms', (v_elapsed * 1000)::int, 'xp_awarded', v_xp, 'xp_capped', v_today >= public.game_daily_xp_cap(),
    'new_best', v_new_best, 'current_streak', v_streak, 'variant', v_variant,
    'best_score', (select best_score from public.game_stats where user_id = v_me and game = s.game and variant = v_variant),
    'best_moves', (select best_moves from public.game_stats where user_id = v_me and game = s.game and variant = v_variant),
    'achievements', coalesce(v_awards, '[]'::jsonb));
end $$;

-- Achievements: unchanged except speed_best, which only counts Speed Challenge rounds of 60 s or less.
create or replace function public.achievement_metric(p_user uuid, p_criteria jsonb)
 returns integer language plpgsql stable security definer set search_path to '' as $function$
declare v_metric text := p_criteria->>'metric';
begin
  case v_metric
    when 'lessons_completed' then
      return (select count(*) from public.user_progress p where p.user_id = p_user and p.status = 'completed');
    when 'lesson_completed' then
      return (select count(*) from public.user_progress p where p.user_id = p_user and p.status = 'completed'
                and p.lesson_id::text = p_criteria->>'lesson_id');
    when 'perfect_quizzes' then
      return (select count(*) from public.lesson_sessions s join public.lessons l on l.id = s.lesson_id
               where s.user_id = p_user and s.status = 'completed' and s.mistakes_used = 0 and l.lesson_type = 'quiz');
    when 'streak' then
      return coalesce((select greatest(s.current_streak, s.longest_streak) from public.streaks s where s.user_id = p_user), 0);
    when 'recognitions' then
      return (select count(*) from public.exercise_attempts a join public.lesson_sessions s on s.id = a.session_id
               where s.user_id = p_user and a.is_correct and a.answer_data->>'result' = 'recognized');
    when 'base_xp' then
      return coalesce((select sum(x.amount) from public.xp_transactions x
                        where x.user_id = p_user and x.source_type <> 'achievement'), 0)::integer;
    when 'games_completed' then
      return (select count(*) from public.game_sessions g where g.user_id = p_user and g.status = 'submitted' and g.completed);
    when 'distinct_games_completed' then
      return (select count(distinct g.game) from public.game_sessions g where g.user_id = p_user and g.status = 'submitted' and g.completed);
    when 'speed_best' then
      return coalesce((select max(g.score) from public.game_sessions g
                        where g.user_id = p_user and g.game = 'speed_challenge' and g.status = 'submitted' and g.completed
                          and coalesce(g.round_seconds, 60) <= 60), 0);
    else
      return 0;
  end case;
end $function$;

revoke all on function public.start_game_session(text, text, text, text, jsonb), public.game_category_model(text),
                        public.game_category_pool(text), public.game_confusable(text, text), public.game_setting(jsonb, text, int, int, int),
                        public.game_round_targets(text, int, boolean, boolean), public.game_round_options(text, text, text, int, boolean)
  from public, anon;
revoke all on function public.game_category_model(text), public.game_category_pool(text), public.game_confusable(text, text),
                        public.game_setting(jsonb, text, int, int, int), public.game_round_targets(text, int, boolean, boolean),
                        public.game_round_options(text, text, text, int, boolean)
  from authenticated;
grant execute on function public.start_game_session(text, text, text, text, jsonb) to authenticated;
