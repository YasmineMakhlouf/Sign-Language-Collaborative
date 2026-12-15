-- Admin 2/4: suspensions and bans are enforced by the database; users can read their own status,
-- acknowledge warnings and appeal; reports use the managed categories and can carry chat context.
-- Learning logic (submit_lesson etc.) is not changed: a guard trigger only refuses writes made with the
-- token of a suspended or banned user.

-- 1. Reports are changed only through the moderation functions (no direct UPDATE for anyone).
revoke update on public.user_reports from authenticated;

-- 2. Community: every Community function starts with community_require_user(), so restricted accounts are
--    refused immediately (search, requests, chat, reports).
create or replace function public.community_require_user() returns uuid
language plpgsql stable security definer set search_path = '' as $$
begin
  if auth.uid() is null then
    raise exception 'not_authenticated' using errcode = '42501';
  end if;
  if not public.account_is_active(auth.uid()) then
    raise exception 'account_restricted' using errcode = '42501';
  end if;
  return auth.uid();
end;
$$;
revoke execute on function public.community_require_user() from public, anon, authenticated;

-- Direct reads and the Realtime WebSocket (which applies the same RLS) stop for restricted accounts too.
create policy messages_active_account on public.messages as restrictive for select to authenticated
  using ((select public.account_is_active((select auth.uid()))));
create policy conversations_active_account on public.conversations as restrictive for select to authenticated
  using ((select public.account_is_active((select auth.uid()))));
create policy conversation_participants_active_account on public.conversation_participants as restrictive for select to authenticated
  using ((select public.account_is_active((select auth.uid()))));
create policy friend_requests_active_account on public.friend_requests as restrictive for select to authenticated
  using ((select public.account_is_active((select auth.uid()))));
create policy friendships_active_account on public.friendships as restrictive for select to authenticated
  using ((select public.account_is_active((select auth.uid()))));

-- 3. Learning progress and profile edits: refused for restricted accounts (guard trigger, no logic change).
create or replace function public.enforce_active_account() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if auth.uid() is not null and not public.account_is_active(auth.uid()) then
    raise exception 'account_restricted' using errcode = '42501';
  end if;
  return new;
end $$;
revoke execute on function public.enforce_active_account() from public, anon, authenticated;

create trigger lesson_sessions_active_account before insert or update on public.lesson_sessions
  for each row execute function public.enforce_active_account();
create trigger exercise_attempts_active_account before insert or update on public.exercise_attempts
  for each row execute function public.enforce_active_account();
create trigger user_progress_active_account before insert or update on public.user_progress
  for each row execute function public.enforce_active_account();
create trigger xp_transactions_active_account before insert or update on public.xp_transactions
  for each row execute function public.enforce_active_account();
create trigger streaks_active_account before insert or update on public.streaks
  for each row execute function public.enforce_active_account();
create trigger profiles_active_account before update on public.profiles
  for each row when (old.role is not distinct from new.role) execute function public.enforce_active_account();

-- 4. What a user may see about their own account (works for restricted accounts too).
create or replace function public.get_my_account_status() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_status text;
  v_mod public.account_moderation;
  v_last public.moderation_actions;
  v_appeal public.appeals;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  v_status := public.account_status(v_me);
  select * into v_mod from public.account_moderation where user_id = v_me;
  select * into v_last from public.moderation_actions
   where target_user_id = v_me and action in ('suspend', 'ban') order by created_at desc limit 1;
  select * into v_appeal from public.appeals where user_id = v_me order by created_at desc limit 1;
  return jsonb_build_object(
    'ok', true,
    'status', v_status,
    'role', coalesce(public.staff_role(v_me), 'learner'),
    'suspended_until', case when v_status = 'suspended' then v_mod.suspended_until end,
    'reason', case when v_status <> 'active' then v_mod.reason end,
    'restricted_at', case when v_status <> 'active' then v_last.created_at end,
    'warnings', coalesce((select jsonb_agg(jsonb_build_object('id', a.id, 'reason', a.reason, 'created_at', a.created_at)
                                           order by a.created_at)
                            from public.moderation_actions a
                           where a.target_user_id = v_me and a.action = 'warn' and a.acknowledged_at is null), '[]'::jsonb),
    'pending_appeal', coalesce(v_appeal.status = 'pending', false),
    'can_appeal', v_status <> 'active' and coalesce(v_appeal.status, '') <> 'pending'
                  and (select count(*) from public.appeals where user_id = v_me and created_at > now() - interval '30 days') < 3,
    'last_appeal', case when v_appeal.id is null then null else jsonb_build_object(
                     'status', v_appeal.status, 'created_at', v_appeal.created_at, 'decision_note', v_appeal.decision_note) end);
end $$;

create or replace function public.acknowledge_warnings() returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); n integer;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  update public.moderation_actions set acknowledged_at = now()
   where target_user_id = v_me and action = 'warn' and acknowledged_at is null;
  get diagnostics n = row_count;
  return jsonb_build_object('ok', true, 'acknowledged', n);
end $$;

-- Appeals: only while suspended or banned, one pending at a time, at most 3 per 30 days.
create or replace function public.submit_appeal(p_message text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_status text;
  v_text text := btrim(coalesce(p_message, ''));
  v_action uuid;
  v_id uuid;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  v_status := public.account_status(v_me);
  if v_status = 'active' then return public.community_err('not_restricted'); end if;
  if char_length(v_text) < 20 then return public.community_err('too_short'); end if;
  if char_length(v_text) > 1000 then return public.community_err('too_long'); end if;
  if exists (select 1 from public.appeals where user_id = v_me and status = 'pending') then
    return public.community_err('appeal_pending');
  end if;
  if (select count(*) from public.appeals where user_id = v_me and created_at > now() - interval '30 days') >= 3 then
    return public.community_err('rate_limited');
  end if;
  select id into v_action from public.moderation_actions
   where target_user_id = v_me and action in ('suspend', 'ban') order by created_at desc limit 1;
  insert into public.appeals (user_id, moderation_action_id, status_at_submission, message)
    values (v_me, v_action, v_status, v_text) returning id into v_id;
  return jsonb_build_object('ok', true, 'appeal_id', v_id);
end $$;

-- 5. Report categories for the report form (active ones only).
create or replace function public.get_report_categories() returns jsonb
language sql stable security definer set search_path = '' as $$
  select jsonb_build_object('ok', true, 'items', coalesce(jsonb_agg(jsonb_build_object(
           'key', c.key, 'label', c.label, 'description', c.description) order by c.sort_order, c.key), '[]'::jsonb))
    from public.report_categories c where c.is_active and auth.uid() is not null;
$$;

-- 6. Reports use the managed categories and keep username snapshots.
create or replace function public.report_user(p_user uuid, p_reason text, p_details text default null,
                                              p_block boolean default false) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_details text := nullif(btrim(coalesce(p_details, '')), '');
  v_id uuid;
begin
  if p_user is null or p_user = v_me or not exists (select 1 from public.profiles where id = p_user) then
    return public.community_err('invalid_user');
  end if;
  if not exists (select 1 from public.report_categories where key = p_reason and is_active) then
    return public.community_err('invalid_reason');
  end if;
  if char_length(coalesce(v_details, '')) > 500 then return public.community_err('too_long'); end if;

  select id into v_id from public.user_reports
   where reporter_id = v_me and reported_id = p_user and status in ('open', 'under_review')
     and message_id is null and created_at > now() - interval '24 hours'
   limit 1;
  if v_id is null then
    if (select count(*) from public.user_reports where reporter_id = v_me and created_at > now() - interval '24 hours') >= 10 then
      return public.community_err('rate_limited');
    end if;
    insert into public.user_reports (reporter_id, reported_id, reason, details, reporter_username, reported_username)
      values (v_me, p_user, p_reason, v_details,
              (select username from public.profiles where id = v_me), (select username from public.profiles where id = p_user))
      returning id into v_id;
  end if;
  if coalesce(p_block, false) then perform public.block_user(p_user); end if;
  return jsonb_build_object('ok', true, 'report_id', v_id, 'blocked', coalesce(p_block, false));
end;
$$;

-- Report a message. p_context_count (0-5): how many earlier messages of the same conversation the reporter
-- chooses to share as context. Only these copies are ever visible to moderators.
create or replace function public.report_message_v2(p_message_id uuid, p_reason text, p_details text default null,
                                                    p_block boolean default false, p_context_count integer default 0) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_msg public.messages;
  v_details text := nullif(btrim(coalesce(p_details, '')), '');
  v_context integer := least(greatest(coalesce(p_context_count, 0), 0), 5);
  v_id uuid;
begin
  select m.* into v_msg from public.messages m join public.conversations c on c.id = m.conversation_id
   where m.id = p_message_id and v_me in (c.user_low, c.user_high);
  if not found or v_msg.sender_id = v_me then return public.community_err('not_found'); end if;
  if not exists (select 1 from public.report_categories where key = p_reason and is_active) then
    return public.community_err('invalid_reason');
  end if;
  if char_length(coalesce(v_details, '')) > 500 then return public.community_err('too_long'); end if;

  select id into v_id from public.user_reports where reporter_id = v_me and message_id = p_message_id limit 1;
  if v_id is null then
    if (select count(*) from public.user_reports where reporter_id = v_me and created_at > now() - interval '24 hours') >= 10 then
      return public.community_err('rate_limited');
    end if;
    insert into public.user_reports (reporter_id, reported_id, reason, details, message_id, message_snapshot,
                                     reporter_username, reported_username, conversation_id, message_created_at)
      values (v_me, v_msg.sender_id, p_reason, v_details, v_msg.id, v_msg.body,
              (select username from public.profiles where id = v_me),
              (select username from public.profiles where id = v_msg.sender_id),
              v_msg.conversation_id, v_msg.created_at)
      returning id into v_id;

    insert into public.report_evidence (report_id, message_id, sender_id, sender_username, body, sent_at, is_reported_message, position)
      values (v_id, v_msg.id, v_msg.sender_id, (select username from public.profiles where id = v_msg.sender_id),
              v_msg.body, v_msg.created_at, true, 0);
    insert into public.report_evidence (report_id, message_id, sender_id, sender_username, body, sent_at, is_reported_message, position)
      select v_id, x.id, x.sender_id, (select username from public.profiles where id = x.sender_id), x.body, x.created_at, false,
             -(row_number() over (order by x.created_at desc, x.id desc))::integer
        from (select m.* from public.messages m
               where m.conversation_id = v_msg.conversation_id
                 and (m.created_at < v_msg.created_at or (m.created_at = v_msg.created_at and m.id < v_msg.id))
               order by m.created_at desc, m.id desc
               limit v_context) x;
  end if;
  if coalesce(p_block, false) then perform public.block_user(v_msg.sender_id); end if;
  return jsonb_build_object('ok', true, 'report_id', v_id, 'blocked', coalesce(p_block, false), 'context_shared', v_context);
end;
$$;

-- The original report_message keeps working (no context shared).
create or replace function public.report_message(p_message_id uuid, p_reason text, p_details text default null,
                                                 p_block boolean default false) returns jsonb
language sql security definer set search_path = '' as $$
  select public.report_message_v2(p_message_id, p_reason, p_details, p_block, 0);
$$;

revoke execute on function public.get_my_account_status(), public.acknowledge_warnings(), public.submit_appeal(text),
  public.get_report_categories(), public.report_message_v2(uuid, text, text, boolean, integer) from public, anon;
grant execute on function public.get_my_account_status(), public.acknowledge_warnings(), public.submit_appeal(text),
  public.get_report_categories(), public.report_message_v2(uuid, text, text, boolean, integer) to authenticated;
