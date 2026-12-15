-- Android push notifications (FCM) on top of the existing notification center.
--   * public.notifications stays the only history. A trigger queues one push per active device of the recipient
--     in public.push_outbox; it never blocks or rolls back the action that created the notification.
--   * The push-dispatch Edge Function claims jobs with the service role, sends them through FCM HTTP v1 and reports
--     the outcome. Clients have no access to device tokens, the outbox or the dispatcher functions.
--   * Text is rendered per device language from public.push_texts (private chat text is never put in a push).

create extension if not exists pg_net with schema extensions;
create extension if not exists pg_cron with schema pg_catalog;

alter table public.user_settings add column if not exists push_enabled boolean not null default true;

create table if not exists public.push_devices (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references auth.users(id) on delete cascade,
  installation_id text not null,
  fcm_token text,
  platform text not null check (platform in ('android', 'ios')),
  locale text not null default 'en' check (locale in ('ar', 'en')),
  app_version text check (app_version is null or length(app_version) <= 32),
  active boolean not null default true,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  last_seen_at timestamptz not null default now(),
  deactivated_at timestamptz,
  deactivated_reason text,
  constraint push_devices_installation_format check (installation_id ~ '^[A-Za-z0-9-]{16,64}$'),
  constraint push_devices_token_format check (fcm_token is null or (length(fcm_token) between 20 and 4096 and fcm_token ~ '^[A-Za-z0-9:_.-]+$')),
  constraint push_devices_active_has_token check (not active or fcm_token is not null)
);
create unique index if not exists push_devices_installation on public.push_devices (installation_id);
create unique index if not exists push_devices_token on public.push_devices (fcm_token);
create index if not exists push_devices_user_active on public.push_devices (user_id) where active;
alter table public.push_devices enable row level security;
revoke all on public.push_devices from public, anon, authenticated;

create table if not exists public.push_outbox (
  id bigint generated always as identity primary key,
  notification_id uuid not null references public.notifications(id) on delete cascade,
  device_id uuid not null references public.push_devices(id) on delete cascade,
  event_at timestamptz not null,
  status text not null default 'pending' check (status in ('pending', 'sending', 'sent', 'failed', 'skipped')),
  attempts smallint not null default 0,
  next_attempt_at timestamptz not null default now(),
  locked_until timestamptz,
  last_error text,
  created_at timestamptz not null default now(),
  finished_at timestamptz,
  constraint push_outbox_event unique (notification_id, device_id, event_at)
);
create index if not exists push_outbox_due on public.push_outbox (next_attempt_at) where status = 'pending';
create index if not exists push_outbox_sending on public.push_outbox (locked_until) where status = 'sending';
create index if not exists push_outbox_device on public.push_outbox (device_id);
alter table public.push_outbox enable row level security;
revoke all on public.push_outbox from public, anon, authenticated;

create table if not exists public.push_texts (
  key text not null,
  locale text not null check (locale in ('ar', 'en')),
  text text not null,
  primary key (key, locale)
);
alter table public.push_texts enable row level security;
revoke all on public.push_texts from public, anon, authenticated;

insert into public.push_texts (key, locale, text) values
  ('friend_request.title', 'en', 'New Friend Request'),
  ('friend_request.body', 'en', '{name} sent you a friend request.'),
  ('friend_request.title', 'ar', 'طلب صداقة جديد'),
  ('friend_request.body', 'ar', 'لديك طلب صداقة جديد من {name}.'),
  ('friend_accepted.title', 'en', 'Friend Request Accepted'),
  ('friend_accepted.body', 'en', '{name} accepted your friend request.'),
  ('friend_accepted.title', 'ar', 'تم قبول طلب الصداقة'),
  ('friend_accepted.body', 'ar', 'تمت الموافقة على طلب صداقتك مع {name}.'),
  ('new_message.title', 'en', 'New Message'),
  ('new_message.body', 'en', '{name} sent you a message.'),
  ('new_message.title', 'ar', 'رسالة جديدة'),
  ('new_message.body', 'ar', 'لديك رسالة جديدة من {name}.'),
  ('message_reply.title', 'en', 'New Reply'),
  ('message_reply.body', 'en', '{name} replied to your message.'),
  ('message_reply.title', 'ar', 'رد جديد'),
  ('message_reply.body', 'ar', 'لديك رد جديد من {name}.'),
  ('message_reaction.title', 'en', 'New Reaction'),
  ('message_reaction.body', 'en', '{name} reacted to your message.'),
  ('message_reaction.title', 'ar', 'تفاعل جديد'),
  ('message_reaction.body', 'ar', 'تفاعل جديد من {name} على رسالتك.'),
  ('achievement_unlocked.title', 'en', 'Achievement Unlocked'),
  ('achievement_unlocked.body', 'en', 'You earned "{badge}".'),
  ('achievement_unlocked.title', 'ar', 'إنجاز جديد'),
  ('achievement_unlocked.body', 'ar', 'حصلت على إنجاز «{badge}».'),
  ('learning_reminder.title', 'en', 'Time to Practice'),
  ('learning_reminder.streak_title', 'en', 'Keep your {streak}-day streak!'),
  ('learning_reminder.body', 'en', 'A few minutes of signing today keeps your progress going.'),
  ('learning_reminder.title', 'ar', 'حان وقت التدريب'),
  ('learning_reminder.streak_title', 'ar', 'حافظ على سلسلتك: {streak} يوم متتالي!'),
  ('learning_reminder.body', 'ar', 'دقائق قليلة من الإشارات اليوم تحافظ على تقدّمك.'),
  ('weekly_results.title', 'en', 'Weekly Results'),
  ('weekly_results.body', 'en', 'Last week you finished #{rank} with {xp} XP.'),
  ('weekly_results.title', 'ar', 'النتائج الأسبوعية'),
  ('weekly_results.body', 'ar', 'حللت في المركز {rank} الأسبوع الماضي برصيد {xp} نقطة خبرة.'),
  ('someone', 'en', 'Someone'),
  ('someone', 'ar', 'أحد المتعلّمين'),
  ('badge.alphabet_master', 'ar', 'خبير الأبجدية'),
  ('badge.camera_beginner', 'ar', 'مبتدئ الكاميرا'),
  ('badge.century_club', 'ar', 'نادي المئة'),
  ('badge.dedicated_learner', 'ar', 'متعلّم مثابر'),
  ('badge.first_steps', 'ar', 'الخطوات الأولى'),
  ('badge.game_explorer', 'ar', 'مستكشف الألعاب'),
  ('badge.game_first', 'ar', 'وقت اللعب'),
  ('badge.health_explorer', 'ar', 'مستكشف الصحة'),
  ('badge.health_master', 'ar', 'خبير الصحة'),
  ('badge.letter_explorer', 'ar', 'مستكشف الحروف'),
  ('badge.number_explorer', 'ar', 'مستكشف الأرقام'),
  ('badge.number_master', 'ar', 'خبير الأرقام'),
  ('badge.perfect_score', 'ar', 'علامة كاملة'),
  ('badge.sign_expert', 'ar', 'خبير الإشارات'),
  ('badge.speed_15', 'ar', 'أيدٍ سريعة'),
  ('badge.streak_3', 'ar', 'سلسلة ثلاثة أيام'),
  ('badge.streak_7', 'ar', 'سلسلة سبعة أيام')
on conflict (key, locale) do nothing;

do $$
begin
  if not exists (select 1 from vault.secrets where name = 'push_dispatch_secret') then
    perform vault.create_secret(encode(extensions.gen_random_bytes(32), 'hex'), 'push_dispatch_secret',
      'Shared secret between the database and the push-dispatch Edge Function.');
  end if;
  if not exists (select 1 from vault.secrets where name = 'push_dispatch_url') then
    perform vault.create_secret('https://nahpzoihsnpppbmayhxx.supabase.co/functions/v1/push-dispatch', 'push_dispatch_url',
      'URL of the push-dispatch Edge Function.');
  end if;
end $$;

create or replace function public.push_allowed(p_user uuid, p_category text) returns boolean
language sql stable security definer set search_path = '' as $$
  select coalesce((select s.push_enabled and s.notifications_enabled and case p_category
                     when 'achievements' then s.notify_achievements
                     when 'friends' then s.notify_friends
                     when 'messages' then s.notify_messages
                     when 'reactions' then s.notify_reactions
                     when 'leaderboard' then s.notify_leaderboard
                     when 'reminders' then s.notify_reminders
                     else true end
                   from public.user_settings s where s.user_id = p_user), true);
$$;

create or replace function public.push_text(p_key text, p_locale text) returns text
language sql stable security definer set search_path = '' as $$
  select coalesce((select t.text from public.push_texts t where t.key = p_key and t.locale = p_locale),
                  (select t.text from public.push_texts t where t.key = p_key and t.locale = 'en'));
$$;

create or replace function public.push_channel(p_type text) returns text
language sql immutable set search_path = '' as $$
  select case
    when p_type in ('new_message', 'message_reply', 'message_reaction') then 'messages'
    when p_type in ('friend_request', 'friend_accepted') then 'social'
    when p_type in ('achievement_unlocked', 'bonus_xp', 'badge_earned') then 'achievements'
    when p_type in ('learning_reminder', 'streak_reminder', 'daily_challenge', 'weekly_results') then 'reminders'
    else 'general' end;
$$;

create or replace function public.push_render(p_notification_id uuid, p_locale text, out title text, out body text)
language plpgsql stable security definer set search_path = '' as $$
declare
  n public.notifications;
  v_loc text := case when p_locale = 'ar' then 'ar' else 'en' end;
  v_name text;
  v_badge text;
  v_streak text;
  v_title text;
  v_body text;
begin
  select * into n from public.notifications where id = p_notification_id;
  if not found then return; end if;

  if n.actor_id is not null then v_name := public.notification_name(n.actor_id); end if;
  v_name := chr(8296) || left(coalesce(nullif(btrim(v_name), ''), public.push_text('someone', v_loc)), 60) || chr(8297);

  if n.type = 'learning_reminder' then
    v_streak := substring(n.title from 'Keep your ([0-9]+)-day streak');
    v_title := public.push_text(case when v_streak is null then 'learning_reminder.title' else 'learning_reminder.streak_title' end, v_loc);
    v_body := public.push_text('learning_reminder.body', v_loc);
  else
    v_title := public.push_text(n.type || '.title', v_loc);
    v_body := public.push_text(n.type || '.body', v_loc);
  end if;

  if n.type = 'achievement_unlocked' then
    v_badge := coalesce(public.push_text('badge.' || (n.data->>'code'), v_loc),
                        (select b.title from public.badges b where b.code = n.data->>'code'), '');
  end if;

  if v_title is null then
    v_title := n.title;
    v_body := n.body;
  end if;

  title := left(replace(replace(replace(replace(replace(v_title, '{name}', v_name), '{badge}', coalesce(v_badge, '')),
             '{streak}', coalesce(v_streak, '')), '{rank}', coalesce(n.data->>'rank', '')), '{xp}', coalesce(n.data->>'xp', '')), 120);
  body := left(replace(replace(replace(replace(replace(coalesce(v_body, ''), '{name}', v_name), '{badge}', coalesce(v_badge, '')),
             '{streak}', coalesce(v_streak, '')), '{rank}', coalesce(n.data->>'rank', '')), '{xp}', coalesce(n.data->>'xp', '')), 240);
end $$;

create or replace function public.push_kick() returns void
language plpgsql security definer set search_path = '' as $$
declare
  v_url text;
  v_secret text;
begin
  select s.decrypted_secret into v_url from vault.decrypted_secrets s where s.name = 'push_dispatch_url';
  select s.decrypted_secret into v_secret from vault.decrypted_secrets s where s.name = 'push_dispatch_secret';
  if v_url is null or v_secret is null then return; end if;
  perform net.http_post(url := v_url, body := '{}'::jsonb,
                        headers := jsonb_build_object('Content-Type', 'application/json', 'x-push-secret', v_secret),
                        timeout_milliseconds := 10000);
exception when others then
  raise warning 'push_kick failed (%)', sqlstate;
end $$;

create or replace function public.push_enqueue() returns trigger
language plpgsql security definer set search_path = '' as $$
declare v_count integer;
begin
  if tg_op = 'UPDATE' and new.created_at <= old.created_at then return null; end if;
  if new.read_at is not null then return null; end if;
  begin
    if not public.push_allowed(new.user_id, new.category) then return null; end if;
    insert into public.push_outbox (notification_id, device_id, event_at)
    select new.id, d.id, new.created_at from public.push_devices d where d.user_id = new.user_id and d.active
    on conflict on constraint push_outbox_event do nothing;
    get diagnostics v_count = row_count;
    if v_count > 0 then perform public.push_kick(); end if;
  exception when others then
    raise warning 'push_enqueue failed (%)', sqlstate;
  end;
  return null;
end $$;

create or replace trigger notifications_push after insert or update of created_at on public.notifications
  for each row execute function public.push_enqueue();

create or replace function public.register_push_device(p_installation_id text, p_token text, p_platform text,
                                                       p_locale text default 'en', p_app_version text default null)
returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_id uuid;
begin
  if v_me is null then return jsonb_build_object('ok', false, 'error', 'not_signed_in'); end if;
  if p_installation_id is null or p_installation_id !~ '^[A-Za-z0-9-]{16,64}$'
     or p_token is null or length(p_token) not between 20 and 4096 or p_token !~ '^[A-Za-z0-9:_.-]+$'
     or p_platform is null or p_platform not in ('android', 'ios')
     or (p_app_version is not null and length(p_app_version) > 32) then
    return jsonb_build_object('ok', false, 'error', 'invalid');
  end if;

  update public.push_devices
     set fcm_token = null, active = false, deactivated_at = now(), deactivated_reason = 'token_moved', updated_at = now()
   where fcm_token = p_token and installation_id <> p_installation_id;

  insert into public.push_devices as d (user_id, installation_id, fcm_token, platform, locale, app_version)
  values (v_me, p_installation_id, p_token, p_platform, case when p_locale = 'ar' then 'ar' else 'en' end, p_app_version)
  on conflict (installation_id) do update
     set user_id = excluded.user_id, fcm_token = excluded.fcm_token, platform = excluded.platform,
         locale = excluded.locale, app_version = excluded.app_version, active = true,
         deactivated_at = null, deactivated_reason = null, updated_at = now(), last_seen_at = now()
  returning d.id into v_id;

  update public.push_devices
     set fcm_token = null, active = false, deactivated_at = now(), deactivated_reason = 'device_limit', updated_at = now()
   where user_id = v_me and active and id not in (
         select x.id from public.push_devices x where x.user_id = v_me and x.active order by x.last_seen_at desc limit 10);

  return jsonb_build_object('ok', true, 'device_id', v_id);
end $$;

create or replace function public.unregister_push_device(p_installation_id text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := auth.uid();
begin
  if v_me is null then return jsonb_build_object('ok', false, 'error', 'not_signed_in'); end if;
  update public.push_devices
     set fcm_token = null, active = false, deactivated_at = now(), deactivated_reason = 'signed_out', updated_at = now()
   where installation_id = p_installation_id and user_id = v_me;
  return jsonb_build_object('ok', true);
end $$;

create or replace function public.push_verify_dispatch_secret(p_secret text) returns boolean
language sql stable security definer set search_path = '' as $$
  select p_secret is not null and length(p_secret) >= 32
     and p_secret = (select s.decrypted_secret from vault.decrypted_secrets s where s.name = 'push_dispatch_secret');
$$;

create or replace function public.push_claim(p_limit integer default 50) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_limit integer := least(greatest(coalesce(p_limit, 50), 1), 200);
  r record;
  v_skip text;
  v_text record;
  v_jobs jsonb := '[]'::jsonb;
begin
  update public.push_outbox set status = 'skipped', last_error = 'expired', finished_at = now(), locked_until = null
   where status in ('pending', 'sending') and created_at < now() - interval '24 hours';
  update public.push_outbox set status = 'pending', locked_until = null
   where status = 'sending' and locked_until < now();

  for r in
    with picked as (
      select o.id from public.push_outbox o
       where o.status = 'pending' and o.next_attempt_at <= now()
       order by o.id limit v_limit for update skip locked)
    update public.push_outbox o set status = 'sending', attempts = o.attempts + 1, locked_until = now() + interval '2 minutes'
      from picked where o.id = picked.id
    returning o.id, o.notification_id, o.device_id, o.event_at
  loop
    select case
             when n.id is null then 'notification_gone'
             when n.read_at is not null then 'read'
             when n.created_at > r.event_at then 'superseded'
             when d.id is null or not d.active or d.fcm_token is null or d.user_id <> n.user_id then 'device_inactive'
             when not public.push_allowed(n.user_id, n.category) then 'preference_off'
             when n.actor_id is not null and public.community_blocked(n.user_id, n.actor_id) then 'blocked'
           end into v_skip
      from public.push_outbox o
      left join public.notifications n on n.id = o.notification_id
      left join public.push_devices d on d.id = o.device_id
     where o.id = r.id;

    if v_skip is not null then
      update public.push_outbox set status = 'skipped', last_error = v_skip, finished_at = now(), locked_until = null where id = r.id;
      continue;
    end if;

    select * into v_text from public.push_render(r.notification_id, (select d.locale from public.push_devices d where d.id = r.device_id));
    v_jobs := v_jobs || (
      select jsonb_build_object(
        'id', r.id,
        'token', d.fcm_token,
        'title', v_text.title,
        'body', v_text.body,
        'channel', public.push_channel(n.type),
        'tag', case when n.dedupe_key like 'conversation:%' then n.dedupe_key else n.type || ':' || n.id end,
        'priority', case when public.push_channel(n.type) in ('messages', 'social') then 'high' else 'normal' end,
        'data', jsonb_strip_nulls(jsonb_build_object(
          'notification_id', n.id::text,
          'recipient_id', n.user_id::text,
          'type', n.type,
          'screen', n.data->>'screen',
          'tab', n.data->>'tab',
          'conversation_id', n.data->>'conversation_id',
          'user_id', n.data->>'user_id',
          'week', n.data->>'week',
          'code', n.data->>'code')))
        from public.notifications n, public.push_devices d
       where n.id = r.notification_id and d.id = r.device_id);
  end loop;
  return v_jobs;
end $$;

create or replace function public.push_complete(p_results jsonb) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  e jsonb;
  v_id bigint;
  v_outcome text;
  v_error text;
  v_attempts smallint;
  v_device uuid;
  v_done integer := 0;
begin
  if p_results is null or jsonb_typeof(p_results) <> 'array' then return jsonb_build_object('ok', false, 'error', 'invalid'); end if;
  for e in select * from jsonb_array_elements(p_results) loop
    v_id := (e->>'id')::bigint;
    v_outcome := e->>'outcome';
    v_error := left(regexp_replace(coalesce(e->>'error', ''), '[^A-Za-z0-9 _.:/()-]', '', 'g'), 200);
    select o.attempts, o.device_id into v_attempts, v_device from public.push_outbox o where o.id = v_id and o.status = 'sending' for update;
    if not found then continue; end if;
    if v_outcome = 'sent' then
      update public.push_outbox set status = 'sent', finished_at = now(), locked_until = null, last_error = null where id = v_id;
    elsif v_outcome = 'invalid_token' then
      update public.push_outbox set status = 'failed', finished_at = now(), locked_until = null, last_error = coalesce(nullif(v_error, ''), 'invalid_token') where id = v_id;
      update public.push_devices set fcm_token = null, active = false, deactivated_at = now(), deactivated_reason = 'invalid_token', updated_at = now()
       where id = v_device;
    elsif v_outcome = 'retry' and v_attempts < 5 then
      update public.push_outbox set status = 'pending', locked_until = null, last_error = nullif(v_error, ''),
             next_attempt_at = now() + least(interval '30 seconds' * power(2, v_attempts - 1), interval '30 minutes')
       where id = v_id;
    else
      update public.push_outbox set status = 'failed', finished_at = now(), locked_until = null, last_error = coalesce(nullif(v_error, ''), v_outcome) where id = v_id;
    end if;
    v_done := v_done + 1;
  end loop;
  return jsonb_build_object('ok', true, 'updated', v_done);
end $$;

create or replace function public.push_sweep() returns void
language plpgsql security definer set search_path = '' as $$
begin
  update public.push_devices set fcm_token = null, active = false, deactivated_at = now(), deactivated_reason = 'stale', updated_at = now()
   where active and last_seen_at < now() - interval '90 days';
  if exists (select 1 from public.push_outbox where status = 'pending' and next_attempt_at <= now())
     or exists (select 1 from public.push_outbox where status = 'sending' and locked_until < now()) then
    perform public.push_kick();
  end if;
end $$;

create or replace function public.push_generate_reminders() returns integer
language plpgsql security definer set search_path = '' as $$
declare
  u record;
  v_tz text;
  v_hour integer;
  v_count integer := 0;
begin
  for u in
    select distinct d.user_id from public.push_devices d
     where d.active and d.last_seen_at > now() - interval '14 days'
  loop
    if not public.push_allowed(u.user_id, 'reminders') then continue; end if;
    select s.timezone into v_tz from public.user_settings s where s.user_id = u.user_id;
    if v_tz is null or not exists (select 1 from pg_catalog.pg_timezone_names z where z.name = v_tz) then v_tz := 'Asia/Beirut'; end if;
    v_hour := extract(hour from now() at time zone v_tz)::integer;
    if v_hour < 17 or v_hour > 20 then continue; end if;
    if exists (select 1 from public.notifications n where n.user_id = u.user_id and n.type = 'learning_reminder'
                and n.read_at is null and n.created_at > now() - interval '30 hours') then continue; end if;
    begin
      perform public.notifications_generate(u.user_id);
      v_count := v_count + 1;
    exception when others then
      raise warning 'push_generate_reminders failed for one user (%)', sqlstate;
    end;
  end loop;
  return v_count;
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
    'reminders', coalesce(v.notify_reminders, true), 'push', coalesce(v.push_enabled, true));
end $$;

create or replace function public.set_notification_preferences(p_prefs jsonb) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_prefs is null or jsonb_typeof(p_prefs) <> 'object'
     or exists (select 1 from jsonb_each(p_prefs) e where e.key not in ('enabled', 'achievements', 'friends', 'messages', 'reactions', 'leaderboard', 'reminders', 'push')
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
    push_enabled = coalesce((p_prefs->>'push')::boolean, push_enabled),
    updated_at = now()
   where user_id = v_me;
  return public.get_notification_preferences();
end $$;

revoke execute on function public.push_allowed(uuid, text), public.push_text(text, text), public.push_channel(text),
  public.push_render(uuid, text), public.push_kick(), public.push_enqueue(), public.push_verify_dispatch_secret(text),
  public.push_claim(integer), public.push_complete(jsonb), public.push_sweep(), public.push_generate_reminders(),
  public.register_push_device(text, text, text, text, text), public.unregister_push_device(text)
  from public, anon, authenticated;
grant execute on function public.register_push_device(text, text, text, text, text), public.unregister_push_device(text) to authenticated;
grant execute on function public.push_verify_dispatch_secret(text), public.push_claim(integer), public.push_complete(jsonb) to service_role;
revoke execute on function public.get_notification_preferences(), public.set_notification_preferences(jsonb) from public, anon;
grant execute on function public.get_notification_preferences(), public.set_notification_preferences(jsonb) to authenticated;

select cron.schedule('push-dispatch-sweep', '* * * * *', 'select public.push_sweep()');
select cron.schedule('push-learning-reminders', '5 * * * *', 'select public.push_generate_reminders()');
