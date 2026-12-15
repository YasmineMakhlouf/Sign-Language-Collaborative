-- Community 3/3: private one-to-one chat between accepted friends.
-- Messages are stored in PostgreSQL and pushed to the two participants over Supabase Realtime (WebSocket):
-- messages and conversation_participants are added to the supabase_realtime publication, and Realtime applies
-- the RLS policies below, so a user only ever receives rows from their own conversations.
-- Sending goes through public.send_message (friendship, blocks, message setting, length, rate limit, idempotent
-- client_id). Users have no INSERT/UPDATE/DELETE privileges on these tables. Nothing outside Community changes.

create table public.conversations (
  id uuid primary key default gen_random_uuid(),
  user_low uuid not null references public.profiles(id) on delete cascade,
  user_high uuid not null references public.profiles(id) on delete cascade,
  created_at timestamptz not null default now(),
  last_message_at timestamptz,
  last_message_id uuid,
  constraint conversations_pair_order check (user_low < user_high),
  constraint conversations_one_per_pair unique (user_low, user_high)
);
create index conversations_user_high on public.conversations (user_high);

create table public.conversation_participants (
  conversation_id uuid not null references public.conversations(id) on delete cascade,
  user_id uuid not null references public.profiles(id) on delete cascade,
  last_read_at timestamptz not null default now(),
  joined_at timestamptz not null default now(),
  primary key (conversation_id, user_id)
);
create index conversation_participants_user on public.conversation_participants (user_id);

create table public.messages (
  id uuid primary key default gen_random_uuid(),
  conversation_id uuid not null references public.conversations(id) on delete cascade,
  sender_id uuid not null references public.profiles(id) on delete cascade,
  client_id uuid not null,
  body text not null check (char_length(body) between 1 and 1000 and btrim(body) <> ''),
  created_at timestamptz not null default clock_timestamp(),
  constraint messages_one_per_client_id unique (sender_id, client_id)
);
create index messages_conversation_time on public.messages (conversation_id, created_at desc, id desc);
create index messages_sender_time on public.messages (sender_id, created_at desc);

alter table public.conversations
  add constraint conversations_last_message_fk foreign key (last_message_id) references public.messages(id) on delete set null;

-- Reports can point at a message; the text is copied so moderators can review it.
alter table public.user_reports
  add column message_id uuid references public.messages(id) on delete set null,
  add column message_snapshot text check (message_snapshot is null or char_length(message_snapshot) <= 1000);

-- RLS: only the two participants can read a conversation, its read markers and its messages.
alter table public.conversations enable row level security;
alter table public.conversation_participants enable row level security;
alter table public.messages enable row level security;
revoke all on public.conversations, public.conversation_participants, public.messages from anon, authenticated;
grant select on public.conversations, public.conversation_participants, public.messages to authenticated;

create policy conversations_read_participants on public.conversations for select to authenticated
  using ((select auth.uid()) in (user_low, user_high));
create policy conversation_participants_read on public.conversation_participants for select to authenticated
  using (exists (select 1 from public.conversations c
                  where c.id = conversation_participants.conversation_id and (select auth.uid()) in (c.user_low, c.user_high)));
create policy messages_read_participants on public.messages for select to authenticated
  using (exists (select 1 from public.conversations c
                  where c.id = messages.conversation_id and (select auth.uid()) in (c.user_low, c.user_high)));

-- Realtime: new messages and read markers are pushed over the WebSocket (RLS-filtered per subscriber).
alter publication supabase_realtime add table public.messages, public.conversation_participants;

-- Opens the conversation with a friend (creates it the first time). Existing conversations stay readable
-- after an unfriend, but sending needs an accepted friendship again.
create or replace function public.get_or_create_conversation(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_id uuid;
begin
  if p_user is null or p_user = v_me then return public.community_err('invalid_user'); end if;
  if not exists (select 1 from public.profiles where id = p_user) or public.community_blocked(v_me, p_user) then
    return public.community_err('unavailable');
  end if;
  select id into v_id from public.conversations where user_low = least(v_me, p_user) and user_high = greatest(v_me, p_user);
  if v_id is null then
    if not public.community_are_friends(v_me, p_user) then return public.community_err('not_friends'); end if;
    insert into public.conversations (user_low, user_high) values (least(v_me, p_user), greatest(v_me, p_user))
      on conflict (user_low, user_high) do nothing returning id into v_id;
    if v_id is null then
      select id into v_id from public.conversations where user_low = least(v_me, p_user) and user_high = greatest(v_me, p_user);
    end if;
    insert into public.conversation_participants (conversation_id, user_id) values (v_id, v_me), (v_id, p_user)
      on conflict do nothing;
  end if;
  return jsonb_build_object('ok', true, 'conversation_id', v_id, 'other', public.community_card(v_me, p_user),
    'other_last_read_at', (select last_read_at from public.conversation_participants where conversation_id = v_id and user_id = p_user));
end;
$$;

-- Sends one message. client_id is generated by the app per message: retrying the same send never creates
-- a second row (the existing message is returned with "duplicate": true).
-- Limits: 1-1000 characters, 30 messages per minute, 1000 per day.
create or replace function public.send_message(p_conversation_id uuid, p_client_id uuid, p_body text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_conv public.conversations;
  v_other uuid;
  v_body text := btrim(coalesce(p_body, ''));
  v_msg public.messages;
begin
  select * into v_conv from public.conversations where id = p_conversation_id;
  if not found or v_me not in (v_conv.user_low, v_conv.user_high) then return public.community_err('not_found'); end if;
  if p_client_id is null then return public.community_err('invalid_client_id'); end if;

  select * into v_msg from public.messages where sender_id = v_me and client_id = p_client_id;
  if found then
    if v_msg.conversation_id <> p_conversation_id then return public.community_err('invalid_client_id'); end if;
    return jsonb_build_object('ok', true, 'message', to_jsonb(v_msg), 'duplicate', true);
  end if;

  v_other := case when v_conv.user_low = v_me then v_conv.user_high else v_conv.user_low end;
  if v_body = '' then return public.community_err('empty'); end if;
  if char_length(v_body) > 1000 then return public.community_err('too_long'); end if;
  if public.community_blocked(v_me, v_other) then return public.community_err('unavailable'); end if;
  if not public.community_are_friends(v_me, v_other) then return public.community_err('not_friends'); end if;
  if exists (select 1 from public.profiles where id in (v_me, v_other) and allow_messages_from <> 'friends') then
    return public.community_err('messages_off');
  end if;
  if (select count(*) from public.messages where sender_id = v_me and created_at > clock_timestamp() - interval '1 minute') >= 30 then
    return public.community_err('rate_limited');
  end if;
  if (select count(*) from public.messages where sender_id = v_me and created_at > clock_timestamp() - interval '1 day') >= 1000 then
    return public.community_err('rate_limited');
  end if;

  insert into public.messages (conversation_id, sender_id, client_id, body)
    values (p_conversation_id, v_me, p_client_id, v_body)
    on conflict (sender_id, client_id) do nothing
    returning * into v_msg;
  if v_msg.id is null then
    select * into v_msg from public.messages where sender_id = v_me and client_id = p_client_id;
    return jsonb_build_object('ok', true, 'message', to_jsonb(v_msg), 'duplicate', true);
  end if;

  update public.conversations set last_message_at = v_msg.created_at, last_message_id = v_msg.id where id = p_conversation_id;
  update public.conversation_participants set last_read_at = greatest(last_read_at, v_msg.created_at)
   where conversation_id = p_conversation_id and user_id = v_me;
  return jsonb_build_object('ok', true, 'message', to_jsonb(v_msg), 'duplicate', false);
end;
$$;

-- The Chats list: latest message preview, unread count and the other user's read marker.
-- Optional search matches the other user's username / display name or any message text in the conversation.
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
                         where u.conversation_id = c.id and u.sender_id <> v_me and u.created_at > mp.last_read_at),
             'other_last_read_at', op.last_read_at,
             'last_activity', coalesce(c.last_message_at, c.created_at)) as j,
           coalesce(c.last_message_at, c.created_at) as t
      from public.conversations c
      join public.profiles o on o.id = case when c.user_low = v_me then c.user_high else c.user_low end
      join public.conversation_participants mp on mp.conversation_id = c.id and mp.user_id = v_me
      left join public.conversation_participants op on op.conversation_id = c.id and op.user_id = o.id
      join public.messages m on m.id = c.last_message_id
     where v_me in (c.user_low, c.user_high)
       and not exists (select 1 from public.user_blocks b where b.blocker_id = o.id and b.blocked_id = v_me)
       and (q is null
            or position(q in lower(coalesce(o.username, ''))) > 0
            or position(q in lower(coalesce(o.display_name, ''))) > 0
            or exists (select 1 from public.messages s where s.conversation_id = c.id and position(q in lower(s.body)) > 0))
     order by 2 desc
     limit least(greatest(coalesce(p_limit, 50), 1), 100)) x;
  return jsonb_build_object('ok', true, 'items', v_items);
end;
$$;

-- History, newest first, paged with a (created_at, id) cursor from the oldest message already shown.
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
             and (p_before is null
                  or m.created_at < p_before
                  or (m.created_at = p_before and p_before_id is not null and m.id < p_before_id))
           order by m.created_at desc, m.id desc
           limit v_limit + 1) m;

  if v_count > v_limit then
    v_rows := v_rows - v_limit; -- drop the extra (oldest) row, it only tells us there is more
  end if;
  return jsonb_build_object('ok', true, 'messages', v_rows, 'has_more', v_count > v_limit,
    'other_last_read_at', (select p.last_read_at from public.conversation_participants p
                            where p.conversation_id = p_conversation_id and p.user_id <> v_me));
end;
$$;

-- Catch-up after a reconnect: every message in my conversations newer than p_since, oldest first.
create or replace function public.get_messages_since(p_since timestamptz, p_limit integer default 200) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_limit integer := least(greatest(coalesce(p_limit, 200), 1), 500);
  v_rows jsonb;
  v_count integer;
begin
  select coalesce(jsonb_agg(to_jsonb(m) order by m.created_at, m.id), '[]'::jsonb), count(*) into v_rows, v_count
    from (select m.* from public.messages m
            join public.conversations c on c.id = m.conversation_id
           where v_me in (c.user_low, c.user_high) and m.created_at > coalesce(p_since, now() - interval '1 day')
           order by m.created_at, m.id
           limit v_limit + 1) m;
  if v_count > v_limit then v_rows := v_rows - v_limit; end if;
  return jsonb_build_object('ok', true, 'messages', v_rows, 'has_more', v_count > v_limit);
end;
$$;

-- Marks everything up to the newest message as read (drives unread counts and the other user's "Seen").
create or replace function public.mark_conversation_read(p_conversation_id uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_latest timestamptz;
  v_read timestamptz;
begin
  if not exists (select 1 from public.conversation_participants where conversation_id = p_conversation_id and user_id = v_me) then
    return public.community_err('not_found');
  end if;
  select max(created_at) into v_latest from public.messages where conversation_id = p_conversation_id;
  update public.conversation_participants set last_read_at = v_latest
   where conversation_id = p_conversation_id and user_id = v_me and v_latest is not null and last_read_at < v_latest;
  select last_read_at into v_read from public.conversation_participants where conversation_id = p_conversation_id and user_id = v_me;
  return jsonb_build_object('ok', true, 'last_read_at', v_read);
end;
$$;

-- Badge counts for the Roadmap icon and the tabs.
create or replace function public.get_community_badges() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  return jsonb_build_object(
    'ok', true,
    'unread_messages', (select count(*) from public.conversation_participants mp
                          join public.messages u on u.conversation_id = mp.conversation_id
                         where mp.user_id = v_me and u.sender_id <> v_me and u.created_at > mp.last_read_at
                           and not public.community_blocked(v_me, u.sender_id)),
    'incoming_requests', (select count(*) from public.friend_requests r
                           where r.receiver_id = v_me and r.status = 'pending'
                             and not public.community_blocked(v_me, r.sender_id)));
end;
$$;

-- Report one message (only a participant, only someone else's message). Copies the text for moderators.
create or replace function public.report_message(p_message_id uuid, p_reason text, p_details text default null,
                                                 p_block boolean default false) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_msg public.messages;
  v_details text := nullif(btrim(coalesce(p_details, '')), '');
  v_id uuid;
begin
  select m.* into v_msg from public.messages m join public.conversations c on c.id = m.conversation_id
   where m.id = p_message_id and v_me in (c.user_low, c.user_high);
  if not found or v_msg.sender_id = v_me then return public.community_err('not_found'); end if;
  if p_reason is null or p_reason not in ('spam', 'harassment', 'inappropriate', 'impersonation', 'safety', 'other') then
    return public.community_err('invalid_reason');
  end if;
  if char_length(coalesce(v_details, '')) > 500 then return public.community_err('too_long'); end if;

  select id into v_id from public.user_reports where reporter_id = v_me and message_id = p_message_id limit 1;
  if v_id is null then
    if (select count(*) from public.user_reports where reporter_id = v_me and created_at > now() - interval '24 hours') >= 10 then
      return public.community_err('rate_limited');
    end if;
    insert into public.user_reports (reporter_id, reported_id, reason, details, message_id, message_snapshot)
      values (v_me, v_msg.sender_id, p_reason, v_details, v_msg.id, v_msg.body) returning id into v_id;
  end if;
  if coalesce(p_block, false) then perform public.block_user(v_msg.sender_id); end if;
  return jsonb_build_object('ok', true, 'report_id', v_id, 'blocked', coalesce(p_block, false));
end;
$$;

revoke execute on function public.get_or_create_conversation(uuid), public.send_message(uuid, uuid, text),
  public.list_conversations(text, integer), public.get_messages(uuid, timestamptz, uuid, integer),
  public.get_messages_since(timestamptz, integer), public.mark_conversation_read(uuid), public.get_community_badges(),
  public.report_message(uuid, text, text, boolean)
  from public, anon;
grant execute on function public.get_or_create_conversation(uuid), public.send_message(uuid, uuid, text),
  public.list_conversations(text, integer), public.get_messages(uuid, timestamptz, uuid, integer),
  public.get_messages_since(timestamptz, integer), public.mark_conversation_read(uuid), public.get_community_badges(),
  public.report_message(uuid, text, text, boolean)
  to authenticated;
