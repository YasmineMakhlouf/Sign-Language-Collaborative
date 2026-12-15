-- RUN THIS IN THE SUPABASE SQL EDITOR (Dashboard > SQL Editor > New query > paste > Run).
-- Migration 20261111181000_admin_5_delete_user: the owner's permanent account deletion function.
-- The automatic migration tool refuses SQL that contains DELETE, so it is applied here. It only CREATES a
-- function; nothing is deleted by running this file. It also records the migration in the history.

begin;

-- Admin 5: permanent account deletion by the owner (server-side; no service-role key in the app).
-- Applied from the SQL Editor (the migration tool refuses SQL that contains DELETE) via
-- ../manual/apply_admin_delete_user.sql, which also records this migration.
--
-- Safety: owner only; never the owner or another staff account; the caller must type the target's exact
-- username (or user id when there is no username); a reason is required; the action is written to the
-- audit log and moderation history BEFORE the data is removed (both survive the deletion).
-- Data removed: everything public.delete_user_data removes (progress, settings, friendships, chats...),
-- then the Supabase Auth user (sessions and refresh tokens go with it). Reports and their evidence are kept
-- (see Docs/Admin_Dashboard_Guide.md, retention). The avatar file is not removed by SQL; it becomes
-- unreadable because no profile owns it any more.
create or replace function public.admin_delete_user(p_user uuid, p_confirm text, p_reason text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('owner');
  v_reason text := btrim(coalesce(p_reason, ''));
  v_expected text;
  v_username text;
  v_counts jsonb;
begin
  perform public.admin_rate_check();
  if char_length(v_reason) < 3 then return public.community_err('reason_required'); end if;
  if not exists (select 1 from auth.users where id = p_user) then return public.community_err('not_found'); end if;
  if p_user = v_me or public.staff_role(p_user) is not null then return public.community_err('protected_account'); end if;
  select username into v_username from public.profiles where id = p_user;
  v_expected := coalesce(v_username, p_user::text);
  if p_confirm is distinct from v_expected then return public.community_err('confirmation_mismatch'); end if;

  insert into public.moderation_actions (target_user_id, target_username, actor_id, action, reason, previous_state, new_state)
    values (p_user, v_username, v_me, 'delete_account', v_reason,
            jsonb_build_object('effective_status', public.account_status(p_user)), jsonb_build_object('deleted', true));
  perform public.admin_audit('user.delete', 'user', p_user::text, v_reason,
                             jsonb_build_object('username', v_username, 'status', public.account_status(p_user)),
                             jsonb_build_object('deleted', true));
  v_counts := public.delete_user_data(p_user);
  delete from auth.users where id = p_user;
  return jsonb_build_object('ok', true, 'deleted', true, 'rows', v_counts);
end $$;
revoke execute on function public.admin_delete_user(uuid, text, text) from public, anon;
grant execute on function public.admin_delete_user(uuid, text, text) to authenticated;

insert into supabase_migrations.schema_migrations (version, name, statements)
values ('20261111181000', 'admin_5_delete_user', array[$migration$-- Admin 5: permanent account deletion by the owner (server-side; no service-role key in the app).
-- Applied from the SQL Editor (the migration tool refuses SQL that contains DELETE) via
-- ../manual/apply_admin_delete_user.sql, which also records this migration.
--
-- Safety: owner only; never the owner or another staff account; the caller must type the target's exact
-- username (or user id when there is no username); a reason is required; the action is written to the
-- audit log and moderation history BEFORE the data is removed (both survive the deletion).
-- Data removed: everything public.delete_user_data removes (progress, settings, friendships, chats...),
-- then the Supabase Auth user (sessions and refresh tokens go with it). Reports and their evidence are kept
-- (see Docs/Admin_Dashboard_Guide.md, retention). The avatar file is not removed by SQL; it becomes
-- unreadable because no profile owns it any more.
create or replace function public.admin_delete_user(p_user uuid, p_confirm text, p_reason text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('owner');
  v_reason text := btrim(coalesce(p_reason, ''));
  v_expected text;
  v_username text;
  v_counts jsonb;
begin
  perform public.admin_rate_check();
  if char_length(v_reason) < 3 then return public.community_err('reason_required'); end if;
  if not exists (select 1 from auth.users where id = p_user) then return public.community_err('not_found'); end if;
  if p_user = v_me or public.staff_role(p_user) is not null then return public.community_err('protected_account'); end if;
  select username into v_username from public.profiles where id = p_user;
  v_expected := coalesce(v_username, p_user::text);
  if p_confirm is distinct from v_expected then return public.community_err('confirmation_mismatch'); end if;

  insert into public.moderation_actions (target_user_id, target_username, actor_id, action, reason, previous_state, new_state)
    values (p_user, v_username, v_me, 'delete_account', v_reason,
            jsonb_build_object('effective_status', public.account_status(p_user)), jsonb_build_object('deleted', true));
  perform public.admin_audit('user.delete', 'user', p_user::text, v_reason,
                             jsonb_build_object('username', v_username, 'status', public.account_status(p_user)),
                             jsonb_build_object('deleted', true));
  v_counts := public.delete_user_data(p_user);
  delete from auth.users where id = p_user;
  return jsonb_build_object('ok', true, 'deleted', true, 'rows', v_counts);
end $$;
revoke execute on function public.admin_delete_user(uuid, text, text) from public, anon;
grant execute on function public.admin_delete_user(uuid, text, text) to authenticated;
$migration$]);

commit;
