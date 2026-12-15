-- Community 1/3: unique usernames + Community profile settings.
-- Only touches public.profiles (new columns, username rule) and adds Community-only objects.
-- No rows are deleted or rewritten. Lessons, quizzes, recognition, XP, streaks and progress are untouched.

-- 1. Usernames: shown as typed (mixed case), unique ignoring case.
--    Uniqueness is already enforced by the existing index profiles_username_unique (lower(username)),
--    so 'Sima123' and 'sima123' can never both exist. Format: 3-20 characters, letters / digits / _,
--    starting with a letter. Every existing username already fits (checked before writing this).
do $$
begin
  if exists (select 1 from public.profiles where username is not null and username !~ '^[A-Za-z][A-Za-z0-9_]{2,19}$') then
    raise exception 'an existing username does not fit the new format; nothing changed';
  end if;
  if not exists (select 1 from pg_indexes where schemaname = 'public' and indexname = 'profiles_username_unique') then
    raise exception 'expected unique index profiles_username_unique (lower(username)) is missing';
  end if;
end $$;

alter table public.profiles drop constraint profiles_username_format;
alter table public.profiles add constraint profiles_username_format
  check (username is null or username ~ '^[A-Za-z][A-Za-z0-9_]{2,19}$');

-- 2. Reserved usernames (stored lowercase). Checked by a trigger whenever a username is set or changed,
--    so the existing Edit Profile save path is protected too. Existing usernames are never re-checked.
create table public.reserved_usernames (
  name text primary key check (name = lower(name)),
  match_kind text not null default 'exact' check (match_kind in ('exact', 'contains'))
);
alter table public.reserved_usernames enable row level security;
revoke all on public.reserved_usernames from anon, authenticated;

insert into public.reserved_usernames (name, match_kind) values
  ('admin', 'contains'), ('moderator', 'contains'), ('sawtakbeidak', 'contains'), ('sawtak_beidak', 'contains'),
  ('official', 'contains'), ('staff', 'contains'), ('supabase', 'contains'),
  ('sima', 'exact'), ('picochan', 'exact'), ('support', 'exact'), ('help', 'exact'), ('helpdesk', 'exact'),
  ('system', 'exact'), ('root', 'exact'), ('owner', 'exact'), ('team', 'exact'), ('community', 'exact'),
  ('security', 'exact'), ('null', 'exact'), ('undefined', 'exact'), ('anonymous', 'exact'), ('everyone', 'exact'),
  ('deleted', 'exact'), ('deleted_user', 'exact'), ('me', 'exact'), ('you', 'exact'), ('api', 'exact'),
  ('teacher', 'exact'), ('sawtak', 'exact'), ('beidak', 'exact');

create or replace function public.username_problem(p_username text)
returns text
language sql
stable
security definer
set search_path = ''
as $$
  select case
    when p_username is null then null
    when p_username !~ '^[A-Za-z][A-Za-z0-9_]{2,19}$' then 'invalid'
    when exists (select 1 from public.reserved_usernames r
                  where (r.match_kind = 'exact' and lower(p_username) = r.name)
                     or (r.match_kind = 'contains' and position(r.name in lower(p_username)) > 0)) then 'reserved'
    else null
  end;
$$;
revoke execute on function public.username_problem(text) from public, anon, authenticated;

create or replace function public.profiles_check_username()
returns trigger
language plpgsql
security definer
set search_path = ''
as $$
begin
  if new.username is not null and (tg_op = 'INSERT' or new.username is distinct from old.username) then
    if public.username_problem(new.username) = 'reserved' then
      raise exception 'username_reserved' using errcode = '23514', hint = 'That username is reserved.';
    end if;
  end if;
  return new;
end;
$$;
revoke execute on function public.profiles_check_username() from public, anon, authenticated;

create trigger profiles_check_username
  before insert or update of username on public.profiles
  for each row execute function public.profiles_check_username();

-- 3. Community profile settings (all optional; defaults keep current behaviour).
--    is_public (existing, default false) stays the "searchable profile" switch.
alter table public.profiles
  add column learning_interests text[] not null default '{}',
  add column show_in_suggestions boolean not null default true,
  add column allow_messages_from text not null default 'friends';

alter table public.profiles
  add constraint profiles_learning_interests_check check (
    cardinality(learning_interests) <= 8
    and learning_interests <@ array['alphabet', 'numbers', 'greetings', 'family', 'colors', 'daily_life',
                                    'emotions', 'games']::text[]),
  add constraint profiles_allow_messages_from_check check (allow_messages_from in ('friends', 'nobody'));

grant update (learning_interests, show_in_suggestions, allow_messages_from) on public.profiles to authenticated;

-- 4. Live availability check for the username field ("available" / "taken" / "invalid" / "reserved" / "yours").
create or replace function public.check_username_available(p_username text)
returns text
language plpgsql
stable
security definer
set search_path = ''
as $$
declare
  v_me uuid := auth.uid();
  v_name text := btrim(coalesce(p_username, ''));
  v_problem text;
  v_owner uuid;
begin
  if v_me is null then
    raise exception 'not_authenticated' using errcode = '42501';
  end if;
  if left(v_name, 1) = '@' then v_name := substr(v_name, 2); end if;
  v_problem := public.username_problem(v_name);
  select p.id into v_owner from public.profiles p where lower(p.username) = lower(v_name);
  if v_owner = v_me then return 'yours'; end if;
  if v_problem is not null then return v_problem; end if;
  if v_owner is not null then return 'taken'; end if;
  return 'available';
end;
$$;
revoke execute on function public.check_username_available(text) from public, anon;
grant execute on function public.check_username_available(text) to authenticated;
