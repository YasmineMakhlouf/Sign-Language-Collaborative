-- A message deleted for everyone / removed by a moderator: its text also leaves reaction notifications
-- ("reacted 👍 to: <text>"), not only message notifications.
create or replace function public.messages_notification_cleanup() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if (old.deleted_at is null and new.deleted_at is not null) or (old.hidden_at is null and new.hidden_at is not null) then
    update public.notifications set body = case when category = 'reactions' then 'reacted to a deleted message'
                                                else 'This message was deleted' end
     where category in ('messages', 'reactions') and data->>'message_id' = new.id::text;
  end if;
  return null;
end $$;
revoke execute on function public.messages_notification_cleanup() from public, anon, authenticated;
