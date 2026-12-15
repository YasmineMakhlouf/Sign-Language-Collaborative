-- Community: delete messages ("Delete for me" / "Delete for everyone").
-- Soft deletion, enforced on the server:
--   * Delete for everyone: only the sender. The row stays (so ordering, previews, read markers and pagination stay
--     consistent) but its text is replaced by "This message was deleted" and deleted_at is set. The UPDATE is pushed
--     to both participants over Realtime. The original text is NOT kept in the chat; if the message had been
--     reported, the copy made at report time (user_reports.message_snapshot / report_evidence) is untouched.
--   * Delete for me: a row in message_hidden_for; the message disappears from that user's history, previews,
--     unread counts and catch-up only.
-- Existing messages, reports and audit records are not changed.

alter table public.messages add column deleted_at timestamptz;

create table public.message_hidden_for (
  user_id uuid not null references public.profiles(id) on delete cascade,
  message_id uuid not null references public.messages(id) on delete cascade,
  hidden_at timestamptz not null default now(),
  primary key (user_id, message_id)
);
create index message_hidden_for_message on public.message_hidden_for (message_id);
alter table public.message_hidden_for enable row level security;
revoke all on public.message_hidden_for from anon, authenticated;

-- p_scope: 'me' (any participant, any message) | 'everyone' (sender only).
create or replace function public.delete_message(p_message_id uuid, p_scope text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_msg public.messages;
begin
  select m.* into v_msg from public.messages m join public.conversations c on c.id = m.conversation_id
   where m.id = p_message_id and v_me in (c.user_low, c.user_high)
   for update of m;
  if not found then return public.community_err('not_found'); end if;

  if p_scope = 'me' then
    insert into public.message_hidden_for (user_id, message_id) values (v_me, v_msg.id) on conflict do nothing;
    return jsonb_build_object('ok', true, 'scope', 'me', 'message_id', v_msg.id);
  elsif p_scope = 'everyone' then
    if v_msg.sender_id <> v_me then return public.community_err('not_sender'); end if;
    if v_msg.deleted_at is null then
      update public.messages set body = 'This message was deleted', deleted_at = clock_timestamp()
       where id = v_msg.id
       returning * into v_msg;
    end if;
    return jsonb_build_object('ok', true, 'scope', 'everyone', 'message', to_jsonb(v_msg));
  end if;
  return public.community_err('invalid_scope');
end $$;
revoke execute on function public.delete_message(uuid, text) from public, anon;
grant execute on function public.delete_message(uuid, text) to authenticated;

-- History without messages deleted for me.
create or replace function public.get_messages(p_conversation_id uuid, p_before timestamptz default null,
                                               p_before_id uuid default null, p_limit integer default 30) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_conv public.conversations;
  v_limit integer := least(greatest(coalesce(p_limit, 30), 1), 100);
  v_rows jsonb;
  v_count integer;
begin
  select * into v_conv from public.conversations where id = p_conversation_id;
  if not found or v_me not in (v_conv.user_low, v_conv.user_high) then return public.community_err('not_found'); end if;

  select coalesce(jsonb_agg(to_jsonb(m) order by m.created_at desc, m.id desc), '[]'::jsonb), count(*)
    into v_rows, v_count
    from (select * from public.messages m
           where m.conversation_id = p_conversation_id
             and not exists (select 1 from public.message_hidden_for h where h.message_id = m.id and h.user_id = v_me)
             and (p_before is null
                  or m.created_at < p_before
                  or (m.created_at = p_before and p_before_id is not null and m.id < p_before_id))
           order by m.created_at desc, m.id desc
           limit v_limit + 1) m;

  if v_count > v_limit then
    v_rows := v_rows - v_limit;
  end if;
  return jsonb_build_object('ok', true, 'messages', v_rows, 'has_more', v_count > v_limit,
    'other_last_read_at', (select p.last_read_at from public.conversation_participants p
                            where p.conversation_id = p_conversation_id and p.user_id <> v_me));
end;
$$;

-- Catch-up after a reconnect: new messages AND messages deleted or removed since p_since (by change time), so a
-- client that was offline also learns about deletions. Each row carries changed_at to continue paging.
create or replace function public.get_messages_since(p_since timestamptz, p_limit integer default 200) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_limit integer := least(greatest(coalesce(p_limit, 200), 1), 500);
  v_since timestamptz := coalesce(p_since, now() - interval '1 day');
  v_rows jsonb;
  v_count integer;
begin
  select coalesce(jsonb_agg(to_jsonb(x) order by x.changed_at, x.id), '[]'::jsonb), count(*) into v_rows, v_count
    from (select m.*, greatest(m.created_at, coalesce(m.deleted_at, m.created_at), coalesce(m.hidden_at, m.created_at)) as changed_at
            from public.messages m
            join public.conversations c on c.id = m.conversation_id
           where v_me in (c.user_low, c.user_high)
             and not exists (select 1 from public.message_hidden_for h where h.message_id = m.id and h.user_id = v_me)
             and (m.created_at > v_since or m.deleted_at > v_since or m.hidden_at > v_since)
           order by greatest(m.created_at, coalesce(m.deleted_at, m.created_at), coalesce(m.hidden_at, m.created_at)), m.id
           limit v_limit + 1) x;
  if v_count > v_limit then v_rows := v_rows - v_limit; end if;
  return jsonb_build_object('ok', true, 'messages', v_rows, 'has_more', v_count > v_limit);
end;
$$;

-- Chats list: preview = the newest message I haven't deleted for myself; unread ignores deleted messages.
create or replace function public.list_conversations(p_search text default null, p_limit integer default 50) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  q text := nullif(lower(btrim(coalesce(p_search, ''))), '');
  v_items jsonb;
begin
  if q is not null and char_length(q) > 50 then q := left(q, 50); end if;
  if left(q, 1) = '@' then q := nullif(substr(q, 2), ''); end if;
  select coalesce(jsonb_agg(x.j order by x.t desc), '[]'::jsonb) into v_items
  from (
    select jsonb_build_object(
             'conversation_id', c.id,
             'other', public.community_card(v_me, o.id),
             'last_message', to_jsonb(m),
             'unread', (select count(*) from public.messages u
                         where u.conversation_id = c.id and u.sender_id <> v_me and u.created_at > mp.last_read_at
                           and u.deleted_at is null
                           and not exists (select 1 from public.message_hidden_for h where h.message_id = u.id and h.user_id = v_me)),
             'other_last_read_at', op.last_read_at,
             'last_activity', m.created_at) as j,
           m.created_at as t
      from public.conversations c
      join public.profiles o on o.id = case when c.user_low = v_me then c.user_high else c.user_low end
      join public.conversation_participants mp on mp.conversation_id = c.id and mp.user_id = v_me
      left join public.conversation_participants op on op.conversation_id = c.id and op.user_id = o.id
      join lateral (select lm.* from public.messages lm
                     where lm.conversation_id = c.id
                       and not exists (select 1 from public.message_hidden_for h where h.message_id = lm.id and h.user_id = v_me)
                     order by lm.created_at desc, lm.id desc limit 1) m on true
     where v_me in (c.user_low, c.user_high)
       and not exists (select 1 from public.user_blocks b where b.blocker_id = o.id and b.blocked_id = v_me)
       and (q is null
            or position(q in lower(coalesce(o.username, ''))) > 0
            or position(q in lower(coalesce(o.display_name, ''))) > 0
            or exists (select 1 from public.messages s where s.conversation_id = c.id and s.deleted_at is null
                         and not exists (select 1 from public.message_hidden_for h where h.message_id = s.id and h.user_id = v_me)
                         and position(q in lower(s.body)) > 0))
     order by 2 desc
     limit least(greatest(coalesce(p_limit, 50), 1), 100)) x;
  return jsonb_build_object('ok', true, 'items', v_items);
end;
$$;

create or replace function public.get_community_badges() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  return jsonb_build_object(
    'ok', true,
    'unread_messages', (select count(*) from public.conversation_participants mp
                          join public.messages u on u.conversation_id = mp.conversation_id
                         where mp.user_id = v_me and u.sender_id <> v_me and u.created_at > mp.last_read_at
                           and u.deleted_at is null
                           and not exists (select 1 from public.message_hidden_for h where h.message_id = u.id and h.user_id = v_me)
                           and not public.community_blocked(v_me, u.sender_id)),
    'incoming_requests', (select count(*) from public.friend_requests r
                           where r.receiver_id = v_me and r.status = 'pending'
                             and not public.community_blocked(v_me, r.sender_id)));
end;
$$;

-- Reports: a deleted or removed message can't be reported, and isn't used as context.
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
  if v_msg.deleted_at is not null or v_msg.hidden_at is not null then return public.community_err('message_deleted'); end if;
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
                 and m.deleted_at is null and m.hidden_at is null
                 and (m.created_at < v_msg.created_at or (m.created_at = v_msg.created_at and m.id < v_msg.id))
               order by m.created_at desc, m.id desc
               limit v_context) x;
  end if;
  if coalesce(p_block, false) then perform public.block_user(v_msg.sender_id); end if;
  return jsonb_build_object('ok', true, 'report_id', v_id, 'blocked', coalesce(p_block, false), 'context_shared', v_context);
end;
$$;

-- Moderation: a message its sender deleted can't be removed or restored (restoring would bring the text back);
-- the report keeps its evidence copy either way. The report view shows the deletion.
create or replace function public.admin_guard_message_deleted() returns trigger
language plpgsql set search_path = '' as $$
begin
  -- A message deleted by its sender stays deleted: nothing may put text back into it.
  if old.deleted_at is not null and (new.body is distinct from old.body or new.deleted_at is null) then
    raise exception 'deleted_by_sender' using errcode = 'P0001';
  end if;
  return new;
end $$;
revoke execute on function public.admin_guard_message_deleted() from public, anon, authenticated;
create trigger messages_deleted_stays_deleted before update on public.messages
  for each row execute function public.admin_guard_message_deleted();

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
        'hidden_at', v_msg.hidden_at, 'hidden_reason', v_msg.hidden_reason,
        'deleted', v_msg.deleted_at is not null, 'deleted_at', v_msg.deleted_at),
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
  if v_msg.deleted_at is not null then return public.community_err('deleted_by_sender'); end if;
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
  if exists (select 1 from public.messages where id = r.message_id and deleted_at is not null) then
    return public.community_err('deleted_by_sender');
  end if;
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
            'deleted_count', (select count(*) from public.messages m where m.conversation_id = f.id and m.deleted_at is not null),
            'report_count', f.reports) order by coalesce(f.last_message_at, f.created_at) desc)
          from (select * from filtered where not coalesce(p_reported_only, false) or reports > 0
                 order by coalesce(last_message_at, created_at) desc
                 limit public.admin_clamp(p_limit, 30, 1, 50) offset public.admin_clamp(p_offset, 0, 0, 100000)) f), '[]'::jsonb)
    into v_total, v_items;
  return jsonb_build_object('ok', true, 'total', v_total, 'items', v_items);
end $$;
