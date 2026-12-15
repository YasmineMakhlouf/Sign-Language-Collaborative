-- Sign games (Guess the Sign, Match the Signs, Camera Challenge, Speed Challenge, Memory Game): server-authoritative
-- sessions, results, personal bests, XP and achievements. ADDITIVE ONLY: no DROP / DELETE / TRUNCATE; existing tables,
-- data and progress are not changed (achievement_metric is replaced by a superset of itself; 3 badges are inserted).
--
-- Flow: start_game_session(game, deck, difficulty) creates the round ON THE SERVER (targets, answer options, memory card
-- layout) from the active recognition models' classes (numbers 0-10, the 31 letter signs) and returns it.
-- submit_game_session(session, answers) re-scores the round from the stored questions (never from a client score),
-- checks timing against server timestamps (minimum time per answer, Speed Challenge's 60 s), checks camera answers like
-- submit_lesson (model, active version, expected label, confidence 0.6-1), accepts ONE submission per session, and
-- awards XP once (award_key game:<session>) within a daily cap per game. Game XP uses source_type 'bonus' (the existing
-- xp_transactions check constraint is kept as it is).

create table if not exists public.game_sessions (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references public.profiles(id) on delete cascade,
  game text not null check (game in ('guess_sign', 'match_signs', 'camera_challenge', 'speed_challenge', 'memory')),
  deck text not null check (deck in ('numbers', 'letters')),
  difficulty text check (difficulty is null or difficulty in ('easy', 'medium', 'hard')),
  model_key text not null references public.recognition_models(key),
  questions jsonb not null,                 -- [{target, options[]}] (guess / speed / camera / match: options empty)
  cards jsonb,                              -- memory: [{label, sign}] in board order
  status text not null default 'active' check (status in ('active', 'submitted', 'abandoned')),
  started_at timestamptz not null default now(),
  expires_at timestamptz not null default now() + interval '30 minutes',
  submitted_at timestamptz,
  answers jsonb,
  completed boolean,
  correct int,
  mistakes int,
  answered int,
  moves int,
  score int,
  duration_ms int,
  xp_awarded int not null default 0
);
create index if not exists game_sessions_user_game_idx on public.game_sessions (user_id, game, started_at desc);
create index if not exists game_sessions_active_idx on public.game_sessions (user_id, game) where status = 'active';
create index if not exists game_sessions_submitted_idx on public.game_sessions (user_id, submitted_at) where status = 'submitted';

-- Personal bests per game and variant (deck, or deck:difficulty for Memory).
create table if not exists public.game_stats (
  user_id uuid not null references public.profiles(id) on delete cascade,
  game text not null,
  variant text not null,
  plays int not null default 0,
  completions int not null default 0,
  best_score int,
  best_moves int,
  best_time_ms int,
  last_played_at timestamptz not null default now(),
  primary key (user_id, game, variant)
);

alter table public.game_sessions enable row level security;
alter table public.game_stats enable row level security;
revoke all on public.game_sessions, public.game_stats from anon, authenticated;
grant select on public.game_sessions, public.game_stats to authenticated;
do $$
begin
  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'game_sessions' and policyname = 'game_sessions_own') then
    create policy game_sessions_own on public.game_sessions for select to authenticated using (user_id = auth.uid());
  end if;
  if not exists (select 1 from pg_policies where schemaname = 'public' and tablename = 'game_stats' and policyname = 'game_stats_own') then
    create policy game_stats_own on public.game_stats for select to authenticated using (user_id = auth.uid());
  end if;
end $$;

-- Display titles (descriptions of XP rows, results).
create or replace function public.game_title(p_game text) returns text language sql immutable set search_path = '' as $$
  select case p_game when 'guess_sign' then 'Guess the Sign' when 'match_signs' then 'Match the Signs'
                     when 'camera_challenge' then 'Camera Challenge' when 'speed_challenge' then 'Speed Challenge'
                     when 'memory' then 'Memory Game' else p_game end $$;

-- p_count distinct labels of p_pool in random order (with replacement when p_count > the pool).
create or replace function public.game_pick(p_pool text[], p_count int) returns text[]
language plpgsql volatile set search_path = '' as $$
declare v text[] := '{}'; v_round text[];
begin
  while coalesce(array_length(v, 1), 0) < p_count loop
    select array_agg(x order by random()) into v_round from unnest(p_pool) x;
    -- No label twice in a row across rounds.
    if coalesce(array_length(v, 1), 0) > 0 and v_round[1] = v[array_length(v, 1)] and array_length(v_round, 1) > 1 then
      v_round := v_round[2:] || v_round[1:1];
    end if;
    v := v || v_round;
  end loop;
  return v[1:p_count];
end $$;

-- Four options: the target plus three other labels of the deck, shuffled, all different.
create or replace function public.game_options(p_pool text[], p_target text) returns jsonb
language sql volatile set search_path = '' as $$
  select jsonb_agg(o order by random()) from (
    select p_target as o
    union all
    select x from (select x from unnest(p_pool) x where x <> p_target order by random() limit 3) d
  ) opts $$;

create or replace function public.start_game_session(p_game text, p_deck text, p_difficulty text default null) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_model text; v_pool text[]; v_targets text[]; v_questions jsonb := '[]'::jsonb; v_cards jsonb; v_pairs int;
  v_session public.game_sessions%rowtype; v_count int;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if p_game not in ('guess_sign', 'match_signs', 'camera_challenge', 'speed_challenge', 'memory') then
    raise exception 'unknown_game' using errcode = '22023';
  end if;
  if p_deck not in ('numbers', 'letters') then raise exception 'unknown_deck' using errcode = '22023'; end if;
  if p_game = 'memory' then
    if coalesce(p_difficulty, '') not in ('easy', 'medium', 'hard') then raise exception 'unknown_difficulty' using errcode = '22023'; end if;
  else p_difficulty := null;
  end if;

  v_model := case p_deck when 'numbers' then 'numbers_v2_handcount' else 'alphabet_v2_combined' end;
  select m.classes::text[] into v_pool from public.recognition_models m where m.key = v_model and m.is_active;
  if v_pool is null or array_length(v_pool, 1) < 8 then raise exception 'deck_unavailable' using errcode = 'P0002'; end if;

  perform pg_advisory_xact_lock(hashtextextended('game-start:' || v_me::text, 0));
  select count(*) into v_count from public.game_sessions where user_id = v_me and started_at > now() - interval '10 minutes';
  if v_count >= 40 then raise exception 'too_many_sessions' using errcode = 'P0001'; end if;
  -- One open round per game: an unfinished earlier round is abandoned (kept, never scored).
  update public.game_sessions set status = 'abandoned' where user_id = v_me and game = p_game and status = 'active';

  if p_game in ('guess_sign', 'speed_challenge') then
    v_targets := public.game_pick(v_pool, case p_game when 'guess_sign' then 10 else 180 end);
    select jsonb_agg(jsonb_build_object('target', t, 'options', public.game_options(v_pool, t)) order by n)
      into v_questions from unnest(v_targets) with ordinality as u(t, n);
  elsif p_game in ('match_signs', 'camera_challenge') then
    v_targets := public.game_pick(v_pool, case p_game when 'match_signs' then 4 else 5 end);
    select jsonb_agg(jsonb_build_object('target', t, 'options', '[]'::jsonb) order by n)
      into v_questions from unnest(v_targets) with ordinality as u(t, n);
  else
    v_pairs := case p_difficulty when 'easy' then 4 when 'medium' then 6 else 8 end;
    v_targets := public.game_pick(v_pool, v_pairs);
    select jsonb_agg(jsonb_build_object('target', t, 'options', '[]'::jsonb) order by n)
      into v_questions from unnest(v_targets) with ordinality as u(t, n);
    select jsonb_agg(c order by random()) into v_cards from (
      select jsonb_build_object('label', t, 'sign', true) c from unnest(v_targets) t
      union all
      select jsonb_build_object('label', t, 'sign', false) from unnest(v_targets) t) cards;
  end if;

  insert into public.game_sessions (user_id, game, deck, difficulty, model_key, questions, cards)
  values (v_me, p_game, p_deck, p_difficulty, v_model, v_questions, v_cards)
  returning * into v_session;

  return jsonb_build_object('ok', true, 'session_id', v_session.id, 'game', p_game, 'deck', p_deck,
                            'difficulty', p_difficulty, 'model_key', v_model, 'started_at', v_session.started_at,
                            'expires_at', v_session.expires_at, 'questions', v_questions, 'cards', coalesce(v_cards, '[]'::jsonb));
end $$;

-- Daily XP cap per game (UTC day) and per-round maximum XP: games can't be farmed for XP.
create or replace function public.game_daily_xp_cap() returns int language sql immutable set search_path = '' as $$ select 60 $$;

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

  if s.game in ('guess_sign', 'speed_challenge') then
    -- [{q, choice}] answered in order from question 0.
    for v_i in 0 .. v_n - 1 loop
      v_item := p_answers -> v_i;
      if (v_item ->> 'q') is null or (v_item ->> 'q')::int <> v_i or v_i >= v_total then raise exception 'answers_out_of_order' using errcode = '22023'; end if;
      v_q := s.questions -> v_i;
      if not ((v_q -> 'options') ? coalesce(v_item ->> 'choice', '')) then raise exception 'choice_not_offered' using errcode = '22023'; end if;
      v_answered := v_answered + 1;
      if v_item ->> 'choice' = v_q ->> 'target' then v_correct := v_correct + 1; else v_mistakes := v_mistakes + 1; end if;
      if s.game = 'guess_sign' and v_mistakes = 3 and v_i < v_n - 1 then raise exception 'answers_after_last_heart' using errcode = '22023'; end if;
    end loop;
    if s.game = 'guess_sign' then
      if v_mistakes < 3 and v_answered < v_total then raise exception 'round_incomplete' using errcode = '22023'; end if;
      if v_elapsed < v_answered * 0.6 then raise exception 'too_fast' using errcode = 'P0001'; end if;
      v_completed := v_mistakes < 3;
      v_score := v_correct * 10;
      v_xp := v_correct + case when v_completed then 5 else 0 end;                       -- max 15
    else
      if v_elapsed < 55 then raise exception 'round_not_finished' using errcode = 'P0001'; end if;
      if v_answered > floor(least(v_elapsed, 65) / 0.35) then raise exception 'too_fast' using errcode = 'P0001'; end if;
      v_completed := true;
      v_score := v_correct;
      v_xp := least(v_correct, 20);                                                     -- max 20
    end if;

  elsif s.game = 'match_signs' then
    -- [{target, choice}] every pairing attempt, in order; done when every target was paired with itself.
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
    if not v_completed then raise exception 'round_incomplete' using errcode = '22023'; end if;
    if v_elapsed < v_answered * 0.8 then raise exception 'too_fast' using errcode = 'P0001'; end if;
    v_score := greatest(0, 100 - 10 * v_mistakes);
    v_xp := 8 + case when v_mistakes = 0 then 2 else 0 end;                              -- max 10

  elsif s.game = 'memory' then
    -- [{a, b}] every move (two cards turned), replayed on the server's board.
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
    if not v_completed then raise exception 'round_incomplete' using errcode = '22023'; end if;
    if v_elapsed < v_moves * 0.5 then raise exception 'too_fast' using errcode = 'P0001'; end if;
    v_score := greatest(0, 1000 - 25 * (v_moves - v_pairs));
    v_xp := case s.difficulty when 'easy' then 6 when 'medium' then 9 else 12 end
            + case when v_moves <= v_pairs + 2 then 3 else 0 end;                            -- max 15

  else -- camera_challenge: [{q, result: recognized|skipped, model_key, model_version, label, confidence}], 3 hearts.
    for v_i in 0 .. v_n - 1 loop
      v_item := p_answers -> v_i;
      if (v_item ->> 'q') is null or (v_item ->> 'q')::int <> v_i or v_i >= v_total then raise exception 'answers_out_of_order' using errcode = '22023'; end if;
      v_q := s.questions -> v_i;
      if v_item ->> 'result' = 'skipped' then v_ok := false;
      elsif v_item ->> 'result' = 'recognized' then
        v_ok := v_item ->> 'model_key' = s.model_key
            and v_item ->> 'model_version' = (select m.version from public.recognition_models m where m.key = s.model_key and m.is_active)
            and v_item ->> 'label' = v_q ->> 'target'
            and jsonb_typeof(v_item -> 'confidence') = 'number' and (v_item ->> 'confidence')::numeric between 0.6 and 1;
        if v_ok then v_recognized := v_recognized + 1; end if;
      else raise exception 'invalid_result' using errcode = '22023';
      end if;
      v_answered := v_answered + 1;
      if v_ok then v_correct := v_correct + 1; else v_mistakes := v_mistakes + 1; end if;
      if v_mistakes = 3 and v_i < v_n - 1 then raise exception 'answers_after_last_heart' using errcode = '22023'; end if;
    end loop;
    if v_mistakes < 3 and v_answered < v_total then raise exception 'round_incomplete' using errcode = '22023'; end if;
    if v_elapsed < v_recognized * 1.0 then raise exception 'too_fast' using errcode = 'P0001'; end if;   -- 1 s steady per sign
    v_completed := v_mistakes < 3;
    v_score := v_correct * 20;
    v_xp := 2 * v_correct;                                                              -- max 10
  end if;

  -- XP: once per session, within the daily cap for this game.
  select coalesce(sum(g.xp_awarded), 0) into v_today from public.game_sessions g
   where g.user_id = v_me and g.game = s.game and g.status = 'submitted'
     and g.submitted_at >= date_trunc('day', now() at time zone 'utc') at time zone 'utc';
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

  -- Personal bests (Speed: most correct; Memory: fewest moves, then fastest; others: best score).
  v_variant := s.deck || coalesce(':' || s.difficulty, '');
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

  return jsonb_build_object('ok', true, 'game', s.game, 'completed', v_completed, 'correct', v_correct,
    'mistakes', v_mistakes, 'answered', v_answered, 'total', v_total, 'moves', v_moves, 'score', v_score,
    'duration_ms', (v_elapsed * 1000)::int, 'xp_awarded', v_xp, 'xp_capped', v_today >= public.game_daily_xp_cap(),
    'new_best', v_new_best,
    'best_score', (select best_score from public.game_stats where user_id = v_me and game = s.game and variant = v_variant),
    'best_moves', (select best_moves from public.game_stats where user_id = v_me and game = s.game and variant = v_variant),
    'achievements', coalesce(v_awards, '[]'::jsonb));
end $$;

-- The learner's personal bests and today's game XP.
create or replace function public.get_game_stats() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid();
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  return jsonb_build_object('ok', true, 'daily_xp_cap', public.game_daily_xp_cap(), 'stats', coalesce((
    select jsonb_agg(jsonb_build_object('game', gs.game, 'variant', gs.variant, 'plays', gs.plays, 'completions', gs.completions,
             'best_score', gs.best_score, 'best_moves', gs.best_moves, 'best_time_ms', gs.best_time_ms,
             'xp_today', (select coalesce(sum(g.xp_awarded), 0) from public.game_sessions g where g.user_id = v_me and g.game = gs.game
                           and g.status = 'submitted' and g.submitted_at >= date_trunc('day', now() at time zone 'utc') at time zone 'utc'))
             order by gs.game, gs.variant)
      from public.game_stats gs where gs.user_id = v_me), '[]'::jsonb));
end $$;

revoke all on function public.start_game_session(text, text, text), public.submit_game_session(uuid, jsonb), public.get_game_stats(),
                        public.game_pick(text[], int), public.game_options(text[], text), public.game_title(text), public.game_daily_xp_cap()
  from public, anon;
grant execute on function public.start_game_session(text, text, text), public.submit_game_session(uuid, jsonb), public.get_game_stats()
  to authenticated;

-- Achievements: the existing metrics unchanged, plus three game metrics.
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
      return coalesce((select max(gs.best_score) from public.game_stats gs where gs.user_id = p_user and gs.game = 'speed_challenge'), 0);
    else
      return 0;
  end case;
end $function$;

insert into public.badges (code, title, description, icon_path, criteria, xp_reward, sort_order)
values
  ('game_first', 'Game Time', 'Finish your first sign game.', 'star', '{"metric":"games_completed","target":1}', 10, 110),
  ('game_explorer', 'Game Explorer', 'Finish all five sign games.', 'trophy', '{"metric":"distinct_games_completed","target":5}', 25, 120),
  ('speed_15', 'Quick Hands', 'Get 15 right in one Speed Challenge.', 'flame', '{"metric":"speed_best","target":15}', 20, 130)
on conflict (code) do nothing;
