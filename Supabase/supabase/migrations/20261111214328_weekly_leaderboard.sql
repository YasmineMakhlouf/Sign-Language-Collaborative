-- Weekly XP leaderboard.
--   * Week = Monday 00:00 UTC to the next Monday 00:00 UTC (same for everyone, computed on the server).
--   * Weekly XP = SUM of positive public.xp_transactions rows created in that week. The ledger is never reset, so
--     lifetime XP is untouched; achievement bonuses are ledger rows (unique award_key), so they count exactly once.
--   * Ranking on the server, stable tie-break: more XP first, then whoever reached their total first, then user id.
--   * Shown: username, display name, avatar path, weekly XP. Never email / role / private profile fields.
--     Excluded: accounts without a chosen username, suspended / banned accounts, users who turned the leaderboard
--     off (profiles.show_on_leaderboard; they still see their own position) and anyone blocked either way.
--   * Weekly results notification: created lazily (notifications_generate) the first time the user opens the app
--     in a new week, once per week (dedupe key weekly:<week start>).
-- The older get_leaderboard() is unchanged.

alter table public.profiles add column if not exists show_on_leaderboard boolean not null default true;
create index if not exists xp_transactions_created on public.xp_transactions (created_at) include (user_id, amount);

-- Start of the week containing p_at (UTC Monday 00:00).
create or replace function public.week_start_utc(p_at timestamptz) returns timestamptz
language sql immutable set search_path = '' as $$
  select (date_trunc('week', p_at at time zone 'UTC')) at time zone 'UTC';
$$;

-- Ranked weekly totals as seen by p_viewer (p_viewer null = nobody's blocks applied; used for results).
create or replace function public.weekly_ranking(p_start timestamptz, p_viewer uuid)
returns table (user_id uuid, weekly_xp integer, last_at timestamptz, rank_position bigint)
language sql stable security definer set search_path = '' as $$
  with totals as (
    select x.user_id, sum(x.amount)::integer as xp, max(x.created_at) as last_at
      from public.xp_transactions x
     where x.created_at >= p_start and x.created_at < p_start + interval '7 days' and x.amount > 0
     group by x.user_id)
  select t.user_id, t.xp, t.last_at, row_number() over (order by t.xp desc, t.last_at asc, t.user_id)
    from totals t join public.profiles p on p.id = t.user_id
   where p.username_chosen
     and (p.show_on_leaderboard or p.id = p_viewer)
     and public.account_status(p.id) = 'active'
     and (p_viewer is null or p.id = p_viewer or not public.community_blocked(p_viewer, p.id));
$$;
revoke execute on function public.weekly_ranking(timestamptz, uuid) from public, anon, authenticated;

-- p_week: 0 = this week, -1 = last week.
create or replace function public.get_weekly_leaderboard(p_week integer default 0, p_limit integer default 50, p_offset integer default 0)
returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_week integer := least(greatest(coalesce(p_week, 0), -1), 0);
  v_limit integer := least(greatest(coalesce(p_limit, 50), 1), 100);
  v_offset integer := greatest(coalesce(p_offset, 0), 0);
  v_start timestamptz := public.week_start_utc(now()) + make_interval(days => 7 * v_week);
  v_items jsonb;
  v_me_row jsonb;
  v_total integer;
begin
  select count(*),
         coalesce(jsonb_agg(jsonb_build_object(
           'rank', r.rank_position, 'user_id', r.user_id, 'username', p.username, 'display_name', p.display_name,
           'avatar_path', p.avatar_path, 'weekly_xp', r.weekly_xp, 'is_me', r.user_id = v_me,
           'is_friend', public.community_are_friends(v_me, r.user_id)) order by r.rank_position)
           filter (where r.rank_position > v_offset and r.rank_position <= v_offset + v_limit), '[]'::jsonb),
         (jsonb_agg(jsonb_build_object('rank', r.rank_position, 'weekly_xp', r.weekly_xp)) filter (where r.user_id = v_me))->0
    into v_total, v_items, v_me_row
    from public.weekly_ranking(v_start, v_me) r join public.profiles p on p.id = r.user_id;

  return jsonb_build_object('ok', true, 'week', v_week, 'week_start', v_start, 'week_end', v_start + interval '7 days',
    'next_reset_at', public.week_start_utc(now()) + interval '7 days', 'server_now', now(),
    'items', v_items, 'total', v_total, 'has_more', v_total > v_offset + v_limit,
    'me', coalesce(v_me_row, jsonb_build_object('rank', null, 'weekly_xp', 0)),
    'visible', (select show_on_leaderboard from public.profiles where id = v_me));
end $$;

create or replace function public.set_leaderboard_visibility(p_visible boolean) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_visible is null then return public.community_err('invalid'); end if;
  update public.profiles set show_on_leaderboard = p_visible where id = v_me;
  return jsonb_build_object('ok', true, 'visible', p_visible);
end $$;

revoke execute on function public.get_weekly_leaderboard(integer, integer, integer), public.set_leaderboard_visibility(boolean) from public, anon;
grant execute on function public.get_weekly_leaderboard(integer, integer, integer), public.set_leaderboard_visibility(boolean) to authenticated;

-- Lazily generated notifications: learning reminder (unchanged) + last week's result, once per week.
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

  if not exists (select 1 from public.notifications where user_id = p_user and dedupe_key = 'weekly:' || v_prev::date) then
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
revoke execute on function public.notifications_generate(uuid) from public, anon, authenticated;
