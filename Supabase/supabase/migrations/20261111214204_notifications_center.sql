-- Notification center (extends the existing, empty public.notifications table).
--   * Every notification is created on the SERVER by public.notify(): from triggers (friend request / accepted,
--     new message / reply, reaction, achievement) or lazily when the app asks (learning reminder; weekly results
--     are added by the leaderboard migration). The app can only read its own rows and mark them read.
--   * Deduplication: unique (user_id, dedupe_key). The key is derived from the event (request id, message's
--     conversation, reaction, badge code, date), so retried requests never create a second notification.
--     Messages collapse into one notification per conversation, refreshed (unread again) by each new message.
--   * Preferences: user_settings.notify_* per category + the existing notifications_enabled master switch.
--   * Blocks: nothing is created from / shown about an actor that either user blocked.
-- Existing rows / columns are unchanged.

alter table public.notifications
  add column if not exists category text not null default 'system',
  add column if not exists actor_id uuid references public.profiles(id) on delete set null,
  add column if not exists dedupe_key text not null default gen_random_uuid()::text;
create unique index if not exists notifications_dedupe on public.notifications (user_id, dedupe_key);
create index if not exists notifications_user_unread on public.notifications (user_id) where read_at is null;

alter table public.notifications drop constraint if exists notifications_type_check;
alter table public.notifications add constraint notifications_type_check check (type = any (array[
  'lesson_unlocked', 'badge_earned', 'streak_reminder', 'daily_challenge', 'announcement',
  'achievement_unlocked', 'bonus_xp', 'friend_request', 'friend_accepted', 'new_message', 'message_reply',
  'message_reaction', 'weekly_results', 'learning_reminder']));

alter table public.user_settings
  add column if not exists notify_achievements boolean not null default true,
  add column if not exists notify_friends boolean not null default true,
  add column if not exists notify_messages boolean not null default true,
  add column if not exists notify_reactions boolean not null default true,
  add column if not exists notify_leaderboard boolean not null default true,
  add column if not exists notify_reminders boolean not null default true;

create or replace function public.notification_category(p_type text) returns text
language sql immutable set search_path = '' as $$
  select case
    when p_type in ('achievement_unlocked', 'bonus_xp', 'badge_earned') then 'achievements'
    when p_type in ('friend_request', 'friend_accepted') then 'friends'
    when p_type in ('new_message', 'message_reply') then 'messages'
    when p_type = 'message_reaction' then 'reactions'
    when p_type = 'weekly_results' then 'leaderboard'
    when p_type in ('learning_reminder', 'streak_reminder', 'daily_challenge') then 'reminders'
    else 'system' end;
$$;

-- Internal: creates (or, with p_refresh, re-surfaces) one notification. Returns its id, or null when skipped
-- (preference off, blocked actor, own action).
create or replace function public.notify(p_user uuid, p_type text, p_title text, p_body text, p_data jsonb,
                                         p_dedupe text, p_actor uuid default null, p_refresh boolean default false)
returns uuid
language plpgsql security definer set search_path = '' as $$
declare
  v_category text := public.notification_category(p_type);
  v_s public.user_settings;
  v_id uuid;
begin
  if p_user is null or p_user = p_actor then return null; end if;
  if p_actor is not null and public.community_blocked(p_user, p_actor) then return null; end if;
  select * into v_s from public.user_settings where user_id = p_user;
  if found and v_category <> 'system' and (not v_s.notifications_enabled or not case v_category
       when 'achievements' then v_s.notify_achievements
       when 'friends' then v_s.notify_friends
       when 'messages' then v_s.notify_messages
       when 'reactions' then v_s.notify_reactions
       when 'leaderboard' then v_s.notify_leaderboard
       when 'reminders' then v_s.notify_reminders
       else true end) then
    return null;
  end if;

  insert into public.notifications as n (user_id, type, category, title, body, data, actor_id, dedupe_key)
  values (p_user, p_type, v_category, left(p_title, 120), left(p_body, 300), coalesce(p_data, '{}'::jsonb), p_actor,
          coalesce(p_dedupe, gen_random_uuid()::text))
  on conflict (user_id, dedupe_key) do update
     set type = excluded.type, title = excluded.title, body = excluded.body, data = excluded.data,
         actor_id = excluded.actor_id, created_at = now(), read_at = null
   where p_refresh
  returning id into v_id;
  return v_id;
end $$;
revoke execute on function public.notify(uuid, text, text, text, jsonb, text, uuid, boolean) from public, anon, authenticated;

create or replace function public.notification_name(p_user uuid) returns text
language sql stable security definer set search_path = '' as $$
  select coalesce(nullif(btrim(p.display_name), ''), '@' || p.username) from public.profiles p where p.id = p_user;
$$;
revoke execute on function public.notification_name(uuid) from public, anon, authenticated;

-- ---------- Event triggers ----------

create or replace function public.friend_requests_notify() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if tg_op = 'INSERT' and new.status = 'pending' then
    perform public.notify(new.receiver_id, 'friend_request', public.notification_name(new.sender_id),
      'sent you a friend request', jsonb_build_object('screen', 'community', 'tab', 'requests', 'user_id', new.sender_id,
      'request_id', new.id), 'friend_request:' || new.id, new.sender_id);
  elsif tg_op = 'UPDATE' and old.status = 'pending' and new.status = 'accepted' then
    perform public.notify(new.sender_id, 'friend_accepted', public.notification_name(new.receiver_id),
      'accepted your friend request', jsonb_build_object('screen', 'community', 'tab', 'friends', 'user_id', new.receiver_id),
      'friend_accepted:' || new.id, new.receiver_id);
  end if;
  return null;
end $$;
revoke execute on function public.friend_requests_notify() from public, anon, authenticated;
drop trigger if exists friend_requests_notify on public.friend_requests;
create trigger friend_requests_notify after insert or update of status on public.friend_requests
  for each row execute function public.friend_requests_notify();

create or replace function public.messages_notify() returns trigger
language plpgsql security definer set search_path = '' as $$
declare
  v_conv public.conversations;
  v_to uuid;
  v_reply boolean;
begin
  select * into v_conv from public.conversations where id = new.conversation_id;
  v_to := case when v_conv.user_low = new.sender_id then v_conv.user_high else v_conv.user_low end;
  v_reply := new.reply_preview is not null and (new.reply_preview->>'sender_id')::uuid = v_to;
  perform public.notify(v_to, case when v_reply then 'message_reply' else 'new_message' end,
    public.notification_name(new.sender_id),
    case when v_reply then 'Replied: ' else '' end || left(new.body, 120),
    jsonb_build_object('screen', 'chat', 'conversation_id', new.conversation_id, 'user_id', new.sender_id, 'message_id', new.id),
    'conversation:' || new.conversation_id, new.sender_id, true);
  return null;
end $$;
revoke execute on function public.messages_notify() from public, anon, authenticated;
drop trigger if exists messages_notify on public.messages;
create trigger messages_notify after insert on public.messages for each row execute function public.messages_notify();

-- A message deleted for everyone / removed by a moderator: its text leaves the notification too.
create or replace function public.messages_notification_cleanup() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if (old.deleted_at is null and new.deleted_at is not null) or (old.hidden_at is null and new.hidden_at is not null) then
    update public.notifications set body = 'This message was deleted'
     where category = 'messages' and data->>'message_id' = new.id::text;
  end if;
  return null;
end $$;
revoke execute on function public.messages_notification_cleanup() from public, anon, authenticated;
drop trigger if exists messages_notification_cleanup on public.messages;
create trigger messages_notification_cleanup after update of deleted_at, hidden_at on public.messages
  for each row execute function public.messages_notification_cleanup();

-- Reading the conversation reads its notification.
create or replace function public.participants_read_notifications() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if new.last_read_at is distinct from old.last_read_at then
    update public.notifications set read_at = now()
     where user_id = new.user_id and dedupe_key = 'conversation:' || new.conversation_id and read_at is null
       and created_at <= new.last_read_at + interval '2 seconds';
  end if;
  return null;
end $$;
revoke execute on function public.participants_read_notifications() from public, anon, authenticated;
drop trigger if exists participants_read_notifications on public.conversation_participants;
create trigger participants_read_notifications after update of last_read_at on public.conversation_participants
  for each row execute function public.participants_read_notifications();

create or replace function public.message_reactions_notify() returns trigger
language plpgsql security definer set search_path = '' as $$
declare v_msg public.messages;
begin
  if not new.active then return null; end if;
  select * into v_msg from public.messages where id = new.message_id;
  perform public.notify(v_msg.sender_id, 'message_reaction', public.notification_name(new.user_id),
    'reacted ' || case new.reaction when 'like' then '👍' when 'love' then '❤' when 'laugh' then '😂'
                   when 'wow' then '😮' when 'sad' then '😢' else '👏' end || ' to: ' || left(v_msg.body, 80),
    jsonb_build_object('screen', 'chat', 'conversation_id', v_msg.conversation_id, 'user_id', new.user_id,
                       'message_id', v_msg.id, 'reaction', new.reaction),
    'reaction:' || new.message_id || ':' || new.user_id || ':' || new.reaction, new.user_id);
  return null;
end $$;
revoke execute on function public.message_reactions_notify() from public, anon, authenticated;
drop trigger if exists message_reactions_notify on public.message_reactions;
create trigger message_reactions_notify after insert or update of active on public.message_reactions
  for each row execute function public.message_reactions_notify();

create or replace function public.user_badges_notify() returns trigger
language plpgsql security definer set search_path = '' as $$
declare v_b public.badges;
begin
  select * into v_b from public.badges where id = new.badge_id;
  perform public.notify(new.user_id, 'achievement_unlocked', 'Achievement unlocked: ' || v_b.title,
    coalesce(v_b.description, '') || case when v_b.xp_reward > 0 then ' +' || v_b.xp_reward || ' bonus XP' else '' end,
    jsonb_build_object('screen', 'achievements', 'code', v_b.code, 'xp', v_b.xp_reward, 'icon', v_b.icon_path),
    'achievement:' || v_b.code);
  return null;
end $$;
revoke execute on function public.user_badges_notify() from public, anon, authenticated;
drop trigger if exists user_badges_notify on public.user_badges;
create trigger user_badges_notify after insert on public.user_badges for each row execute function public.user_badges_notify();

-- ---------- Lazily generated (no scheduler needed): learning reminder ----------
-- Redefined by the leaderboard migration to add weekly results.
create or replace function public.notifications_generate(p_user uuid) returns void
language plpgsql security definer set search_path = '' as $$
declare
  v_tz text;
  v_local timestamp;
  v_last date;
  v_streak integer;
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
end $$;
revoke execute on function public.notifications_generate(uuid) from public, anon, authenticated;

-- ---------- RPCs for the app ----------

create or replace function public.get_notifications(p_before timestamptz default null, p_before_id uuid default null,
                                                    p_limit integer default 30) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_limit integer := least(greatest(coalesce(p_limit, 30), 1), 100);
  v_rows jsonb;
  v_count integer;
begin
  if p_before is null then perform public.notifications_generate(v_me); end if;
  select coalesce(jsonb_agg(x.j order by x.created_at desc, x.id desc), '[]'::jsonb), count(*) into v_rows, v_count
    from (select n.id, n.created_at, jsonb_build_object(
                   'id', n.id, 'type', n.type, 'category', n.category, 'title', n.title, 'body', n.body, 'data', n.data,
                   'read', n.read_at is not null, 'created_at', n.created_at,
                   'actor', case when a.id is null then null else jsonb_build_object('user_id', a.id, 'username', a.username,
                                 'display_name', a.display_name, 'avatar_path', a.avatar_path) end) as j
            from public.notifications n
            left join public.profiles a on a.id = n.actor_id
           where n.user_id = v_me
             and (n.actor_id is null or not public.community_blocked(v_me, n.actor_id))
             and (p_before is null or n.created_at < p_before or (n.created_at = p_before and p_before_id is not null and n.id < p_before_id))
           order by n.created_at desc, n.id desc
           limit v_limit + 1) x;
  if v_count > v_limit then v_rows := v_rows - v_limit; end if;
  return jsonb_build_object('ok', true, 'items', v_rows, 'has_more', v_count > v_limit,
    'unread', (select count(*) from public.notifications n where n.user_id = v_me and n.read_at is null
                 and (n.actor_id is null or not public.community_blocked(v_me, n.actor_id))));
end $$;

create or replace function public.get_notification_summary() returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  perform public.notifications_generate(v_me);
  return jsonb_build_object('ok', true,
    'unread', (select count(*) from public.notifications n where n.user_id = v_me and n.read_at is null
                 and (n.actor_id is null or not public.community_blocked(v_me, n.actor_id))));
end $$;

create or replace function public.mark_notifications_read(p_ids uuid[]) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  update public.notifications set read_at = now() where user_id = v_me and read_at is null and id = any (coalesce(p_ids, '{}'));
  return jsonb_build_object('ok', true);
end $$;

create or replace function public.mark_all_notifications_read() returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  update public.notifications set read_at = now() where user_id = v_me and read_at is null;
  return jsonb_build_object('ok', true);
end $$;

create or replace function public.get_notification_preferences() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v public.user_settings;
begin
  select * into v from public.user_settings where user_id = v_me;
  return jsonb_build_object('ok', true,
    'enabled', coalesce(v.notifications_enabled, true), 'achievements', coalesce(v.notify_achievements, true),
    'friends', coalesce(v.notify_friends, true), 'messages', coalesce(v.notify_messages, true),
    'reactions', coalesce(v.notify_reactions, true), 'leaderboard', coalesce(v.notify_leaderboard, true),
    'reminders', coalesce(v.notify_reminders, true));
end $$;

-- p_prefs: any of enabled / achievements / friends / messages / reactions / leaderboard / reminders (booleans).
create or replace function public.set_notification_preferences(p_prefs jsonb) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_prefs is null or jsonb_typeof(p_prefs) <> 'object'
     or exists (select 1 from jsonb_each(p_prefs) e where e.key not in ('enabled', 'achievements', 'friends', 'messages', 'reactions', 'leaderboard', 'reminders')
                   or jsonb_typeof(e.value) <> 'boolean') then
    return public.community_err('invalid');
  end if;
  insert into public.user_settings (user_id) values (v_me) on conflict (user_id) do nothing;
  update public.user_settings set
    notifications_enabled = coalesce((p_prefs->>'enabled')::boolean, notifications_enabled),
    notify_achievements = coalesce((p_prefs->>'achievements')::boolean, notify_achievements),
    notify_friends = coalesce((p_prefs->>'friends')::boolean, notify_friends),
    notify_messages = coalesce((p_prefs->>'messages')::boolean, notify_messages),
    notify_reactions = coalesce((p_prefs->>'reactions')::boolean, notify_reactions),
    notify_leaderboard = coalesce((p_prefs->>'leaderboard')::boolean, notify_leaderboard),
    notify_reminders = coalesce((p_prefs->>'reminders')::boolean, notify_reminders),
    updated_at = now()
   where user_id = v_me;
  return public.get_notification_preferences();
end $$;

revoke execute on function public.get_notifications(timestamptz, uuid, integer), public.get_notification_summary(),
  public.mark_notifications_read(uuid[]), public.mark_all_notifications_read(), public.get_notification_preferences(),
  public.set_notification_preferences(jsonb) from public, anon;
grant execute on function public.get_notifications(timestamptz, uuid, integer), public.get_notification_summary(),
  public.mark_notifications_read(uuid[]), public.mark_all_notifications_read(), public.get_notification_preferences(),
  public.set_notification_preferences(jsonb) to authenticated;

-- Live updates: the app subscribes to its own rows (RLS notifications_read_self).
do $$
begin
  if not exists (select 1 from pg_publication_tables where pubname = 'supabase_realtime' and schemaname = 'public' and tablename = 'notifications') then
    alter publication supabase_realtime add table public.notifications;
  end if;
end $$;
