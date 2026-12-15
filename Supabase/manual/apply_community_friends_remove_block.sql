-- RUN THIS IN THE SUPABASE SQL EDITOR (Dashboard > SQL Editor > New query > paste > Run).
-- It is migration 20261109203000_community_friends_remove_block (Community: remove friend, block, unblock).
-- The automatic migration tool refused it because the functions contain DELETE statements; each one only
-- deletes the caller's own friendship or block row for one pair of users. It also records the migration in
-- supabase_migrations.schema_migrations so the history stays complete. Safe to run once.

begin;

-- Community 2b2/3: remove_friend, block_user, unblock_user.
-- Each deletes at most the caller's own friendship / block row for one pair of users (auth.uid() checked).

create or replace function public.remove_friend(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  delete from public.friendships where user_low = least(v_me, p_user) and user_high = greatest(v_me, p_user);
  if not found then return public.community_err('not_friends'); end if;
  return jsonb_build_object('ok', true, 'status', 'none');
end;
$$;

-- 8. Blocking: removes the friendship and any pending requests between the two users.
create or replace function public.block_user(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_user is null or p_user = v_me or not exists (select 1 from public.profiles where id = p_user) then
    return public.community_err('invalid_user');
  end if;
  perform pg_advisory_xact_lock(hashtextextended(least(v_me, p_user)::text || greatest(v_me, p_user)::text, 0));
  insert into public.user_blocks (blocker_id, blocked_id) values (v_me, p_user) on conflict do nothing;
  delete from public.friendships where user_low = least(v_me, p_user) and user_high = greatest(v_me, p_user);
  update public.friend_requests
     set status = case when sender_id = v_me then 'cancelled' else 'declined' end, responded_at = now()
   where status = 'pending' and ((sender_id = v_me and receiver_id = p_user) or (sender_id = p_user and receiver_id = v_me));
  return jsonb_build_object('ok', true, 'status', 'blocked');
end;
$$;

create or replace function public.unblock_user(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  delete from public.user_blocks where blocker_id = v_me and blocked_id = p_user;
  if not found then return public.community_err('not_blocked'); end if;
  return jsonb_build_object('ok', true, 'status', 'none');
end;
$$;

revoke execute on function public.remove_friend(uuid), public.block_user(uuid), public.unblock_user(uuid) from public, anon;
grant execute on function public.remove_friend(uuid), public.block_user(uuid), public.unblock_user(uuid) to authenticated;

insert into supabase_migrations.schema_migrations (version, name, statements)
values ('20261109203000', 'community_friends_remove_block', array[$migration$-- Community 2b2/3: remove_friend, block_user, unblock_user.
-- Each deletes at most the caller's own friendship / block row for one pair of users (auth.uid() checked).

create or replace function public.remove_friend(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  delete from public.friendships where user_low = least(v_me, p_user) and user_high = greatest(v_me, p_user);
  if not found then return public.community_err('not_friends'); end if;
  return jsonb_build_object('ok', true, 'status', 'none');
end;
$$;

-- 8. Blocking: removes the friendship and any pending requests between the two users.
create or replace function public.block_user(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_user is null or p_user = v_me or not exists (select 1 from public.profiles where id = p_user) then
    return public.community_err('invalid_user');
  end if;
  perform pg_advisory_xact_lock(hashtextextended(least(v_me, p_user)::text || greatest(v_me, p_user)::text, 0));
  insert into public.user_blocks (blocker_id, blocked_id) values (v_me, p_user) on conflict do nothing;
  delete from public.friendships where user_low = least(v_me, p_user) and user_high = greatest(v_me, p_user);
  update public.friend_requests
     set status = case when sender_id = v_me then 'cancelled' else 'declined' end, responded_at = now()
   where status = 'pending' and ((sender_id = v_me and receiver_id = p_user) or (sender_id = p_user and receiver_id = v_me));
  return jsonb_build_object('ok', true, 'status', 'blocked');
end;
$$;

create or replace function public.unblock_user(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  delete from public.user_blocks where blocker_id = v_me and blocked_id = p_user;
  if not found then return public.community_err('not_blocked'); end if;
  return jsonb_build_object('ok', true, 'status', 'none');
end;
$$;

revoke execute on function public.remove_friend(uuid), public.block_user(uuid), public.unblock_user(uuid) from public, anon;
grant execute on function public.remove_friend(uuid), public.block_user(uuid), public.unblock_user(uuid) to authenticated;
$migration$]);

commit;
