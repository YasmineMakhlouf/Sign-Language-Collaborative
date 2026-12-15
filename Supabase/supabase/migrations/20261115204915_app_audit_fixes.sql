-- App audit fixes (2026-11-15). ADDITIVE / REPLACE ONLY: no DROP, DELETE or TRUNCATE; no stored streak, XP, badge or
-- progress row is changed or reset. Function signatures are unchanged (create or replace).
--
-- 1. One learning-day policy everywhere: the learner's user_settings.timezone, else Asia/Beirut (what submit_lesson and
--    the reminders already use). learning_day / learning_day_start.
-- 2. Streaks: record_learning_activity(user) = the exact rule of submit_lesson (same day: unchanged; next day: +1;
--    later: restart at 1; longest = max). Finished game rounds and Missing Letter levels now count as learning
--    activity too (they were added after the streak logic and never updated it).
--    get_my_stats(): total XP (server-side sum), XP this week, and the EFFECTIVE current streak — 0 once a learning day
--    was missed (the stored value only resets at the next activity, so screens showed an old streak).
-- 3. Game XP daily cap counts the learner's day (was the UTC day).
-- 4. Guess the Missing Letter had no XP at all: first completion of each level now gives the same XP as a learning
--    level (10, once per level: award_key game_level:<level>:<user>).
-- 5. Notifications: mark_notifications_read / mark_all_notifications_read return the new unread count (the badge is
--    reconciled from the same request); notifications_generate only ranks last week for learners who earned XP then
--    (it re-ranked every learner on every badge refresh for everyone else).

create or replace function public.learning_timezone(p_user uuid) returns text
language sql stable security definer set search_path = '' as $$
  select coalesce((select s.timezone from public.user_settings s where s.user_id = p_user
                    and exists (select 1 from pg_catalog.pg_timezone_names z where z.name = s.timezone)), 'Asia/Beirut') $$;

create or replace function public.learning_day(p_user uuid) returns date
language sql stable security definer set search_path = '' as $$
  select (now() at time zone public.learning_timezone(p_user))::date $$;

create or replace function public.learning_day_start(p_user uuid) returns timestamptz
language sql stable security definer set search_path = '' as $$
  select (public.learning_day(p_user)::timestamp) at time zone public.learning_timezone(p_user) $$;

-- Same rule as submit_lesson's streak update. Idempotent within a day. Returns the current streak.
create or replace function public.record_learning_activity(p_user uuid) returns int
language plpgsql volatile security definer set search_path = '' as $$
declare v_today date := public.learning_day(p_user); v_streak int;
begin
  insert into public.streaks as s (user_id, current_streak, longest_streak, last_active_date)
  values (p_user, 1, 1, v_today)
  on conflict (user_id) do update set
    current_streak = case when s.last_active_date = v_today then s.current_streak
                          when s.last_active_date = v_today - 1 then s.current_streak + 1 else 1 end,
    longest_streak = greatest(s.longest_streak, case when s.last_active_date = v_today then s.current_streak
                          when s.last_active_date = v_today - 1 then s.current_streak + 1 else 1 end),
    last_active_date = greatest(coalesce(s.last_active_date, v_today), v_today)
  returning current_streak into v_streak;
  return v_streak;
end $$;

-- The signed-in learner's totals for the headers, Profile and Progress (one request instead of downloading every XP row).
create or replace function public.get_my_stats() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_today date; v_last date; v_current int; v_longest int;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  v_today := public.learning_day(v_me);
  select s.last_active_date, s.current_streak, s.longest_streak into v_last, v_current, v_longest from public.streaks s where s.user_id = v_me;
  return jsonb_build_object('ok', true,
    'total_xp', coalesce((select sum(x.amount) from public.xp_transactions x where x.user_id = v_me), 0),
    'xp_this_week', coalesce((select sum(x.amount) from public.xp_transactions x where x.user_id = v_me and x.amount > 0
                               and x.created_at >= public.week_start_utc(now())), 0),
    'current_streak', case when v_last is not null and v_last >= v_today - 1 then coalesce(v_current, 0) else 0 end,
    'longest_streak', coalesce(v_longest, 0),
    'active_today', v_last = v_today,
    'last_active_date', v_last,
    'learning_day', v_today,
    'timezone', public.learning_timezone(v_me));
end $$;

-- Game XP within the learner's day.
create or replace function public.game_xp_today(p_user uuid, p_game text) returns int
language sql stable security definer set search_path = '' as $$
  select coalesce(sum(g.xp_awarded), 0)::int from public.game_sessions g
   where g.user_id = p_user and g.game = p_game and g.status = 'submitted' and g.submitted_at >= public.learning_day_start(p_user) $$;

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
  v_streak int;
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
      v_xp := v_correct + case when v_completed then 5 else 0 end;
    else
      if v_elapsed < 55 then raise exception 'round_not_finished' using errcode = 'P0001'; end if;
      if v_answered > floor(least(v_elapsed, 65) / 0.35) then raise exception 'too_fast' using errcode = 'P0001'; end if;
      v_completed := true;
      v_score := v_correct;
      v_xp := least(v_correct, 20);
    end if;

  elsif s.game = 'match_signs' then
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
    v_xp := 8 + case when v_mistakes = 0 then 2 else 0 end;

  elsif s.game = 'memory' then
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
            + case when v_moves <= v_pairs + 2 then 3 else 0 end;

  else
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
    if v_elapsed < v_recognized * 1.0 then raise exception 'too_fast' using errcode = 'P0001'; end if;
    v_completed := v_mistakes < 3;
    v_score := v_correct * 20;
    v_xp := 2 * v_correct;
  end if;

  -- XP: once per session, within the daily cap for this game (the learner's day).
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

  -- A played round is learning activity (daily streak).
  if v_answered > 0 then v_streak := public.record_learning_activity(v_me); end if;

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
    'new_best', v_new_best, 'current_streak', v_streak,
    'best_score', (select best_score from public.game_stats where user_id = v_me and game = s.game and variant = v_variant),
    'best_moves', (select best_moves from public.game_stats where user_id = v_me and game = s.game and variant = v_variant),
    'achievements', coalesce(v_awards, '[]'::jsonb));
end $$;

create or replace function public.get_game_stats() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid();
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  return jsonb_build_object('ok', true, 'daily_xp_cap', public.game_daily_xp_cap(), 'stats', coalesce((
    select jsonb_agg(jsonb_build_object('game', gs.game, 'variant', gs.variant, 'plays', gs.plays, 'completions', gs.completions,
             'best_score', gs.best_score, 'best_moves', gs.best_moves, 'best_time_ms', gs.best_time_ms,
             'xp_today', public.game_xp_today(v_me, gs.game))
             order by gs.game, gs.variant)
      from public.game_stats gs where gs.user_id = v_me), '[]'::jsonb));
end $$;

-- Guess the Missing Letter: unchanged rules, plus XP on the FIRST completion of a level (10, like a learning level),
-- learning activity for the streak, and achievements.
create or replace function public.submit_game_level(p_level_id uuid, p_results jsonb) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_level public.game_levels%rowtype;
  v_total int; v_answered int := 0; v_correct int := 0; v_mistakes int := 0;
  v_item jsonb; v_row public.game_level_items%rowtype; v_ok boolean; v_status text; v_was_completed boolean;
  v_xp int := 0; v_streak int; v_awards jsonb;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if p_results is null or jsonb_typeof(p_results) <> 'array' or jsonb_array_length(p_results) > 100 then
    raise exception 'invalid_results' using errcode = '22023';
  end if;
  select * into v_level from public.game_levels where id = p_level_id and is_published;
  if not found then raise exception 'level_not_available' using errcode = 'P0002'; end if;
  perform pg_advisory_xact_lock(hashtextextended('game:' || v_me::text || ':' || p_level_id::text, 0));
  v_was_completed := exists (select 1 from public.game_level_progress where user_id = v_me and level_id = p_level_id and status = 'completed');
  if not v_was_completed and v_level.level > 1 and not exists (
       select 1 from public.game_levels pl join public.game_level_progress pp on pp.level_id = pl.id
        where pl.game = v_level.game and pl.level = v_level.level - 1 and pp.user_id = v_me and pp.status = 'completed') then
    raise exception 'level_locked' using errcode = '42501';
  end if;
  if exists (select 1 from public.game_level_progress where user_id = v_me and level_id = p_level_id
               and last_played_at > now() - interval '5 seconds') then
    raise exception 'submitted_too_recently' using errcode = 'P0001';
  end if;
  if (select count(*) from jsonb_array_elements(p_results)) <> (select count(distinct a->>'item_id') from jsonb_array_elements(p_results) a) then
    raise exception 'duplicate_items' using errcode = '22023';
  end if;
  select count(*) into v_total from public.game_level_items where level_id = p_level_id;

  for v_item in select * from jsonb_array_elements(p_results) loop
    select * into v_row from public.game_level_items
     where id = case when coalesce(v_item->>'item_id', '') ~ '^[0-9a-fA-F-]{36}$' then (v_item->>'item_id')::uuid end
       and level_id = p_level_id;
    if not found then raise exception 'item_not_in_level' using errcode = '22023'; end if;
    if v_item->>'result' = 'skipped' then v_ok := false;
    elsif v_item->>'result' = 'recognized' then
      v_ok := v_item->>'model_key' = v_row.recognition_model_key
          and v_item->>'model_version' = (select m.version from public.recognition_models m where m.key = v_row.recognition_model_key and m.is_active)
          and v_item->>'label' = v_row.expected_label
          and jsonb_typeof(v_item->'confidence') = 'number' and (v_item->>'confidence')::numeric between 0.6 and 1;
    else raise exception 'invalid_result' using errcode = '22023';
    end if;
    v_answered := v_answered + 1;
    if v_ok then v_correct := v_correct + 1; else v_mistakes := v_mistakes + 1; end if;
  end loop;

  if v_mistakes > 3 then raise exception 'too_many_mistakes' using errcode = '22023'; end if;
  if v_mistakes < 3 and v_answered < v_total then raise exception 'level_incomplete' using errcode = '22023'; end if;
  v_status := case when v_mistakes < 3 and v_answered = v_total then 'completed' else 'in_progress' end;

  insert into public.game_level_progress as p (user_id, level_id, status, best_correct, attempts, first_completed_at, last_played_at)
  values (v_me, p_level_id, v_status, v_correct, 1, case when v_status = 'completed' then now() end, now())
  on conflict (user_id, level_id) do update set
    status = case when p.status = 'completed' or excluded.status = 'completed' then 'completed' else 'in_progress' end,
    best_correct = greatest(p.best_correct, excluded.best_correct), attempts = p.attempts + 1,
    first_completed_at = coalesce(p.first_completed_at, excluded.first_completed_at), last_played_at = now();

  if v_status = 'completed' and not v_was_completed then
    insert into public.xp_transactions (user_id, source_type, source_id, amount, award_key, description)
    values (v_me, 'bonus', p_level_id, 10, 'game_level:' || p_level_id::text || ':' || v_me::text,
            'Missing Letter: Level ' || v_level.level || ' · ' || v_level.title)
    on conflict (award_key) do nothing
    returning amount into v_xp;
    v_xp := coalesce(v_xp, 0);
  end if;
  if v_answered > 0 then v_streak := public.record_learning_activity(v_me); end if;
  v_awards := public.award_achievements(v_me);

  return jsonb_build_object('ok', true, 'status', v_status, 'passed', v_status = 'completed', 'correct', v_correct,
                            'total', v_total, 'mistakes', v_mistakes, 'first_completion', v_status = 'completed' and not v_was_completed,
                            'xp_awarded', v_xp, 'current_streak', v_streak, 'achievements', coalesce(v_awards, '[]'::jsonb),
                            'next_level_unlocked', v_status = 'completed' and exists (
                                select 1 from public.game_levels n where n.game = v_level.game and n.level = v_level.level + 1 and n.is_published));
end $$;

-- Notifications: return the new unread count with each mark-read.
create or replace function public.mark_notifications_read(p_ids uuid[]) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  update public.notifications set read_at = now() where user_id = v_me and read_at is null and id = any (coalesce(p_ids, '{}'));
  return jsonb_build_object('ok', true,
    'unread', (select count(*) from public.notifications n where n.user_id = v_me and n.read_at is null
                 and (n.actor_id is null or not public.community_blocked(v_me, n.actor_id))));
end $$;

create or replace function public.mark_all_notifications_read() returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  update public.notifications set read_at = now() where user_id = v_me and read_at is null;
  return jsonb_build_object('ok', true, 'unread', 0);
end $$;

-- Same reminders and weekly results; the weekly ranking is only computed for a learner who earned XP last week
-- (before: every badge refresh of every other learner ranked everyone).
create or replace function public.notifications_generate(p_user uuid) returns void
language plpgsql security definer set search_path = '' as $$
declare
  v_tz text;
  v_local timestamp;
  v_last date;
  v_streak integer;
  v_prev timestamptz := public.week_start_utc(now()) - interval '7 days';
  v_rank bigint;
  v_xp integer;
  v_count bigint;
begin
  select s.timezone into v_tz from public.user_settings s where s.user_id = p_user;
  if v_tz is null or not exists (select 1 from pg_catalog.pg_timezone_names z where z.name = v_tz) then v_tz := 'Asia/Beirut'; end if;
  v_local := now() at time zone v_tz;
  select last_active_date, current_streak into v_last, v_streak from public.streaks where user_id = p_user;
  if extract(hour from v_local) >= 17 and (v_last is null or v_last < v_local::date) then
    perform public.notify(p_user, 'learning_reminder',
      case when v_last = v_local::date - 1 and coalesce(v_streak, 0) > 0
           then 'Keep your ' || v_streak || '-day streak!' else 'Time to practice' end,
      'A few minutes of signing today keeps your progress going.',
      jsonb_build_object('screen', 'roadmap'), 'reminder:' || v_local::date);
  end if;

  if not exists (select 1 from public.notifications where user_id = p_user and dedupe_key = 'weekly:' || v_prev::date)
     and exists (select 1 from public.xp_transactions x where x.user_id = p_user and x.amount > 0
                   and x.created_at >= v_prev and x.created_at < v_prev + interval '7 days') then
    select r.rank_position, r.weekly_xp into v_rank, v_xp from public.weekly_ranking(v_prev, p_user) r where r.user_id = p_user;
    if v_rank is not null then
      select count(*) into v_count from public.weekly_ranking(v_prev, null);
      perform public.notify(p_user, 'weekly_results',
        case when v_rank <= 3 then 'Top 3 last week: #' || v_rank || '!' else 'Last week you finished #' || v_rank end,
        'You earned ' || v_xp || ' XP (' || v_count || ' learners ranked). A new week has started — good luck!',
        jsonb_build_object('screen', 'leaderboard', 'week', -1, 'rank', v_rank, 'xp', v_xp), 'weekly:' || v_prev::date);
    end if;
  end if;
end $$;

revoke all on function public.learning_timezone(uuid), public.learning_day(uuid), public.learning_day_start(uuid),
                        public.record_learning_activity(uuid), public.game_xp_today(uuid, text) from public, anon, authenticated;
revoke all on function public.get_my_stats() from public, anon;
grant execute on function public.get_my_stats() to authenticated;
