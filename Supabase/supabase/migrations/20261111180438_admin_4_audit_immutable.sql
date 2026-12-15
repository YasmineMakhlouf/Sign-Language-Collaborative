-- Admin 4/4: the audit log and moderation history are append-only.
-- Nobody can edit or remove audit records through the app (no table privileges for app roles); this trigger
-- also refuses changes from SQL sessions unless app.audit_maintenance = 'on' is set explicitly.
-- moderation_actions may only have acknowledged_at filled in (a user confirming a warning).
create or replace function public.audit_log_immutable() returns trigger
language plpgsql set search_path = '' as $$
begin
  if coalesce(current_setting('app.audit_maintenance', true), '') <> 'on' then
    raise exception 'audit records are append-only' using errcode = '42501';
  end if;
  return coalesce(new, old);
end $$;
revoke execute on function public.audit_log_immutable() from public, anon, authenticated;
create trigger admin_audit_log_immutable before update or delete on public.admin_audit_log
  for each row execute function public.audit_log_immutable();

create or replace function public.moderation_actions_guard() returns trigger
language plpgsql set search_path = '' as $$
begin
  if coalesce(current_setting('app.audit_maintenance', true), '') = 'on' then return coalesce(new, old); end if;
  if tg_op = 'UPDATE' and (to_jsonb(new) - 'acknowledged_at') = (to_jsonb(old) - 'acknowledged_at') then return new; end if;
  raise exception 'moderation history is append-only' using errcode = '42501';
end $$;
revoke execute on function public.moderation_actions_guard() from public, anon, authenticated;
create trigger moderation_actions_guard before update or delete on public.moderation_actions
  for each row execute function public.moderation_actions_guard();
