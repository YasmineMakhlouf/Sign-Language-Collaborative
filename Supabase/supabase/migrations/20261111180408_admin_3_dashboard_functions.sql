-- Admin 3/4: Owner/Admin Dashboard functions. Every function checks the caller's role from profiles.role
-- by auth.uid() (never by email), every change writes public.admin_audit_log, lists are paginated, and
-- private chats stay private: moderators only see message text that a reporter explicitly submitted.
-- Owner: everything. Admin (future delegation): view, review reports, warn, suspend up to 30 days,
-- remove reported messages. Owner only: ban, reactivate a ban, appeals, publishing, categories, audit log.

-- ---------- Helpers ----------

create or replace function public.admin_clamp(p_value integer, p_default integer, p_min integer, p_max integer) returns integer
language sql immutable set search_path = '' as $$ select least(greatest(coalesce(p_value, p_default), p_min), p_max) $$;

-- At most 60 audited actions per minute per staff member (protects against loops / accidental floods).
create or replace function public.admin_rate_check() returns void
language plpgsql security definer set search_path = '' as $$
begin
  if (select count(*) from public.admin_audit_log where actor_id = auth.uid() and created_at > now() - interval '1 minute') >= 60 then
    raise exception 'rate_limited' using errcode = 'P0001';
  end if;
end $$;

create or replace function public.admin_user_brief(p_user uuid) returns jsonb
language sql stable security definer set search_path = '' as $$
  select coalesce((select jsonb_build_object(
           'user_id', p.id, 'username', p.username, 'display_name', p.display_name, 'avatar_path', p.avatar_path,
           'role', p.role, 'status', public.account_status(p.id),
           'suspended_until', (select m.suspended_until from public.account_moderation m
                                where m.user_id = p.id and public.account_status(p.id) = 'suspended'),
           'exists', true)
         from public.profiles p where p.id = p_user),
         jsonb_build_object('user_id', p_user, 'exists', false, 'status', 'deleted'));
$$;

create or replace function public.admin_violation_count(p_user uuid) returns integer
language sql stable security definer set search_path = '' as $$
  select count(*)::integer from public.moderation_actions
   where target_user_id = p_user and action in ('warn', 'suspend', 'ban', 'hide_message');
$$;

revoke execute on function public.admin_clamp(integer, integer, integer, integer), public.admin_rate_check(),
  public.admin_user_brief(uuid), public.admin_violation_count(uuid) from public, anon, authenticated;

-- ---------- Identity (used to show the dashboard entry only to staff; the backend checks again) ----------

create or replace function public.admin_whoami() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_role text;
begin
  if v_me is null then return jsonb_build_object('ok', true, 'role', null); end if;
  v_role := public.staff_role(v_me);
  if v_role is null then return jsonb_build_object('ok', true, 'role', null); end if;
  return jsonb_build_object('ok', true, 'role', v_role, 'user_id', v_me,
    'username', (select username from public.profiles where id = v_me),
    'email', (select email from auth.users where id = v_me));
end $$;

-- ---------- Overview & analytics (real data only) ----------
-- Metric definitions (also shown in the dashboard):
--   active user   = signed in, started a lesson or sent a message during the period
--   daily active  = started a lesson or sent a message that day (UTC)
--   pending report= status open (pending) or under_review; resolved = resolved, reviewed, actioned or dismissed
--   lesson completed = a lesson session finished with status completed

create or replace function public.admin_overview(p_days integer default 30) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_days integer := public.admin_clamp(p_days, 30, 1, 365);
  v_since timestamptz := now() - make_interval(days => public.admin_clamp(p_days, 30, 1, 365));
begin
  perform public.require_staff('admin');
  return jsonb_build_object(
    'ok', true, 'days', v_days,
    'total_users', (select count(*) from public.profiles),
    'new_users', (select count(*) from auth.users where created_at >= v_since),
    'active_users', (select count(*) from (
        select id as uid from auth.users where last_sign_in_at >= v_since
        union select user_id from public.lesson_sessions where started_at >= v_since
        union select sender_id from public.messages where created_at >= v_since) a),
    'suspended_users', (select count(*) from public.account_moderation where status = 'suspended' and suspended_until > now()),
    'banned_users', (select count(*) from public.account_moderation where status = 'banned'),
    'staff', (select count(*) from public.profiles where role in ('owner', 'admin')),
    'friendships', (select count(*) from public.friendships),
    'conversations', (select count(*) from public.conversations),
    'active_conversations', (select count(distinct conversation_id) from public.messages where created_at >= v_since),
    'messages_total', (select count(*) from public.messages),
    'messages_period', (select count(*) from public.messages where created_at >= v_since),
    'reports_pending', (select count(*) from public.user_reports where status in ('open', 'under_review')),
    'reports_resolved', (select count(*) from public.user_reports where status in ('resolved', 'reviewed', 'actioned', 'dismissed')),
    'reports_period', (select count(*) from public.user_reports where created_at >= v_since),
    'appeals_pending', (select count(*) from public.appeals where status = 'pending'),
    'lessons_completed', (select count(*) from public.lesson_sessions where status = 'completed'),
    'lessons_completed_period', (select count(*) from public.lesson_sessions where status = 'completed' and completed_at >= v_since),
    'lesson_sessions_period', (select count(*) from public.lesson_sessions where started_at >= v_since),
    'xp_period', (select coalesce(sum(amount), 0) from public.xp_transactions where amount > 0 and created_at >= v_since));
end $$;

-- Daily series for charts: registrations | active_users | messages | reports | lessons_completed | lesson_sessions
create or replace function public.admin_timeseries(p_metric text, p_days integer default 30) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_days integer := public.admin_clamp(p_days, 30, 7, 90);
  v_from date := (now() at time zone 'utc')::date - (public.admin_clamp(p_days, 30, 7, 90) - 1);
  v_items jsonb;
begin
  perform public.require_staff('admin');
  if p_metric not in ('registrations', 'active_users', 'messages', 'reports', 'lessons_completed', 'lesson_sessions') then
    return public.community_err('invalid_metric');
  end if;
  with events as (
    select (created_at at time zone 'utc')::date as day, id::text as k from auth.users where p_metric = 'registrations'
    union all select (created_at at time zone 'utc')::date, id::text from public.messages where p_metric = 'messages'
    union all select (created_at at time zone 'utc')::date, id::text from public.user_reports where p_metric = 'reports'
    union all select (completed_at at time zone 'utc')::date, id::text from public.lesson_sessions
               where p_metric = 'lessons_completed' and status = 'completed' and completed_at is not null
    union all select (started_at at time zone 'utc')::date, id::text from public.lesson_sessions where p_metric = 'lesson_sessions'
    union all select (started_at at time zone 'utc')::date, user_id::text from public.lesson_sessions where p_metric = 'active_users'
    union all select (created_at at time zone 'utc')::date, sender_id::text from public.messages where p_metric = 'active_users'
  ),
  counted as (
    select day, case when p_metric = 'active_users' then count(distinct k) else count(*) end as value
      from events where day >= v_from group by day
  )
  select jsonb_agg(jsonb_build_object('day', to_char(d, 'YYYY-MM-DD'), 'value', coalesce(c.value, 0)) order by d)
    into v_items
    from generate_series(v_from, (now() at time zone 'utc')::date, interval '1 day') d
    left join counted c on c.day = d::date;
  return jsonb_build_object('ok', true, 'metric', p_metric, 'days', v_days, 'items', coalesce(v_items, '[]'::jsonb));
end $$;

create or replace function public.admin_analytics(p_days integer default 30) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_since timestamptz := now() - make_interval(days => public.admin_clamp(p_days, 30, 1, 365));
begin
  perform public.require_staff('admin');
  return jsonb_build_object(
    'ok', true,
    'report_categories', coalesce((select jsonb_agg(jsonb_build_object('key', c.key, 'label', c.label,
        'count', (select count(*) from public.user_reports r where r.reason = c.key and r.created_at >= v_since))
        order by c.sort_order) from public.report_categories c), '[]'::jsonb),
    'reports_by_status', coalesce((select jsonb_agg(jsonb_build_object('key', s.status, 'count', s.n) order by s.status)
        from (select status, count(*) as n from public.user_reports group by status) s), '[]'::jsonb),
    'quiz', (select jsonb_build_object(
        'attempts', count(*) filter (where s.status in ('completed', 'failed')),
        'passed', count(*) filter (where s.status = 'completed'),
        'failed', count(*) filter (where s.status = 'failed'),
        'pass_rate', case when count(*) filter (where s.status in ('completed', 'failed')) = 0 then 0
                          else round(100.0 * count(*) filter (where s.status = 'completed')
                                     / count(*) filter (where s.status in ('completed', 'failed')), 1) end)
        from public.lesson_sessions s join public.lessons l on l.id = s.lesson_id
       where l.lesson_type = 'quiz' and s.started_at >= v_since),
    'units', coalesce((select jsonb_agg(jsonb_build_object(
        'unit_id', u.id, 'title', u.title, 'is_published', u.is_published,
        'published_lessons', (select count(*) from public.lessons l where l.unit_id = u.id and l.is_published),
        'learners_started', (select count(distinct s.user_id) from public.lesson_sessions s join public.lessons l on l.id = s.lesson_id
                              where l.unit_id = u.id),
        'learners_finished', (select count(*) from (
            select p.user_id from public.user_progress p join public.lessons l on l.id = p.lesson_id
             where l.unit_id = u.id and l.is_published and p.status = 'completed'
             group by p.user_id
            having count(*) >= (select count(*) from public.lessons l2 where l2.unit_id = u.id and l2.is_published)) f))
        order by u.sort_order) from public.units u), '[]'::jsonb));
end $$;

-- ---------- Users ----------

create or replace function public.admin_list_users(p_search text default null, p_status text default 'all',
                                                   p_joined_days integer default null, p_limit integer default 30,
                                                   p_offset integer default 0) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  v_owner boolean := public.staff_role(auth.uid()) = 'owner';
  q text := nullif(lower(btrim(coalesce(p_search, ''))), '');
  v_total integer;
  v_items jsonb;
begin
  if left(q, 1) = '@' then q := nullif(substr(q, 2), ''); end if;
  with base as (
    select p.id, p.username, p.display_name, p.avatar_path, p.role, u.email, u.created_at, u.last_sign_in_at,
           public.account_status(p.id) as status,
           greatest(u.last_sign_in_at,
                    (select max(s.started_at) from public.lesson_sessions s where s.user_id = p.id),
                    (select max(m.created_at) from public.messages m where m.sender_id = p.id)) as last_activity
      from public.profiles p join auth.users u on u.id = p.id
     where (q is null or position(q in lower(coalesce(p.username, ''))) > 0
                      or position(q in lower(coalesce(p.display_name, ''))) > 0
                      or p.id::text like q || '%'
                      or (v_owner and position(q in lower(coalesce(u.email, ''))) > 0))
       and (p_joined_days is null or u.created_at >= now() - make_interval(days => p_joined_days))
  ),
  filtered as (
    select * from base
     where coalesce(p_status, 'all') = 'all' or status = p_status
        or (p_status = 'staff' and role in ('owner', 'admin'))
  )
  select (select count(*) from filtered),
         coalesce((select jsonb_agg(jsonb_build_object(
            'user_id', f.id, 'username', f.username, 'display_name', f.display_name, 'avatar_path', f.avatar_path,
            'role', f.role, 'status', f.status, 'email', case when v_owner then f.email end,
            'created_at', f.created_at, 'last_sign_in_at', f.last_sign_in_at, 'last_activity', f.last_activity,
            'violations', public.admin_violation_count(f.id),
            'reports_against', (select count(*) from public.user_reports r where r.reported_id = f.id))
            order by f.created_at desc)
          from (select * from filtered order by created_at desc
                limit public.admin_clamp(p_limit, 30, 1, 50) offset public.admin_clamp(p_offset, 0, 0, 100000)) f), '[]'::jsonb)
    into v_total, v_items;
  return jsonb_build_object('ok', true, 'total', v_total, 'items', v_items);
end $$;

create or replace function public.admin_get_user(p_user uuid) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  v_owner boolean := public.staff_role(auth.uid()) = 'owner';
  v_profile public.profiles;
  v_auth record;
  v_mod public.account_moderation;
begin
  select * into v_profile from public.profiles where id = p_user;
  if not found then return public.community_err('not_found'); end if;
  select u.email, u.created_at, u.last_sign_in_at, u.email_confirmed_at into v_auth from auth.users u where u.id = p_user;
  select * into v_mod from public.account_moderation where user_id = p_user;
  return jsonb_build_object(
    'ok', true,
    'user', jsonb_build_object(
      'user_id', v_profile.id, 'username', v_profile.username, 'display_name', v_profile.display_name,
      'avatar_path', v_profile.avatar_path, 'bio', v_profile.bio, 'role', v_profile.role, 'is_public', v_profile.is_public,
      'age_group', case when v_owner then v_profile.age_group end,
      'email', case when v_owner then v_auth.email end,
      'created_at', v_auth.created_at, 'last_sign_in_at', v_auth.last_sign_in_at, 'email_confirmed', v_auth.email_confirmed_at is not null,
      'status', public.account_status(p_user),
      'suspended_until', case when public.account_status(p_user) = 'suspended' then v_mod.suspended_until end,
      'status_reason', case when public.account_status(p_user) <> 'active' then v_mod.reason end,
      'last_activity', greatest(v_auth.last_sign_in_at,
                                (select max(s.started_at) from public.lesson_sessions s where s.user_id = p_user),
                                (select max(m.created_at) from public.messages m where m.sender_id = p_user))),
    'learning', jsonb_build_object(
      'lessons_completed', (select count(*) from public.user_progress where user_id = p_user and status = 'completed'),
      'sessions', (select count(*) from public.lesson_sessions where user_id = p_user),
      'sessions_completed', (select count(*) from public.lesson_sessions where user_id = p_user and status = 'completed'),
      'xp_total', (select coalesce(sum(amount), 0) from public.xp_transactions where user_id = p_user),
      'current_streak', (select current_streak from public.streaks where user_id = p_user),
      'longest_streak', (select longest_streak from public.streaks where user_id = p_user),
      'last_lesson_at', (select max(started_at) from public.lesson_sessions where user_id = p_user)),
    'community', jsonb_build_object(
      'friends', (select count(*) from public.friendships where user_low = p_user or user_high = p_user),
      'conversations', (select count(*) from public.conversations where user_low = p_user or user_high = p_user),
      'messages_sent', (select count(*) from public.messages where sender_id = p_user),
      'reports_submitted', (select count(*) from public.user_reports where reporter_id = p_user),
      'reports_against', (select count(*) from public.user_reports where reported_id = p_user),
      'blocked_by', (select count(*) from public.user_blocks where blocked_id = p_user)),
    'history', coalesce((select jsonb_agg(jsonb_build_object(
        'id', a.id, 'action', a.action, 'reason', a.reason, 'created_at', a.created_at, 'expires_at', a.expires_at,
        'actor', (select username from public.profiles where id = a.actor_id), 'report_id', a.report_id,
        'acknowledged_at', a.acknowledged_at) order by a.created_at desc)
        from (select * from public.moderation_actions where target_user_id = p_user order by created_at desc limit 50) a), '[]'::jsonb),
    'appeals', coalesce((select jsonb_agg(jsonb_build_object('id', ap.id, 'status', ap.status, 'message', ap.message,
        'created_at', ap.created_at, 'decision_note', ap.decision_note) order by ap.created_at desc)
        from public.appeals ap where ap.user_id = p_user), '[]'::jsonb));
end $$;

-- warn | suspend (p_duration_hours) | ban | reactivate. Owner and other staff accounts are protected.
create or replace function public.admin_moderate_user(p_user uuid, p_action text, p_reason text,
                                                      p_duration_hours integer default null, p_report_id uuid default null) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  v_role text := public.staff_role(auth.uid());
  v_reason text := btrim(coalesce(p_reason, ''));
  v_status text;
  v_prev jsonb;
  v_new jsonb;
  v_until timestamptz;
  v_action_id uuid;
  v_username text;
begin
  perform public.admin_rate_check();
  if char_length(v_reason) < 3 then return public.community_err('reason_required'); end if;
  if char_length(v_reason) > 1000 then return public.community_err('too_long'); end if;
  select username into v_username from public.profiles where id = p_user;
  if not found then return public.community_err('not_found'); end if;
  if p_user = v_me then return public.community_err('cannot_moderate_self'); end if;
  if public.staff_role(p_user) = 'owner' or (public.staff_role(p_user) is not null and v_role <> 'owner') then
    return public.community_err('protected_account');
  end if;

  v_status := public.account_status(p_user);
  select to_jsonb(m) into v_prev from public.account_moderation m where user_id = p_user;
  v_prev := coalesce(v_prev, '{}'::jsonb) || jsonb_build_object('effective_status', v_status);

  if p_action = 'warn' then
    v_new := jsonb_build_object('effective_status', v_status, 'warning', v_reason);
  elsif p_action = 'suspend' then
    if v_status = 'banned' then return public.community_err('already_banned'); end if;
    if p_duration_hours is null or p_duration_hours < 1 or p_duration_hours > 8760 then return public.community_err('invalid_duration'); end if;
    if v_role <> 'owner' and p_duration_hours > 720 then return public.community_err('owner_only'); end if;
    v_until := now() + make_interval(hours => p_duration_hours);
    insert into public.account_moderation (user_id, status, suspended_until, reason, updated_at, updated_by)
      values (p_user, 'suspended', v_until, v_reason, now(), v_me)
      on conflict (user_id) do update set status = 'suspended', suspended_until = v_until, reason = v_reason,
                                           updated_at = now(), updated_by = v_me;
    v_new := jsonb_build_object('effective_status', 'suspended', 'suspended_until', v_until);
  elsif p_action = 'ban' then
    if v_role <> 'owner' then return public.community_err('owner_only'); end if;
    if v_status = 'banned' then return public.community_err('already_banned'); end if;
    insert into public.account_moderation (user_id, status, suspended_until, reason, updated_at, updated_by)
      values (p_user, 'banned', null, v_reason, now(), v_me)
      on conflict (user_id) do update set status = 'banned', suspended_until = null, reason = v_reason,
                                           updated_at = now(), updated_by = v_me;
    v_new := jsonb_build_object('effective_status', 'banned');
  elsif p_action = 'reactivate' then
    if v_status = 'active' then return public.community_err('already_active'); end if;
    if v_status = 'banned' and v_role <> 'owner' then return public.community_err('owner_only'); end if;
    update public.account_moderation set status = 'active', suspended_until = null, reason = v_reason,
                                         updated_at = now(), updated_by = v_me
     where user_id = p_user;
    v_new := jsonb_build_object('effective_status', 'active');
  else
    return public.community_err('invalid_action');
  end if;

  insert into public.moderation_actions (target_user_id, target_username, actor_id, action, reason, report_id, expires_at,
                                         previous_state, new_state)
    values (p_user, v_username, v_me, p_action, v_reason, p_report_id, v_until, v_prev, v_new)
    returning id into v_action_id;

  if p_report_id is not null then
    update public.user_reports set status = 'actioned', reviewed_by = v_me, reviewed_at = now(), updated_at = now(),
                                   decision = coalesce(decision, p_action || ': ' || v_reason)
     where id = p_report_id and reported_id = p_user and status in ('open', 'under_review', 'reviewed');
  end if;

  perform public.admin_audit('user.' || p_action, 'user', p_user::text, v_reason, v_prev, v_new);
  return jsonb_build_object('ok', true, 'status', v_new->>'effective_status', 'action_id', v_action_id);
end $$;

-- ---------- Reports ----------

-- p_status: pending | under_review | resolved | dismissed | actioned | all.  p_kind: all | message | user.
create or replace function public.admin_list_reports(p_status text default 'pending', p_search text default null,
                                                     p_kind text default 'all', p_limit integer default 30,
                                                     p_offset integer default 0) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  q text := nullif(lower(btrim(coalesce(p_search, ''))), '');
  v_total integer;
  v_items jsonb;
begin
  if left(q, 1) = '@' then q := nullif(substr(q, 2), ''); end if;
  with filtered as (
    select r.* from public.user_reports r
     where (coalesce(p_status, 'all') = 'all'
            or (p_status = 'pending' and r.status = 'open')
            or (p_status = 'resolved' and r.status in ('resolved', 'reviewed'))
            or r.status = p_status)
       and (coalesce(p_kind, 'all') = 'all' or (p_kind = 'message') = (r.message_id is not null or r.message_snapshot is not null))
       and (q is null or position(q in lower(coalesce(r.reported_username, (select username from public.profiles where id = r.reported_id), ''))) > 0)
  )
  select (select count(*) from filtered),
         coalesce((select jsonb_agg(jsonb_build_object(
            'id', f.id, 'status', f.status, 'reason', f.reason,
            'reason_label', (select label from public.report_categories c where c.key = f.reason),
            'created_at', f.created_at, 'details', left(f.details, 140),
            'is_message', f.message_snapshot is not null,
            'message_preview', left(f.message_snapshot, 140),
            'reporter', public.admin_user_brief(f.reporter_id) || jsonb_build_object('username_at_report', f.reporter_username),
            'reported', public.admin_user_brief(f.reported_id) || jsonb_build_object('username_at_report', f.reported_username),
            'previous_violations', public.admin_violation_count(f.reported_id),
            'open_reports_against', (select count(*) from public.user_reports x where x.reported_id = f.reported_id and x.status in ('open', 'under_review')))
            order by (f.reason = 'safety' and f.status in ('open', 'under_review')) desc, f.created_at desc)
          from (select * from filtered
                 order by (reason = 'safety' and status in ('open', 'under_review')) desc, created_at desc
                 limit public.admin_clamp(p_limit, 30, 1, 50) offset public.admin_clamp(p_offset, 0, 0, 100000)) f), '[]'::jsonb)
    into v_total, v_items;
  return jsonb_build_object('ok', true, 'total', v_total, 'items', v_items);
end $$;

-- Full report: details, the exact reported message and any context the reporter chose to share, the
-- reported user's record, and the decisions taken. Opening evidence is itself audited.
create or replace function public.admin_get_report(p_report uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  r public.user_reports;
  v_msg public.messages;
begin
  select * into r from public.user_reports where id = p_report;
  if not found then return public.community_err('not_found'); end if;
  if r.message_id is not null then select * into v_msg from public.messages where id = r.message_id; end if;
  perform public.admin_audit('report.view', 'report', p_report::text, null, null, null);
  return jsonb_build_object(
    'ok', true,
    'report', jsonb_build_object(
      'id', r.id, 'status', r.status, 'reason', r.reason,
      'reason_label', (select label from public.report_categories c where c.key = r.reason),
      'details', r.details, 'created_at', r.created_at, 'updated_at', r.updated_at, 'reviewed_at', r.reviewed_at,
      'reviewed_by', (select username from public.profiles where id = r.reviewed_by),
      'decision', r.decision, 'moderator_notes', r.moderator_notes,
      'message_id', r.message_id, 'message_snapshot', r.message_snapshot, 'message_created_at', r.message_created_at,
      'conversation_id', r.conversation_id),
    'reporter', public.admin_user_brief(r.reporter_id) || jsonb_build_object('username_at_report', r.reporter_username),
    'reported', public.admin_user_brief(r.reported_id) || jsonb_build_object('username_at_report', r.reported_username,
        'previous_violations', public.admin_violation_count(r.reported_id),
        'reports_against', (select count(*) from public.user_reports x where x.reported_id = r.reported_id)),
    'message', jsonb_build_object('exists', v_msg.id is not null, 'hidden', v_msg.hidden_at is not null,
        'hidden_at', v_msg.hidden_at, 'hidden_reason', v_msg.hidden_reason),
    'evidence', coalesce((select jsonb_agg(jsonb_build_object(
        'position', e.position, 'sender_id', e.sender_id, 'sender_username', e.sender_username, 'body', e.body,
        'sent_at', e.sent_at, 'is_reported_message', e.is_reported_message) order by e.position)
        from public.report_evidence e where e.report_id = r.id), '[]'::jsonb),
    'history', coalesce((select jsonb_agg(jsonb_build_object(
        'action', a.action, 'reason', a.reason, 'created_at', a.created_at,
        'actor', (select username from public.profiles where id = a.actor_id)) order by a.created_at desc)
        from public.moderation_actions a where a.report_id = r.id or (r.message_id is not null and a.message_id = r.message_id)), '[]'::jsonb),
    'recent_actions_against_user', coalesce((select jsonb_agg(jsonb_build_object(
        'action', a.action, 'reason', a.reason, 'created_at', a.created_at) order by a.created_at desc)
        from (select * from public.moderation_actions where target_user_id = r.reported_id
                and action in ('warn', 'suspend', 'ban', 'hide_message') order by created_at desc limit 5) a), '[]'::jsonb));
end $$;

-- under_review | resolved | dismissed | actioned. Decided reports can only be reopened (under_review) by the owner.
create or replace function public.admin_update_report(p_report uuid, p_status text, p_note text default null) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  v_role text := public.staff_role(auth.uid());
  r public.user_reports;
  v_note text := nullif(btrim(coalesce(p_note, '')), '');
begin
  perform public.admin_rate_check();
  if p_status not in ('under_review', 'resolved', 'dismissed', 'actioned') then return public.community_err('invalid_status'); end if;
  if char_length(coalesce(v_note, '')) > 1000 then return public.community_err('too_long'); end if;
  select * into r from public.user_reports where id = p_report for update;
  if not found then return public.community_err('not_found'); end if;
  if r.status = p_status then return public.community_err('unchanged'); end if;
  if r.status in ('resolved', 'dismissed', 'actioned') and not (p_status = 'under_review' and v_role = 'owner') then
    return public.community_err('already_decided');
  end if;
  if p_status in ('resolved', 'dismissed', 'actioned') and v_note is null then return public.community_err('reason_required'); end if;

  update public.user_reports set
    status = p_status, updated_at = now(), reviewed_by = v_me, reviewed_at = now(),
    moderator_notes = coalesce(v_note, moderator_notes),
    decision = case when p_status in ('resolved', 'dismissed', 'actioned') then v_note else decision end
   where id = p_report;
  insert into public.moderation_actions (target_user_id, target_username, actor_id, action, reason, report_id, previous_state, new_state)
    values (r.reported_id, r.reported_username, v_me, 'report_status', coalesce(v_note, 'Status: ' || p_status), p_report,
            jsonb_build_object('status', r.status), jsonb_build_object('status', p_status));
  perform public.admin_audit('report.' || p_status, 'report', p_report::text, v_note,
                             jsonb_build_object('status', r.status), jsonb_build_object('status', p_status));
  return jsonb_build_object('ok', true, 'status', p_status);
end $$;

-- Saves an internal note without changing the status.
create or replace function public.admin_note_report(p_report uuid, p_note text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.require_staff('admin'); v_note text := nullif(btrim(coalesce(p_note, '')), ''); v_old text;
begin
  perform public.admin_rate_check();
  if v_note is null then return public.community_err('reason_required'); end if;
  if char_length(v_note) > 2000 then return public.community_err('too_long'); end if;
  select moderator_notes into v_old from public.user_reports where id = p_report for update;
  if not found then return public.community_err('not_found'); end if;
  update public.user_reports set moderator_notes = v_note, updated_at = now() where id = p_report;
  perform public.admin_audit('report.note', 'report', p_report::text, v_note,
                             jsonb_build_object('moderator_notes', v_old), jsonb_build_object('moderator_notes', v_note));
  return jsonb_build_object('ok', true);
end $$;

-- ---------- Reported messages (only messages that are the subject of a report) ----------

create or replace function public.admin_hide_message(p_report uuid, p_reason text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  v_reason text := btrim(coalesce(p_reason, ''));
  r public.user_reports;
  v_msg public.messages;
begin
  perform public.admin_rate_check();
  if char_length(v_reason) < 3 then return public.community_err('reason_required'); end if;
  if char_length(v_reason) > 500 then return public.community_err('too_long'); end if;
  select * into r from public.user_reports where id = p_report;
  if not found or r.message_id is null then return public.community_err('not_found'); end if;
  select * into v_msg from public.messages where id = r.message_id for update;
  if not found then return public.community_err('message_deleted'); end if;
  if v_msg.hidden_at is not null then return public.community_err('already_hidden'); end if;

  insert into public.message_moderation (message_id, original_body, hidden_by, reason) values (v_msg.id, v_msg.body, v_me, v_reason)
    on conflict (message_id) do update set original_body = excluded.original_body, hidden_by = excluded.hidden_by,
                                           hidden_at = now(), reason = excluded.reason;
  update public.messages set body = 'Message removed by a moderator', hidden_at = now(), hidden_reason = v_reason where id = v_msg.id;
  insert into public.moderation_actions (target_user_id, target_username, actor_id, action, reason, report_id, message_id)
    values (v_msg.sender_id, (select username from public.profiles where id = v_msg.sender_id), v_me, 'hide_message', v_reason, p_report, v_msg.id);
  perform public.admin_audit('message.hide', 'message', v_msg.id::text, v_reason,
                             jsonb_build_object('hidden', false), jsonb_build_object('hidden', true, 'report_id', p_report));
  return jsonb_build_object('ok', true, 'hidden', true);
end $$;

create or replace function public.admin_restore_message(p_report uuid, p_reason text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('owner');
  v_reason text := btrim(coalesce(p_reason, ''));
  r public.user_reports;
  v_saved public.message_moderation;
begin
  perform public.admin_rate_check();
  if char_length(v_reason) < 3 then return public.community_err('reason_required'); end if;
  select * into r from public.user_reports where id = p_report;
  if not found or r.message_id is null then return public.community_err('not_found'); end if;
  select * into v_saved from public.message_moderation where message_id = r.message_id;
  if not found then return public.community_err('not_hidden'); end if;
  update public.messages set body = v_saved.original_body, hidden_at = null, hidden_reason = null where id = r.message_id;
  update public.message_moderation set reason = reason || ' | restored: ' || v_reason where message_id = r.message_id;
  insert into public.moderation_actions (target_user_id, target_username, actor_id, action, reason, report_id, message_id)
    values (r.reported_id, r.reported_username, v_me, 'restore_message', v_reason, p_report, r.message_id);
  perform public.admin_audit('message.restore', 'message', r.message_id::text, v_reason,
                             jsonb_build_object('hidden', true), jsonb_build_object('hidden', false));
  return jsonb_build_object('ok', true, 'hidden', false);
end $$;

-- Conversation metadata only (never message text).
create or replace function public.admin_list_conversations(p_search text default null, p_reported_only boolean default false,
                                                           p_limit integer default 30, p_offset integer default 0) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('admin');
  q text := nullif(lower(btrim(coalesce(p_search, ''))), '');
  v_total integer;
  v_items jsonb;
begin
  if left(q, 1) = '@' then q := nullif(substr(q, 2), ''); end if;
  with filtered as (
    select c.*, (select count(*) from public.user_reports r where r.conversation_id = c.id) as reports
      from public.conversations c
     where (q is null or exists (select 1 from public.profiles p where p.id in (c.user_low, c.user_high)
                                   and position(q in lower(coalesce(p.username, ''))) > 0))
  )
  select (select count(*) from filtered where not coalesce(p_reported_only, false) or reports > 0),
         coalesce((select jsonb_agg(jsonb_build_object(
            'conversation_id', f.id, 'created_at', f.created_at, 'last_message_at', f.last_message_at,
            'participant_a', public.admin_user_brief(f.user_low), 'participant_b', public.admin_user_brief(f.user_high),
            'message_count', (select count(*) from public.messages m where m.conversation_id = f.id),
            'hidden_count', (select count(*) from public.messages m where m.conversation_id = f.id and m.hidden_at is not null),
            'report_count', f.reports) order by coalesce(f.last_message_at, f.created_at) desc)
          from (select * from filtered where not coalesce(p_reported_only, false) or reports > 0
                 order by coalesce(last_message_at, created_at) desc
                 limit public.admin_clamp(p_limit, 30, 1, 50) offset public.admin_clamp(p_offset, 0, 0, 100000)) f), '[]'::jsonb)
    into v_total, v_items;
  return jsonb_build_object('ok', true, 'total', v_total, 'items', v_items);
end $$;

-- ---------- Appeals (owner) ----------

create or replace function public.admin_list_appeals(p_status text default 'pending', p_limit integer default 30,
                                                     p_offset integer default 0) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.require_staff('admin'); v_total integer; v_items jsonb;
begin
  select count(*) into v_total from public.appeals where coalesce(p_status, 'all') = 'all' or status = p_status;
  select coalesce(jsonb_agg(jsonb_build_object(
      'id', a.id, 'status', a.status, 'message', a.message, 'created_at', a.created_at,
      'status_at_submission', a.status_at_submission, 'decision_note', a.decision_note, 'decided_at', a.decided_at,
      'user', public.admin_user_brief(a.user_id),
      'original_action', (select jsonb_build_object('action', m.action, 'reason', m.reason, 'created_at', m.created_at,
                                                    'expires_at', m.expires_at, 'actor', (select username from public.profiles where id = m.actor_id))
                            from public.moderation_actions m where m.id = a.moderation_action_id)) order by a.created_at), '[]'::jsonb)
    into v_items
    from (select * from public.appeals where coalesce(p_status, 'all') = 'all' or status = p_status
           order by created_at limit public.admin_clamp(p_limit, 30, 1, 50) offset public.admin_clamp(p_offset, 0, 0, 100000)) a;
  return jsonb_build_object('ok', true, 'total', v_total, 'items', v_items);
end $$;

create or replace function public.admin_decide_appeal(p_appeal uuid, p_accept boolean, p_note text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('owner');
  v_note text := btrim(coalesce(p_note, ''));
  a public.appeals;
  v_prev text;
begin
  perform public.admin_rate_check();
  if char_length(v_note) < 3 then return public.community_err('reason_required'); end if;
  if char_length(v_note) > 1000 then return public.community_err('too_long'); end if;
  select * into a from public.appeals where id = p_appeal for update;
  if not found then return public.community_err('not_found'); end if;
  if a.status <> 'pending' then return public.community_err('already_decided'); end if;
  v_prev := public.account_status(a.user_id);

  update public.appeals set status = case when p_accept then 'accepted' else 'rejected' end,
                            decided_by = v_me, decided_at = now(), decision_note = v_note
   where id = p_appeal;
  if p_accept then
    update public.account_moderation set status = 'active', suspended_until = null, reason = 'Appeal accepted: ' || v_note,
                                         updated_at = now(), updated_by = v_me
     where user_id = a.user_id;
  end if;
  insert into public.moderation_actions (target_user_id, target_username, actor_id, action, reason, previous_state, new_state)
    values (a.user_id, (select username from public.profiles where id = a.user_id), v_me,
            case when p_accept then 'appeal_accepted' else 'appeal_rejected' end, v_note,
            jsonb_build_object('effective_status', v_prev),
            jsonb_build_object('effective_status', public.account_status(a.user_id), 'appeal_id', p_appeal));
  perform public.admin_audit(case when p_accept then 'appeal.accept' else 'appeal.reject' end, 'appeal', p_appeal::text, v_note,
                             jsonb_build_object('status', 'pending', 'account', v_prev),
                             jsonb_build_object('status', case when p_accept then 'accepted' else 'rejected' end,
                                                'account', public.account_status(a.user_id)));
  return jsonb_build_object('ok', true, 'status', case when p_accept then 'accepted' else 'rejected' end);
end $$;

-- ---------- Audit log (owner) ----------

create or replace function public.admin_list_audit(p_action text default null, p_search text default null,
                                                   p_limit integer default 50, p_offset integer default 0) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('owner');
  q text := nullif(lower(btrim(coalesce(p_search, ''))), '');
  v_total integer;
  v_items jsonb;
begin
  with filtered as (
    select l.* from public.admin_audit_log l
     where (nullif(p_action, '') is null or l.action like p_action || '%')
       and (q is null or position(q in lower(coalesce(l.target_id, ''))) > 0 or position(q in lower(coalesce(l.reason, ''))) > 0
            or position(q in lower(l.action)) > 0)
  )
  select (select count(*) from filtered),
         coalesce((select jsonb_agg(jsonb_build_object(
            'id', f.id, 'created_at', f.created_at, 'actor_id', f.actor_id, 'actor_role', f.actor_role,
            'actor', (select username from public.profiles where id = f.actor_id),
            'action', f.action, 'target_type', f.target_type, 'target_id', f.target_id,
            'target_label', case when f.target_type = 'user' then (select username from public.profiles where id::text = f.target_id) end,
            'reason', f.reason, 'previous_state', f.previous_state, 'new_state', f.new_state) order by f.id desc)
          from (select * from filtered order by id desc
                limit public.admin_clamp(p_limit, 50, 1, 100) offset public.admin_clamp(p_offset, 0, 0, 100000)) f), '[]'::jsonb)
    into v_total, v_items;
  return jsonb_build_object('ok', true, 'total', v_total, 'items', v_items);
end $$;

-- ---------- Learning content (view: staff; publish / unpublish: owner). Nothing is ever deleted. ----------

create or replace function public.admin_list_content() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
begin
  perform public.require_staff('admin');
  return jsonb_build_object('ok', true, 'units', coalesce((select jsonb_agg(jsonb_build_object(
      'unit_id', u.id, 'title', u.title, 'sort_order', u.sort_order, 'is_published', u.is_published,
      'lessons', coalesce((select jsonb_agg(jsonb_build_object(
          'lesson_id', l.id, 'title', l.title, 'lesson_type', l.lesson_type, 'sort_order', l.sort_order,
          'is_published', l.is_published, 'xp_reward', l.xp_reward, 'passing_score', l.passing_score,
          'exercise_count', (select count(*) from public.exercises e where e.lesson_id = l.id),
          'learners_completed', (select count(*) from public.user_progress p where p.lesson_id = l.id and p.status = 'completed'),
          'sessions', (select count(*) from public.lesson_sessions s where s.lesson_id = l.id),
          'sessions_completed', (select count(*) from public.lesson_sessions s where s.lesson_id = l.id and s.status = 'completed'),
          'sessions_failed', (select count(*) from public.lesson_sessions s where s.lesson_id = l.id and s.status = 'failed'))
          order by l.sort_order) from public.lessons l where l.unit_id = u.id), '[]'::jsonb))
      order by u.sort_order) from public.units u), '[]'::jsonb));
end $$;

create or replace function public.admin_set_published(p_kind text, p_id uuid, p_published boolean, p_reason text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('owner');
  v_reason text := btrim(coalesce(p_reason, ''));
  v_old boolean;
begin
  perform public.admin_rate_check();
  if char_length(v_reason) < 3 then return public.community_err('reason_required'); end if;
  if p_published is null then return public.community_err('invalid_status'); end if;
  if p_kind = 'lesson' then
    select is_published into v_old from public.lessons where id = p_id for update;
    if not found then return public.community_err('not_found'); end if;
    if v_old = p_published then return public.community_err('unchanged'); end if;
    update public.lessons set is_published = p_published where id = p_id;
  elsif p_kind = 'unit' then
    select is_published into v_old from public.units where id = p_id for update;
    if not found then return public.community_err('not_found'); end if;
    if v_old = p_published then return public.community_err('unchanged'); end if;
    update public.units set is_published = p_published where id = p_id;
  else
    return public.community_err('invalid_kind');
  end if;
  perform public.admin_audit(p_kind || case when p_published then '.publish' else '.unpublish' end, p_kind, p_id::text, v_reason,
                             jsonb_build_object('is_published', v_old), jsonb_build_object('is_published', p_published));
  return jsonb_build_object('ok', true, 'is_published', p_published);
end $$;

-- ---------- Settings: report categories (owner edits), roles, limits ----------

create or replace function public.admin_list_report_categories() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
begin
  perform public.require_staff('admin');
  return jsonb_build_object('ok', true, 'items', coalesce((select jsonb_agg(jsonb_build_object(
      'key', c.key, 'label', c.label, 'description', c.description, 'is_active', c.is_active, 'sort_order', c.sort_order,
      'report_count', (select count(*) from public.user_reports r where r.reason = c.key)) order by c.sort_order, c.key)
      from public.report_categories c), '[]'::jsonb));
end $$;

-- Creates or edits a category. Categories are never deleted (old reports keep pointing at them);
-- at least one category must stay active.
create or replace function public.admin_save_report_category(p_key text, p_label text, p_description text,
                                                             p_active boolean, p_sort_order integer default null) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('owner');
  v_key text := lower(btrim(coalesce(p_key, '')));
  v_label text := btrim(coalesce(p_label, ''));
  v_old jsonb;
begin
  perform public.admin_rate_check();
  if v_key !~ '^[a-z][a-z_]{1,29}$' then return public.community_err('invalid_key'); end if;
  if char_length(v_label) < 2 or char_length(v_label) > 40 then return public.community_err('invalid_label'); end if;
  if char_length(coalesce(p_description, '')) > 200 then return public.community_err('too_long'); end if;
  select to_jsonb(c) into v_old from public.report_categories c where key = v_key;
  if not coalesce(p_active, true)
     and not exists (select 1 from public.report_categories where is_active and key <> v_key) then
    return public.community_err('last_active_category');
  end if;
  insert into public.report_categories (key, label, description, is_active, sort_order)
    values (v_key, v_label, nullif(btrim(coalesce(p_description, '')), ''), coalesce(p_active, true),
            coalesce(p_sort_order, (select coalesce(max(sort_order), 0) + 1 from public.report_categories)))
    on conflict (key) do update set label = excluded.label, description = excluded.description,
                                    is_active = excluded.is_active,
                                    sort_order = coalesce(p_sort_order, public.report_categories.sort_order);
  perform public.admin_audit(case when v_old is null then 'category.create' else 'category.update' end, 'report_category', v_key,
                             null, v_old, (select to_jsonb(c) from public.report_categories c where key = v_key));
  return jsonb_build_object('ok', true);
end $$;

create or replace function public.admin_settings() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.require_staff('admin'); v_owner uuid;
begin
  select id into v_owner from public.profiles where role = 'owner';
  return jsonb_build_object(
    'ok', true,
    'my_role', public.staff_role(v_me),
    'owner', jsonb_build_object('user_id', v_owner, 'username', (select username from public.profiles where id = v_owner),
                                'email', case when v_me = v_owner then (select email from auth.users where id = v_owner) end,
                                'created_at', (select created_at from auth.users where id = v_owner)),
    'roles', jsonb_build_array(
      jsonb_build_object('role', 'owner', 'count', (select count(*) from public.profiles where role = 'owner'),
        'description', 'Full control: users, bans, deletion, appeals, content publishing, categories and the audit log.'),
      jsonb_build_object('role', 'admin', 'count', (select count(*) from public.profiles where role = 'admin'),
        'description', 'Reserved for delegation: view users and analytics, review reports, warn, suspend up to 30 days, remove reported messages.'),
      jsonb_build_object('role', 'learner', 'count', (select count(*) from public.profiles where role = 'learner'),
        'description', 'Regular app user. Roles can only be changed by the project owner directly in the database.')),
    'restrictions', jsonb_build_object(
      'suspended', (select count(*) from public.account_moderation where status = 'suspended' and suspended_until > now()),
      'banned', (select count(*) from public.account_moderation where status = 'banned'),
      'pending_appeals', (select count(*) from public.appeals where status = 'pending')),
    'limits', jsonb_build_array(
      'Friend requests: 20 per hour, 50 pending, 24 h after a decline',
      'Messages: 30 per minute, 1000 per day, 1-1000 characters, friends only',
      'Reports: 10 per day per user; up to 5 earlier messages may be shared as context',
      'Appeals: one pending at a time, 3 per 30 days',
      'Staff actions: 60 per minute; every action is written to the audit log'),
    'rules', jsonb_build_array(
      'Be kind: no bullying, threats, hate or harassment.',
      'Keep it appropriate for learners aged 13 and older.',
      'No spam, scams or advertising.',
      'Don''t pretend to be someone else or the Sawtak Beidak team.',
      'Never share personal details such as addresses or phone numbers.',
      'Safety reports are reviewed first; serious or repeated violations lead to suspension or a ban.'));
end $$;

revoke execute on function public.admin_whoami(), public.admin_overview(integer), public.admin_timeseries(text, integer),
  public.admin_analytics(integer), public.admin_list_users(text, text, integer, integer, integer), public.admin_get_user(uuid),
  public.admin_moderate_user(uuid, text, text, integer, uuid),
  public.admin_list_reports(text, text, text, integer, integer), public.admin_get_report(uuid),
  public.admin_update_report(uuid, text, text), public.admin_note_report(uuid, text),
  public.admin_hide_message(uuid, text), public.admin_restore_message(uuid, text),
  public.admin_list_conversations(text, boolean, integer, integer),
  public.admin_list_appeals(text, integer, integer), public.admin_decide_appeal(uuid, boolean, text),
  public.admin_list_audit(text, text, integer, integer), public.admin_list_content(),
  public.admin_set_published(text, uuid, boolean, text), public.admin_list_report_categories(),
  public.admin_save_report_category(text, text, text, boolean, integer), public.admin_settings()
  from public, anon;
grant execute on function public.admin_whoami(), public.admin_overview(integer), public.admin_timeseries(text, integer),
  public.admin_analytics(integer), public.admin_list_users(text, text, integer, integer, integer), public.admin_get_user(uuid),
  public.admin_moderate_user(uuid, text, text, integer, uuid),
  public.admin_list_reports(text, text, text, integer, integer), public.admin_get_report(uuid),
  public.admin_update_report(uuid, text, text), public.admin_note_report(uuid, text),
  public.admin_hide_message(uuid, text), public.admin_restore_message(uuid, text),
  public.admin_list_conversations(text, boolean, integer, integer),
  public.admin_list_appeals(text, integer, integer), public.admin_decide_appeal(uuid, boolean, text),
  public.admin_list_audit(text, text, integer, integer), public.admin_list_content(),
  public.admin_set_published(text, uuid, boolean, text), public.admin_list_report_categories(),
  public.admin_save_report_category(text, text, text, boolean, integer), public.admin_settings()
  to authenticated;
