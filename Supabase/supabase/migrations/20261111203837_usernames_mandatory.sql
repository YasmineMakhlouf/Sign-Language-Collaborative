-- Usernames are mandatory for every account.
--  * Existing accounts WITHOUT a username get a generated one (user_12345 style); accounts that have one keep it.
--    They are not asked to do anything and can change it later in Edit Profile.
--  * New accounts get a generated placeholder at sign-up (so every row always has a valid, unique username) and
--    username_chosen = false: the app shows the Username Setup screen, and the database refuses Community and
--    learning-progress actions until the user has chosen their own (choose_username or any username change).
--  * profiles.username becomes NOT NULL. Format, case-insensitive uniqueness and reserved names are unchanged
--    (profiles_username_format, profiles_username_unique, profiles_check_username).
-- No account, profile, progress, friendship or message is removed.

-- 1. Generator: user_ + 5 digits (7 digits if the 5-digit space is crowded), unique ignoring case, never reserved.
create or replace function public.generate_username() returns text
language plpgsql volatile security definer set search_path = '' as $$
declare
  v_name text;
  i integer := 0;
begin
  loop
    i := i + 1;
    v_name := 'user_' || lpad(floor(random() * case when i <= 50 then 100000 else 10000000 end)::bigint::text,
                              case when i <= 50 then 5 else 7 end, '0');
    exit when public.username_problem(v_name) is null
          and not exists (select 1 from public.profiles p where lower(p.username) = lower(v_name));
    if i > 200 then raise exception 'could not generate a unique username'; end if;
  end loop;
  return v_name;
end $$;
revoke execute on function public.generate_username() from public, anon, authenticated;

-- 2. Whether the user picked their username themselves. Existing accounts count as done (never forced).
alter table public.profiles add column username_chosen boolean not null default true;

-- 3. Backfill: one generated username per existing account that has none (one row at a time, so each check
--    sees the previous assignments).
do $$
declare r record;
begin
  for r in select id from public.profiles where username is null order by created_at loop
    update public.profiles set username = public.generate_username() where id = r.id;
  end loop;
end $$;

-- 4. Every account has a username from now on.
alter table public.profiles alter column username set not null;

-- 5. Sign-up: a generated placeholder, to be replaced on the Username Setup screen.
create or replace function public.handle_new_user() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  insert into public.profiles (id, display_name, username, username_chosen)
  values (
    new.id,
    coalesce(nullif(new.raw_user_meta_data ->> 'display_name', ''), 'Learner'),
    public.generate_username(),
    false
  );
  insert into public.user_settings (user_id) values (new.id);
  insert into public.streaks (user_id) values (new.id);
  return new;
end;
$$;

-- 6. Any change of username by the user (setup screen, Edit Profile, Community settings) counts as chosen.
create or replace function public.profiles_check_username() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if new.username is not null and (tg_op = 'INSERT' or new.username is distinct from old.username) then
    if public.username_problem(new.username) = 'reserved' then
      raise exception 'username_reserved' using errcode = '23514', hint = 'That username is reserved.';
    end if;
    if tg_op = 'UPDATE' then new.username_chosen := true; end if;
  end if;
  return new;
end;
$$;

-- 7. The Username Setup screen: validates and saves in one step.
--    Errors: invalid | reserved | taken. Returns {"ok": true, "username": ...}.
create or replace function public.choose_username(p_username text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_name text := btrim(coalesce(p_username, ''));
  v_problem text;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  if left(v_name, 1) = '@' then v_name := substr(v_name, 2); end if;
  v_problem := public.username_problem(v_name);
  if v_problem is not null then return public.community_err(v_problem); end if;
  if exists (select 1 from public.profiles where lower(username) = lower(v_name) and id <> v_me) then
    return public.community_err('taken');
  end if;
  begin
    update public.profiles set username = v_name, username_chosen = true where id = v_me;
  exception when unique_violation then
    return public.community_err('taken');
  end;
  if not found then return public.community_err('not_found'); end if;
  return jsonb_build_object('ok', true, 'username', v_name);
end $$;
revoke execute on function public.choose_username(text) from public, anon;
grant execute on function public.choose_username(text) to authenticated;

-- 8. The database refuses Community and learning-progress actions until a new account has chosen a username.
create or replace function public.community_require_user() returns uuid
language plpgsql stable security definer set search_path = '' as $$
begin
  if auth.uid() is null then
    raise exception 'not_authenticated' using errcode = '42501';
  end if;
  if not public.account_is_active(auth.uid()) then
    raise exception 'account_restricted' using errcode = '42501';
  end if;
  if exists (select 1 from public.profiles where id = auth.uid() and not username_chosen) then
    raise exception 'username_required' using errcode = '42501';
  end if;
  return auth.uid();
end;
$$;

create or replace function public.enforce_active_account() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  if auth.uid() is not null then
    if not public.account_is_active(auth.uid()) then
      raise exception 'account_restricted' using errcode = '42501';
    end if;
    -- Profile edits stay allowed: that's how the username gets chosen.
    if tg_table_name <> 'profiles'
       and exists (select 1 from public.profiles where id = auth.uid() and not username_chosen) then
      raise exception 'username_required' using errcode = '42501';
    end if;
  end if;
  return new;
end $$;

-- 9. The app's start-up check also says whether the username still has to be chosen.
create or replace function public.get_my_account_status() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := auth.uid();
  v_status text;
  v_mod public.account_moderation;
  v_last public.moderation_actions;
  v_appeal public.appeals;
  v_profile public.profiles;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  v_status := public.account_status(v_me);
  select * into v_mod from public.account_moderation where user_id = v_me;
  select * into v_last from public.moderation_actions
   where target_user_id = v_me and action in ('suspend', 'ban') order by created_at desc limit 1;
  select * into v_appeal from public.appeals where user_id = v_me order by created_at desc limit 1;
  select * into v_profile from public.profiles where id = v_me;
  return jsonb_build_object(
    'ok', true,
    'status', v_status,
    'role', coalesce(public.staff_role(v_me), 'learner'),
    'username', v_profile.username,
    'needs_username', coalesce(not v_profile.username_chosen, false),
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
