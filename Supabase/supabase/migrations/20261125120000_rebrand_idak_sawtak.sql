-- Rebrand to Idak Sawtak (English) / إيدك صوتك (Arabic) in server-generated texts.
-- Only function definitions change; no stored notifications, messages or user data are modified.

create or replace function public.admin_settings()
 returns jsonb
 language plpgsql
 stable security definer
 set search_path to ''
as $function$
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
      'Don''t pretend to be someone else or the Idak Sawtak team.',
      'Never share personal details such as addresses or phone numbers.',
      'Safety reports are reviewed first; serious or repeated violations lead to suspension or a ban.'));
end $function$;

create or replace function public.send_test_push(p_user uuid default null)
returns jsonb
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_caller uuid := auth.uid();
  v_user uuid;
  v_devices integer;
  v_arabic boolean;
  v_id uuid;
begin
  if v_caller is not null then
    if p_user is not null and p_user <> v_caller then raise exception 'not_allowed' using errcode = '42501'; end if;
    v_user := v_caller;
  else
    if p_user is null then raise exception 'user_required' using errcode = '22023'; end if;
    v_user := p_user;
  end if;

  if not exists (select 1 from public.profiles p where p.id = v_user) then raise exception 'user_not_found' using errcode = 'P0002'; end if;

  if exists (select 1 from public.notifications n
              where n.user_id = v_user and n.type = 'announcement' and n.data->>'kind' = 'push_test'
                and n.created_at > now() - interval '30 seconds') then
    raise exception 'test_too_soon' using errcode = 'P0001';
  end if;

  select count(*), coalesce(bool_or(d.locale = 'ar'), false) into v_devices, v_arabic
    from public.push_devices d where d.user_id = v_user and d.active;

  insert into public.notifications (user_id, type, title, body, data, category, dedupe_key)
  values (v_user, 'announcement',
          case when v_arabic then 'إشعار تجريبي من إيدك صوتك' else 'Test notification from Idak Sawtak' end,
          case when v_arabic then 'الإشعارات تعمل على هذا الهاتف.' else 'Notifications are working on this phone.' end,
          jsonb_build_object('kind', 'push_test', 'screen', 'roadmap'), 'system', 'push_test:' || gen_random_uuid()::text)
  returning id into v_id;

  return jsonb_build_object(
    'notification_id', v_id,
    'active_devices', v_devices,
    'queued', (select count(*) from public.push_outbox o where o.notification_id = v_id),
    'push_allowed', public.push_allowed(v_user, 'system'));
end;
$$;

revoke all on function public.send_test_push(uuid) from public, anon;
grant execute on function public.send_test_push(uuid) to authenticated, service_role;

insert into public.reserved_usernames (name, match_kind) values ('idaksawtak', 'contains'), ('idak_sawtak', 'contains')
on conflict do nothing;
