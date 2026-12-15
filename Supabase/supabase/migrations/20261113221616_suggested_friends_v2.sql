-- Suggested friends v2.
-- suggest_users only returned people with mutual friends or shared learning interests, so for most learners the
-- "Suggested for you" list was empty. It now suggests every eligible learner:
--   eligible = another active account with a chosen username, a public profile and "Show me in suggestions" on;
--              not yourself, not a friend, no pending request either way, not blocked either way, not dismissed by you.
--   order    = mutual friends first, then a fair rotation that changes daily (no interests, location or scores).
--   paging   = p_limit (1-20) + p_offset; returns has_more so "Refresh" can show the next learners.
-- dismiss_suggestion hides one learner from your suggestions (stored in suggestion_dismissals; RPC only).
-- No existing data is changed.

create table if not exists public.suggestion_dismissals (
  user_id      uuid not null references public.profiles(id) on delete cascade,
  dismissed_id uuid not null references public.profiles(id) on delete cascade,
  created_at   timestamptz not null default now(),
  primary key (user_id, dismissed_id),
  check (user_id <> dismissed_id)
);
alter table public.suggestion_dismissals enable row level security;
revoke all on public.suggestion_dismissals from anon, authenticated;
-- No policies: clients never read or write it directly; the SECURITY DEFINER functions below do.

drop function if exists public.suggest_users(integer);

create function public.suggest_users(p_limit integer default 10, p_offset integer default 0) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.community_require_user();
  v_limit int := least(greatest(coalesce(p_limit, 10), 1), 20);
  v_offset int := least(greatest(coalesce(p_offset, 0), 0), 1000);
  v_ids uuid[];
  v_items jsonb;
begin
  with mine as (select x.id from public.community_friend_ids(v_me) x(id)),
  mutual as (
    -- One pass over my friends' friendships (no per-candidate subquery).
    select case when f.user_low = m.id then f.user_high else f.user_low end as other, count(*) as n
      from mine m join public.friendships f on f.user_low = m.id or f.user_high = m.id
     group by 1),
  cand as (
    select p.id, coalesce(mu.n, 0) as mutual,
           md5(p.id::text || v_me::text || current_date::text) as rotation
      from public.profiles p
      left join mutual mu on mu.other = p.id
     where p.id <> v_me and p.username is not null and p.username_chosen and p.is_public and p.show_in_suggestions
       and public.account_is_active(p.id)
       and p.id not in (select id from mine)
       and not public.community_blocked(v_me, p.id)
       and not exists (select 1 from public.friend_requests r where r.status = 'pending'
                         and ((r.sender_id = v_me and r.receiver_id = p.id) or (r.sender_id = p.id and r.receiver_id = v_me)))
       and not exists (select 1 from public.suggestion_dismissals d where d.user_id = v_me and d.dismissed_id = p.id)
     order by mutual desc, rotation
     limit v_limit + 1 offset v_offset)
  select array_agg(c.id order by c.mutual desc, c.rotation) into v_ids from cand c;

  select coalesce(jsonb_agg(public.community_card(v_me, x.id) order by x.ord), '[]'::jsonb) into v_items
    from unnest(coalesce(v_ids[1:v_limit], '{}'::uuid[])) with ordinality as x(id, ord);

  return jsonb_build_object('ok', true, 'items', v_items,
                            'has_more', coalesce(array_length(v_ids, 1), 0) > v_limit,
                            'next_offset', v_offset + v_limit);
end $$;

create function public.dismiss_suggestion(p_user uuid) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_me uuid := public.community_require_user();
begin
  if p_user is null or p_user = v_me or not exists (select 1 from public.profiles where id = p_user) then
    return public.community_err('invalid_user');
  end if;
  insert into public.suggestion_dismissals (user_id, dismissed_id) values (v_me, p_user) on conflict do nothing;
  return jsonb_build_object('ok', true);
end $$;

revoke all on function public.suggest_users(integer, integer), public.dismiss_suggestion(uuid) from public, anon;
grant execute on function public.suggest_users(integer, integer), public.dismiss_suggestion(uuid) to authenticated;
