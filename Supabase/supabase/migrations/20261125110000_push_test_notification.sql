-- Test push: queues one real notification for a single account, delivered by the normal pipeline
-- (notifications -> push_enqueue trigger -> push_outbox -> push-dispatch Edge Function -> FCM).
-- Signed-in users can only target themselves; the SQL Editor (postgres / service_role) can target any user id.
-- Additive only.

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
          case when v_arabic then 'إشعار تجريبي من صوت الإيدين' else 'Test notification from Sawt Al-Aydeen' end,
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
