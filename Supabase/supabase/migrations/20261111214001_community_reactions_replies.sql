-- Community: message reactions and replies.
--   Reactions: public.message_reactions is the source of truth (one row per message+user+reaction, toggled with
--   `active`; rows are never deleted so moderation history stays intact). A user has at most one active reaction per
--   message. The summary is copied onto messages.reactions ([{"r":"like","n":1,"u":[user ids]}]) so it reaches both
--   participants through the existing Realtime UPDATE subscription and the reconnect catch-up.
--   Replies: messages.reply_to_id (same conversation only) + messages.reply_preview (sender, first 140 characters).
--   When the original is deleted for everyone or removed by a moderator, every reply's preview becomes
--   {"unavailable": true} (and comes back if a moderator restores the message).
--   messages.updated_at changes on every update, so clients and catch-up can tell that a row changed.
-- Existing messages are unchanged (new columns are null / empty).

alter table public.messages
  add column if not exists reply_to_id uuid references public.messages(id) on delete set null,
  add column if not exists reply_preview jsonb,
  add column if not exists reactions jsonb not null default '[]'::jsonb,
  add column if not exists updated_at timestamptz;
create index if not exists messages_reply_to on public.messages (reply_to_id) where reply_to_id is not null;
create index if not exists messages_updated on public.messages (updated_at) where updated_at is not null;

create table if not exists public.message_reactions (
  message_id uuid not null references public.messages(id) on delete cascade,
  user_id uuid not null references public.profiles(id) on delete cascade,
  reaction text not null check (reaction in ('like', 'love', 'laugh', 'wow', 'sad', 'clap')),
  active boolean not null default true,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default clock_timestamp(),
  primary key (message_id, user_id, reaction)
);
create index if not exists message_reactions_user_time on public.message_reactions (user_id, updated_at desc);
alter table public.message_reactions enable row level security;
revoke all on public.message_reactions from anon, authenticated; -- only through toggle_reaction / the summary

-- ---------- Keep updated_at, reactions and reply previews consistent ----------
create or replace function public.messages_before_update() returns trigger
language plpgsql set search_path = '' as $$
begin
  new.updated_at := clock_timestamp();
  if (old.deleted_at is null and new.deleted_at is not null) or (old.hidden_at is null and new.hidden_at is not null) then
    new.reactions := '[]'::jsonb; -- a deleted / removed message shows no reactions
  end if;
  return new;
end $$;
revoke execute on function public.messages_before_update() from public, anon, authenticated;
drop trigger if exists messages_touch on public.messages;
create trigger messages_touch before update on public.messages for each row execute function public.messages_before_update();

create or replace function public.messages_after_update_replies() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if (old.deleted_at is null and new.deleted_at is not null) or (old.hidden_at is null and new.hidden_at is not null) then
    update public.messages set reply_preview = jsonb_build_object('id', new.id, 'sender_id', new.sender_id, 'unavailable', true)
     where reply_to_id = new.id;
  elsif old.hidden_at is not null and new.hidden_at is null and new.deleted_at is null then
    update public.messages set reply_preview = jsonb_build_object('id', new.id, 'sender_id', new.sender_id, 'body', left(new.body, 140))
     where reply_to_id = new.id;
  end if;
  return null;
end $$;
revoke execute on function public.messages_after_update_replies() from public, anon, authenticated;
drop trigger if exists messages_reply_previews on public.messages;
create trigger messages_reply_previews after update of deleted_at, hidden_at on public.messages
  for each row execute function public.messages_after_update_replies();

-- ---------- Send (with optional reply) ----------
create or replace function public.send_message_v2(p_conversation_id uuid, p_client_id uuid, p_body text, p_reply_to uuid default null)
returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_conv public.conversations;
  v_other uuid;
  v_body text := btrim(coalesce(p_body, ''));
  v_msg public.messages;
  v_orig public.messages;
  v_preview jsonb;
begin
  select * into v_conv from public.conversations where id = p_conversation_id;
  if not found or v_me not in (v_conv.user_low, v_conv.user_high) then return public.community_err('not_found'); end if;
  if p_client_id is null then return public.community_err('invalid_client_id'); end if;

  -- A retried send returns the stored message (idempotent by client_id).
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

  if p_reply_to is not null then
    select * into v_orig from public.messages where id = p_reply_to and conversation_id = p_conversation_id;
    if not found or v_orig.deleted_at is not null or v_orig.hidden_at is not null
       or exists (select 1 from public.message_hidden_for h where h.message_id = v_orig.id and h.user_id = v_me) then
      return public.community_err('reply_unavailable');
    end if;
    v_preview := jsonb_build_object('id', v_orig.id, 'sender_id', v_orig.sender_id, 'body', left(v_orig.body, 140));
  end if;

  insert into public.messages (conversation_id, sender_id, client_id, body, reply_to_id, reply_preview)
    values (p_conversation_id, v_me, p_client_id, v_body, p_reply_to, v_preview)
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
revoke execute on function public.send_message_v2(uuid, uuid, text, uuid) from public, anon;
grant execute on function public.send_message_v2(uuid, uuid, text, uuid) to authenticated;

-- ---------- Reactions ----------
create or replace function public.toggle_reaction(p_message_id uuid, p_reaction text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_msg public.messages;
  v_conv public.conversations;
  v_other uuid;
  v_active boolean;
  v_summary jsonb;
begin
  if p_reaction is null or p_reaction not in ('like', 'love', 'laugh', 'wow', 'sad', 'clap') then
    return public.community_err('invalid_reaction');
  end if;
  select m.* into v_msg from public.messages m join public.conversations c on c.id = m.conversation_id
   where m.id = p_message_id and v_me in (c.user_low, c.user_high)
   for update of m;
  if not found or exists (select 1 from public.message_hidden_for h where h.message_id = p_message_id and h.user_id = v_me) then
    return public.community_err('not_found');
  end if;
  if v_msg.deleted_at is not null or v_msg.hidden_at is not null then return public.community_err('message_unavailable'); end if;

  select * into v_conv from public.conversations where id = v_msg.conversation_id;
  v_other := case when v_conv.user_low = v_me then v_conv.user_high else v_conv.user_low end;
  if public.community_blocked(v_me, v_other) then return public.community_err('unavailable'); end if;
  if not public.community_are_friends(v_me, v_other) then return public.community_err('not_friends'); end if;
  if (select count(*) from public.message_reactions where user_id = v_me and updated_at > clock_timestamp() - interval '1 minute') >= 60 then
    return public.community_err('rate_limited');
  end if;

  insert into public.message_reactions as r (message_id, user_id, reaction) values (p_message_id, v_me, p_reaction)
    on conflict (message_id, user_id, reaction) do update set active = not r.active, updated_at = clock_timestamp()
    returning active into v_active;
  if v_active then -- one reaction per person: choosing another replaces the previous one
    update public.message_reactions set active = false, updated_at = clock_timestamp()
     where message_id = p_message_id and user_id = v_me and reaction <> p_reaction and active;
  end if;

  select coalesce(jsonb_agg(jsonb_build_object('r', x.reaction, 'n', x.n, 'u', x.u) order by x.first_at, x.reaction), '[]'::jsonb)
    into v_summary
    from (select reaction, count(*) as n, jsonb_agg(user_id order by updated_at) as u, min(updated_at) as first_at
            from public.message_reactions where message_id = p_message_id and active group by reaction) x;
  update public.messages set reactions = v_summary where id = p_message_id returning * into v_msg;
  return jsonb_build_object('ok', true, 'active', v_active, 'reaction', p_reaction, 'message', to_jsonb(v_msg));
end $$;
revoke execute on function public.toggle_reaction(uuid, text) from public, anon;
grant execute on function public.toggle_reaction(uuid, text) to authenticated;

-- ---------- Catch-up also returns reaction / reply-preview changes ----------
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
    from (select m.*, greatest(m.created_at, coalesce(m.deleted_at, m.created_at), coalesce(m.hidden_at, m.created_at),
                               coalesce(m.updated_at, m.created_at)) as changed_at
            from public.messages m
            join public.conversations c on c.id = m.conversation_id
           where v_me in (c.user_low, c.user_high)
             and not exists (select 1 from public.message_hidden_for h where h.message_id = m.id and h.user_id = v_me)
             and (m.created_at > v_since or m.deleted_at > v_since or m.hidden_at > v_since or m.updated_at > v_since)
           order by greatest(m.created_at, coalesce(m.deleted_at, m.created_at), coalesce(m.hidden_at, m.created_at),
                             coalesce(m.updated_at, m.created_at)), m.id
           limit v_limit + 1) x;
  if v_count > v_limit then v_rows := v_rows - v_limit; end if;
  return jsonb_build_object('ok', true, 'messages', v_rows, 'has_more', v_count > v_limit);
end;
$$;
