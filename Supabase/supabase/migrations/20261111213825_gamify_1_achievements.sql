-- Achievements with bonus XP (extends the existing public.badges / public.user_badges / public.xp_transactions).
--   * badges gets xp_reward, sort_order, is_active; badges.criteria = {"metric": "...", "target": n, ...}.
--   * public.award_achievements(user) evaluates every active badge on the SERVER and, in one transaction per badge:
--     inserts user_badges (PK user+badge => once), inserts the bonus into xp_transactions (unique award_key => once).
--     A per-user advisory lock serialises concurrent calls; retries are no-ops.
--   * Bonus XP never counts toward XP milestones: the 'base_xp' metric ignores source_type 'achievement'.
--   * Called by a trigger when a lesson session finishes (same transaction as submit_lesson) and by the
--     sync_achievements() RPC (e.g. on opening Profile). The client never sends XP or unlocks.
-- Existing rows are not changed (badges was empty; xp_transactions keeps its rows).

alter table public.badges
  add column if not exists xp_reward integer not null default 0 check (xp_reward between 0 and 1000),
  add column if not exists sort_order integer not null default 0,
  add column if not exists is_active boolean not null default true;

-- 'achievement' joins the allowed XP sources (widening only).
alter table public.xp_transactions drop constraint xp_transactions_source_type_check;
alter table public.xp_transactions add constraint xp_transactions_source_type_check
  check (source_type = any (array['lesson', 'daily_challenge', 'bonus', 'adjustment', 'achievement']));

-- When the user first saw the unlock celebration (null = still to celebrate).
alter table public.user_badges add column if not exists celebrated_at timestamptz;

-- ---------- Catalog (idempotent; edit rows later to tune, add rows for new achievements) ----------
insert into public.badges (code, title, description, icon_path, criteria, xp_reward, sort_order) values
  ('first_steps',      'First Steps',       'Complete your first lesson.',                         'steps',   '{"metric":"lessons_completed","target":1}', 10, 10),
  ('number_explorer',  'Number Explorer',   'Complete the lesson Numbers 0–5.',                    'numbers', jsonb_build_object('metric','lesson_completed','target',1,
        'lesson_id', (select l.id from public.lessons l join public.units u on u.id = l.unit_id where u.title = 'Numbers' and l.title = 'Numbers 0–5' limit 1)), 15, 20),
  ('number_master',    'Number Master',     'Pass the Numbers quiz.',                              'trophy',  jsonb_build_object('metric','lesson_completed','target',1,
        'lesson_id', (select l.id from public.lessons l join public.units u on u.id = l.unit_id where u.title = 'Numbers' and l.lesson_type = 'quiz' and l.is_published order by l.sort_order limit 1)), 30, 30),
  ('perfect_score',    'Perfect Score',     'Pass a quiz without a single mistake.',               'star',    '{"metric":"perfect_quizzes","target":1}', 40, 40),
  ('streak_3',         'Three-Day Streak',  'Learn three days in a row.',                          'flame',   '{"metric":"streak","target":3}', 20, 50),
  ('streak_7',         'Seven-Day Streak',  'Learn seven days in a row.',                          'flame',   '{"metric":"streak","target":7}', 50, 60),
  ('camera_beginner',  'Camera Beginner',   'Have your first sign recognized by the camera.',      'camera',  '{"metric":"recognitions","target":1}', 15, 70),
  ('sign_expert',      'Sign Expert',       'Have 50 signs recognized by the camera.',             'hand',    '{"metric":"recognitions","target":50}', 60, 80),
  ('dedicated_learner','Dedicated Learner', 'Complete 20 lessons.',                                'book',    '{"metric":"lessons_completed","target":20}', 75, 90),
  ('century_club',     'Century Club',      'Earn 100 XP from lessons (achievement bonuses don''t count).', 'medal', '{"metric":"base_xp","target":100}', 25, 100)
on conflict (code) do nothing;

-- ---------- Metrics ----------
-- The current value of one metric for one user (server data only).
create or replace function public.achievement_metric(p_user uuid, p_criteria jsonb) returns integer
language plpgsql stable security definer set search_path = '' as $$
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
    else
      return 0;
  end case;
end $$;
revoke execute on function public.achievement_metric(uuid, jsonb) from public, anon, authenticated;

-- ---------- Award (internal) ----------
-- Unlocks every reached, not-yet-earned active badge for p_user. Returns the newly unlocked badges.
-- Safe to call any number of times, concurrently, or on a retried request.
create or replace function public.award_achievements(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_badge public.badges;
  v_new jsonb := '[]'::jsonb;
  v_inserted boolean;
  v_xp integer;
begin
  if p_user is null or not exists (select 1 from public.profiles where id = p_user) then return v_new; end if;
  perform pg_advisory_xact_lock(hashtextextended('achievements:' || p_user::text, 0));

  for v_badge in
    select b.* from public.badges b
     where b.is_active
       and not exists (select 1 from public.user_badges ub where ub.user_id = p_user and ub.badge_id = b.id)
     order by b.sort_order, b.code
  loop
    if public.achievement_metric(p_user, v_badge.criteria) < greatest(coalesce((v_badge.criteria->>'target')::integer, 1), 1) then
      continue;
    end if;

    v_inserted := false;
    insert into public.user_badges (user_id, badge_id) values (p_user, v_badge.id)
      on conflict do nothing returning true into v_inserted;
    if not coalesce(v_inserted, false) then continue; end if;

    v_xp := 0;
    if v_badge.xp_reward > 0 then
      insert into public.xp_transactions (user_id, source_type, source_id, amount, award_key, description)
      values (p_user, 'achievement', v_badge.id, v_badge.xp_reward,
              'achievement:' || v_badge.code || ':' || p_user::text, 'Achievement: ' || v_badge.title)
      on conflict (award_key) do nothing
      returning amount into v_xp;
      v_xp := coalesce(v_xp, 0);
    end if;

    v_new := v_new || jsonb_build_object('code', v_badge.code, 'title', v_badge.title, 'description', v_badge.description,
                                         'icon', v_badge.icon_path, 'xp_reward', v_xp);
  end loop;
  return v_new;
end $$;
revoke execute on function public.award_achievements(uuid) from public, anon, authenticated;

-- A finished lesson / quiz session (submit_lesson's last step) checks achievements in the same transaction.
create or replace function public.lesson_sessions_award_achievements() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if new.status in ('completed', 'failed') and old.status is distinct from new.status then
    perform public.award_achievements(new.user_id);
  end if;
  return new;
end $$;
revoke execute on function public.lesson_sessions_award_achievements() from public, anon, authenticated;
drop trigger if exists lesson_sessions_award_achievements on public.lesson_sessions;
create trigger lesson_sessions_award_achievements after update of status on public.lesson_sessions
  for each row execute function public.lesson_sessions_award_achievements();

-- ---------- RPCs for the app ----------

-- Catalog + my progress. Locked badges show progress toward the target.
create or replace function public.get_achievements() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_items jsonb;
begin
  if v_me is null then return public.community_err('not_authenticated'); end if;
  select coalesce(jsonb_agg(jsonb_build_object(
           'code', b.code, 'title', b.title, 'description', b.description, 'icon', b.icon_path,
           'xp_reward', b.xp_reward, 'target', greatest(coalesce((b.criteria->>'target')::integer, 1), 1),
           'progress', least(public.achievement_metric(v_me, b.criteria), greatest(coalesce((b.criteria->>'target')::integer, 1), 1)),
           'earned', ub.user_id is not null, 'earned_at', ub.earned_at, 'celebrated', ub.celebrated_at is not null)
         order by (ub.user_id is null), b.sort_order, b.code), '[]'::jsonb)
    into v_items
    from public.badges b
    left join public.user_badges ub on ub.badge_id = b.id and ub.user_id = v_me
   where b.is_active or ub.user_id is not null;
  return jsonb_build_object('ok', true, 'items', v_items,
    'earned', (select count(*) from jsonb_array_elements(v_items) i where (i->>'earned')::boolean),
    'total', jsonb_array_length(v_items),
    'bonus_xp', coalesce((select sum(amount) from public.xp_transactions where user_id = v_me and source_type = 'achievement'), 0));
end $$;

-- Re-checks my achievements (e.g. a streak reached outside a lesson) and returns the ones not yet celebrated.
create or replace function public.sync_achievements() returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  perform public.award_achievements(v_me);
  return jsonb_build_object('ok', true, 'uncelebrated', coalesce((
    select jsonb_agg(jsonb_build_object('code', b.code, 'title', b.title, 'description', b.description, 'icon', b.icon_path,
                                        'xp_reward', b.xp_reward, 'earned_at', ub.earned_at) order by ub.earned_at, b.sort_order)
      from public.user_badges ub join public.badges b on b.id = ub.badge_id
     where ub.user_id = v_me and ub.celebrated_at is null), '[]'::jsonb));
end $$;

-- The app showed the celebration for these badges (so it isn't shown again on another device).
create or replace function public.mark_achievements_celebrated(p_codes text[]) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  update public.user_badges ub set celebrated_at = now()
    from public.badges b
   where b.id = ub.badge_id and ub.user_id = v_me and ub.celebrated_at is null and b.code = any (coalesce(p_codes, '{}'));
  return jsonb_build_object('ok', true);
end $$;

revoke execute on function public.get_achievements(), public.sync_achievements(), public.mark_achievements_celebrated(text[]) from public, anon;
grant execute on function public.get_achievements(), public.sync_achievements(), public.mark_achievements_celebrated(text[]) to authenticated;

-- Existing learners: award what they already reached (their XP history is kept; bonuses are added once).
do $$
declare v uuid;
begin
  for v in select p.id from public.profiles p loop
    perform public.award_achievements(v);
  end loop;
end $$;
