-- Sign Universe (عالم الإشارات): a shared 3D sphere of Arabic names, each one signed letter by letter with the existing
-- Alphabet model (alphabet_v2_combined) before it appears.
--
-- New objects only. Nothing existing is changed or deleted.
--   sign_universe_entries   one row per user (PK user_id). Stable position from the user id (never moves when others join).
--   sign_universe_attempts  server-started signing attempts: the server decides which letters must be signed.
--   sign_universe_feed      one tiny row (a change number) per entry change, published to Realtime so open spheres
--                           refresh incrementally. It carries no names and no user ids.
-- Clients never read or write the tables directly (RLS on, no table grants); everything goes through the functions.
--
-- Evidence and its limits: the app reports, per letter, the model key / version, the recognised label and its confidence.
-- The server checks that the attempt is the user's own, unexpired and unused, that every label is exactly the expected
-- letter, that the model is the active Alphabet model, that every confidence is 0.6..1, and that the attempt took at least
-- one second per letter (each letter must be held for 1 s). This is a consistency check of client-side recognition, NOT
-- cryptographic proof that a person signed the name. No camera images or video are sent or stored.

-- ---------------------------------------------------------------------------------------------------------------------
-- Tables
-- ---------------------------------------------------------------------------------------------------------------------
create sequence if not exists public.sign_universe_change_seq;

create table if not exists public.sign_universe_entries (
  user_id         uuid primary key references public.profiles (id) on delete cascade,
  seq             bigint generated always as identity unique,
  display_name    text not null default '',
  normalized_name text not null default '',
  letters         text[] not null default '{}',
  status          text not null default 'active' check (status in ('active', 'removed', 'hidden')),
  is_public       boolean not null default true,
  verified_at     timestamptz,
  model_key       text,
  model_version   text,
  mean_confidence real,
  lat             double precision not null check (lat between -90 and 90),
  lon             double precision not null check (lon between -180 and 180),
  tile            smallint not null check (tile between 0 and 287),
  change_seq      bigint not null default nextval('public.sign_universe_change_seq'),
  hidden_reason   text,
  created_at      timestamptz not null default now(),
  updated_at      timestamptz not null default now(),
  constraint sign_universe_active_has_name check (
    status <> 'active' or (char_length(display_name) between 1 and 40 and verified_at is not null and cardinality(letters) between 2 and 16))
);
comment on table public.sign_universe_entries is
  'Sign Universe: one Arabic display name per user, verified letter by letter with alphabet_v2_combined (client-side recognition, server consistency checks).';

create index if not exists sign_universe_visible_seq on public.sign_universe_entries (seq) where status = 'active' and is_public;
create index if not exists sign_universe_visible_tile on public.sign_universe_entries (tile, seq) where status = 'active' and is_public;
create index if not exists sign_universe_change on public.sign_universe_entries (change_seq);

create table if not exists public.sign_universe_attempts (
  id              uuid primary key default gen_random_uuid(),
  user_id         uuid not null references public.profiles (id) on delete cascade,
  display_name    text not null,
  normalized_name text not null,
  letters         text[] not null,
  is_public       boolean not null default true,
  model_key       text not null,
  model_version   text not null,
  status          text not null default 'active' check (status in ('active', 'submitted', 'expired')),
  started_at      timestamptz not null default now(),
  expires_at      timestamptz not null default now() + interval '30 minutes'
);
create index if not exists sign_universe_attempts_user on public.sign_universe_attempts (user_id, started_at desc);

create table if not exists public.sign_universe_feed (
  seq        bigint primary key,
  created_at timestamptz not null default now()
);

alter table public.sign_universe_entries enable row level security;
alter table public.sign_universe_attempts enable row level security;
alter table public.sign_universe_feed enable row level security;
revoke all on public.sign_universe_entries, public.sign_universe_attempts, public.sign_universe_feed from anon, authenticated;
-- The feed holds only change numbers; signed-in users may read it (Realtime checks this policy for every row).
grant select on public.sign_universe_feed to authenticated;
create policy sign_universe_feed_read on public.sign_universe_feed for select to authenticated using (true);
revoke all on sequence public.sign_universe_change_seq from anon, authenticated;

do $$
begin
  if exists (select 1 from pg_publication where pubname = 'supabase_realtime')
     and not exists (select 1 from pg_publication_tables where pubname = 'supabase_realtime' and schemaname = 'public' and tablename = 'sign_universe_feed') then
    alter publication supabase_realtime add table public.sign_universe_feed;
  end if;
end $$;

-- Every insert / update gets a new change number and one feed row.
create or replace function public.sign_universe_touch() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  new.change_seq := nextval('public.sign_universe_change_seq');
  new.updated_at := now();
  return new;
end $$;

create or replace function public.sign_universe_publish() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
  -- One tiny row per change (a number and a time). Old rows are harmless; they can be pruned by hand if ever needed.
  insert into public.sign_universe_feed (seq) values (new.change_seq) on conflict do nothing;
  return null;
end $$;

create trigger sign_universe_touch before insert or update on public.sign_universe_entries
  for each row execute function public.sign_universe_touch();
create trigger sign_universe_publish after insert or update on public.sign_universe_entries
  for each row execute function public.sign_universe_publish();

-- ---------------------------------------------------------------------------------------------------------------------
-- Name rules (mirrored by the app's ArabicNameSpeller; the server's answer is the one that counts)
-- ---------------------------------------------------------------------------------------------------------------------
-- Spelling units = the Alphabet model's 31 class ids. ل immediately followed by ا is ONE unit, 'la' (لا has its own
-- sign). ال is NOT turned into 'al' (in names like الياس it is not the article): it is signed ا then ل.
-- Diacritics (U+064B..U+0652, U+0670) and tatweel (U+0640) may be written and are kept in the display name, but are not
-- signed. أ إ آ ٱ ء ئ ؤ ى and Persian letters have no class in the model: such names are refused with a suggested
-- spelling where a common one exists (أ إ آ ٱ -> ا, ى -> ي, ی -> ي, ک -> ك). The name is never changed silently.
create or replace function public.sign_universe_letters(p_name text) returns jsonb
language plpgsql immutable set search_path = '' as $$
declare
  v_name text; v_plain text := ''; v_letters text[] := '{}'; v_bad text := ''; v_fix text := ''; v_fixable boolean := true;
  c text; nxt text; i int; n int; v_unit text;
  v_supported constant text := 'ابتثجحخدذرزسشصضطظعغفقكلمنهوية';
  v_ids constant text[] := array['aleff','bb','taa','thaa','jeem','haa','khaa','dal','thal','ra','zay','seen','sheen','saad','dhad',
                                 'ta','dha','ain','ghain','fa','gaaf','kaaf','laam','meem','nun','ha','waw','ya','toot'];
  v_unsupported constant text := 'أإآٱءئؤىپچژگکی';
begin
  if p_name is null then return jsonb_build_object('ok', false, 'error', 'empty'); end if;
  v_name := normalize(p_name, NFC);
  v_name := regexp_replace(v_name, '[ \t\n\r\u000b\f‌‍‎‏]+', ' ', 'g');
  v_name := btrim(v_name);
  if v_name = '' then return jsonb_build_object('ok', false, 'error', 'empty'); end if;
  if char_length(v_name) > 40 then return jsonb_build_object('ok', false, 'error', 'too_long', 'name', v_name); end if;

  n := char_length(v_name);
  -- Characters: Arabic letters, diacritics, tatweel and single spaces only.
  for i in 1 .. n loop
    c := substr(v_name, i, 1);
    if c = ' ' or c = 'ـ' or c ~ '[ً-ْٰ]' then continue; end if;
    if strpos(v_supported, c) = 0 and strpos(v_unsupported, c) = 0 then
      return jsonb_build_object('ok', false, 'error', 'invalid_characters', 'name', v_name);
    end if;
  end loop;
  if (char_length(v_name) - char_length(replace(v_name, ' ', ''))) > 2 then
    return jsonb_build_object('ok', false, 'error', 'too_many_words', 'name', v_name);
  end if;

  -- Plain spelling: no diacritics, no tatweel.
  v_plain := regexp_replace(v_name, '[ً-ْٰـ]', '', 'g');
  if replace(v_plain, ' ', '') = '' then return jsonb_build_object('ok', false, 'error', 'empty'); end if;

  -- Unsupported letters -> refuse, with a suggestion when every one of them has a common plain spelling.
  for i in 1 .. char_length(v_name) loop
    c := substr(v_name, i, 1);
    if strpos(v_unsupported, c) > 0 then
      if strpos(v_bad, c) = 0 then v_bad := v_bad || c; end if;
      v_fix := v_fix || case when c in ('أ','إ','آ','ٱ') then 'ا' when c in ('ى','ی') then 'ي' when c = 'ک' then 'ك' else '' end;
      if c not in ('أ','إ','آ','ٱ','ى','ی','ک') then v_fixable := false; end if;
    else
      v_fix := v_fix || c;
    end if;
  end loop;
  if v_bad <> '' then
    return jsonb_build_object('ok', false, 'error', 'unsupported_letters', 'name', v_name, 'unsupported', v_bad,
                              'suggestion', case when v_fixable then v_fix end);
  end if;

  -- Units.
  n := char_length(v_plain);
  i := 1;
  while i <= n loop
    c := substr(v_plain, i, 1);
    if c = ' ' then i := i + 1; continue; end if;
    nxt := case when i < n then substr(v_plain, i + 1, 1) else '' end;
    if c = 'ل' and nxt = 'ا' then v_unit := 'la'; i := i + 2;
    else v_unit := v_ids[strpos(v_supported, c)]; i := i + 1;
    end if;
    v_letters := v_letters || v_unit;
  end loop;

  if cardinality(v_letters) < 2 then return jsonb_build_object('ok', false, 'error', 'too_short', 'name', v_name); end if;
  if cardinality(v_letters) > 16 then return jsonb_build_object('ok', false, 'error', 'too_long', 'name', v_name); end if;
  return jsonb_build_object('ok', true, 'name', v_name, 'normalized', v_plain, 'letters', to_jsonb(v_letters));
end $$;

-- Stable position from the user id alone (the app's UniversePlacement does the same): uniform over the band
-- -70°..70° latitude (names near the poles are hard to read). Tile = 15° latitude band x 15° longitude sector.
create or replace function public.sign_universe_position(p_user uuid) returns jsonb
language plpgsql immutable set search_path = '' as $$
declare h bytea := decode(md5('sign-universe:' || p_user::text), 'hex'); u double precision; v double precision;
        lat double precision; lon double precision;
begin
  u := (get_byte(h, 0)::bigint * 16777216 + get_byte(h, 1) * 65536 + get_byte(h, 2) * 256 + get_byte(h, 3)) / 4294967296.0;
  v := (get_byte(h, 4)::bigint * 16777216 + get_byte(h, 5) * 65536 + get_byte(h, 6) * 256 + get_byte(h, 7)) / 4294967296.0;
  lat := degrees(asin((1 - 2 * u) * sin(radians(70))));
  lon := v * 360 - 180;
  return jsonb_build_object('lat', lat, 'lon', lon,
    'tile', least(11, floor((lat + 90) / 15))::int * 24 + least(23, floor((lon + 180) / 15))::int);
end $$;

-- Visible to p_viewer: active, public (or the viewer's own), owner not banned / suspended, no block either way.
create or replace function public.sign_universe_visible(p_owner uuid, p_status text, p_public boolean, p_viewer uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select p_status = 'active'
     and (p_public or p_owner = p_viewer)
     and public.account_status(p_owner) = 'active'
     and (p_viewer is null or p_owner = p_viewer or not exists (
           select 1 from public.user_blocks b
            where (b.blocker_id = p_viewer and b.blocked_id = p_owner) or (b.blocker_id = p_owner and b.blocked_id = p_viewer)))
$$;

create or replace function public.sign_universe_item(e public.sign_universe_entries, p_viewer uuid) returns jsonb
language sql stable set search_path = '' as $$
  select jsonb_build_object('seq', e.seq, 'user_id', e.user_id, 'name', e.display_name, 'lat', e.lat, 'lon', e.lon,
                            'tile', e.tile, 'me', e.user_id = p_viewer, 'change_seq', e.change_seq)
$$;

-- ---------------------------------------------------------------------------------------------------------------------
-- Reading
-- ---------------------------------------------------------------------------------------------------------------------
-- Totals for the whole sphere: visible count, per-tile counts (for the distant view's points), the newest change number.
create or replace function public.sign_universe_overview() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_tiles jsonb; v_total int; v_mine jsonb;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  select coalesce(jsonb_agg(jsonb_build_object('t', tile, 'n', n) order by tile), '[]'::jsonb), coalesce(sum(n), 0)
    into v_tiles, v_total
    from (select e.tile, count(*)::int n from public.sign_universe_entries e
           where e.status = 'active' and (e.is_public or e.user_id = v_me)
             and public.sign_universe_visible(e.user_id, e.status, e.is_public, v_me)
           group by e.tile) t;
  select public.sign_universe_item(e, v_me) into v_mine from public.sign_universe_entries e where e.user_id = v_me and e.status = 'active';
  return jsonb_build_object('ok', true, 'total', v_total, 'tiles', v_tiles, 'mine', v_mine,
    'change_seq', coalesce((select max(change_seq) from public.sign_universe_entries), 0));
end $$;

-- A page of visible names in join order (keyset: pass the last seq). Optional tile filter for the close view.
create or replace function public.sign_universe_list(p_after_seq bigint default 0, p_limit int default 500, p_tiles smallint[] default null)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_limit int := least(greatest(coalesce(p_limit, 500), 1), 1000); v_items jsonb; v_last bigint; v_count int;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  if p_tiles is not null and cardinality(p_tiles) > 64 then raise exception 'too_many_tiles' using errcode = '22023'; end if;
  select coalesce(jsonb_agg(public.sign_universe_item(e, v_me) order by e.seq), '[]'::jsonb), max(e.seq), count(*)
    into v_items, v_last, v_count
    from (select x.user_id from public.sign_universe_entries x
           where x.seq > coalesce(p_after_seq, 0) and x.status = 'active' and (x.is_public or x.user_id = v_me)
             and (p_tiles is null or x.tile = any (p_tiles))
             and public.sign_universe_visible(x.user_id, x.status, x.is_public, v_me)
           order by x.seq limit v_limit) k
    join public.sign_universe_entries e on e.user_id = k.user_id;
  return jsonb_build_object('ok', true, 'items', v_items, 'next_after', coalesce(v_last, p_after_seq, 0), 'has_more', v_count = v_limit);
end $$;

-- Entries changed after p_after_change (Realtime tells the app that something changed; this says what).
-- Rows the viewer may not see (removed, hidden, private, blocked) come back as {user_id, visible:false} without a name.
create or replace function public.sign_universe_changes(p_after_change bigint, p_limit int default 200) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_limit int := least(greatest(coalesce(p_limit, 200), 1), 500); v_items jsonb; v_last bigint; v_count int;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  select coalesce(jsonb_agg(case when public.sign_universe_visible(e.user_id, e.status, e.is_public, v_me)
                                 then public.sign_universe_item(e, v_me) || '{"visible": true}'
                                 else jsonb_build_object('user_id', e.user_id, 'visible', false, 'change_seq', e.change_seq) end
                            order by e.change_seq), '[]'::jsonb), max(e.change_seq), count(*)
    into v_items, v_last, v_count
    from (select x.user_id from public.sign_universe_entries x where x.change_seq > coalesce(p_after_change, 0)
           order by x.change_seq limit v_limit) k
    join public.sign_universe_entries e on e.user_id = k.user_id;
  return jsonb_build_object('ok', true, 'items', v_items, 'next_after', coalesce(v_last, p_after_change, 0), 'has_more', v_count = v_limit);
end $$;

-- One visible entry with its letters (for Sima's playback).
create or replace function public.sign_universe_get(p_user uuid) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); e public.sign_universe_entries%rowtype;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  select * into e from public.sign_universe_entries where user_id = p_user;
  if not found or not public.sign_universe_visible(e.user_id, e.status, e.is_public, v_me) then
    return jsonb_build_object('ok', false, 'error', 'not_found');
  end if;
  return jsonb_build_object('ok', true, 'entry', public.sign_universe_item(e, v_me) || jsonb_build_object('letters', to_jsonb(e.letters)));
end $$;

-- My own entry, whatever its state.
create or replace function public.sign_universe_mine() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); e public.sign_universe_entries%rowtype;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  select * into e from public.sign_universe_entries where user_id = v_me;
  if not found or e.status = 'removed' then return jsonb_build_object('ok', true, 'joined', false); end if;
  return jsonb_build_object('ok', true, 'joined', e.status = 'active', 'hidden_by_moderator', e.status = 'hidden',
    'entry', public.sign_universe_item(e, v_me) || jsonb_build_object('letters', to_jsonb(e.letters), 'is_public', e.is_public,
             'verified_at', e.verified_at));
end $$;

-- ---------------------------------------------------------------------------------------------------------------------
-- Joining
-- ---------------------------------------------------------------------------------------------------------------------
create or replace function public.sign_universe_start(p_display_name text, p_public boolean default true) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_check jsonb; v_version text; v_id uuid; v_letters text[];
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  if not public.account_is_active(v_me) then return jsonb_build_object('ok', false, 'error', 'account_restricted'); end if;
  if exists (select 1 from public.sign_universe_entries where user_id = v_me and status = 'hidden') then
    return jsonb_build_object('ok', false, 'error', 'hidden_by_moderator');
  end if;
  if (select count(*) from public.sign_universe_attempts where user_id = v_me and started_at > now() - interval '1 hour') >= 20 then
    return jsonb_build_object('ok', false, 'error', 'rate_limited');
  end if;
  v_check := public.sign_universe_letters(p_display_name);
  if not (v_check ->> 'ok')::boolean then return v_check; end if;
  select version into v_version from public.recognition_models where key = 'alphabet_v2_combined' and is_active;
  if v_version is null then return jsonb_build_object('ok', false, 'error', 'model_unavailable'); end if;

  update public.sign_universe_attempts set status = 'expired' where user_id = v_me and status = 'active';
  select array_agg(x order by o) into v_letters from jsonb_array_elements_text(v_check -> 'letters') with ordinality t(x, o);
  insert into public.sign_universe_attempts (user_id, display_name, normalized_name, letters, is_public, model_key, model_version)
  values (v_me, v_check ->> 'name', v_check ->> 'normalized', v_letters, coalesce(p_public, true), 'alphabet_v2_combined', v_version)
  returning id into v_id;
  return jsonb_build_object('ok', true, 'attempt_id', v_id, 'name', v_check ->> 'name', 'letters', v_check -> 'letters',
                            'model_key', 'alphabet_v2_combined', 'model_version', v_version);
end $$;

-- p_results: [{"i":0,"label":"nun","model_key":"alphabet_v2_combined","model_version":"1.0.0","confidence":0.93}, ...]
create or replace function public.sign_universe_submit(p_attempt uuid, p_results jsonb) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); a public.sign_universe_attempts%rowtype; v_n int; v_item jsonb; v_i int; v_conf numeric;
        v_sum numeric := 0; v_pos jsonb; e public.sign_universe_entries%rowtype;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  if not public.account_is_active(v_me) then return jsonb_build_object('ok', false, 'error', 'account_restricted'); end if;
  select * into a from public.sign_universe_attempts where id = p_attempt and user_id = v_me for update;
  if not found then return jsonb_build_object('ok', false, 'error', 'attempt_not_found'); end if;
  if a.status <> 'active' then return jsonb_build_object('ok', false, 'error', 'attempt_closed'); end if;
  if now() > a.expires_at then
    update public.sign_universe_attempts set status = 'expired' where id = a.id;
    return jsonb_build_object('ok', false, 'error', 'attempt_expired');
  end if;
  if exists (select 1 from public.sign_universe_entries where user_id = v_me and status = 'hidden') then
    return jsonb_build_object('ok', false, 'error', 'hidden_by_moderator');
  end if;
  v_n := cardinality(a.letters);
  if p_results is null or jsonb_typeof(p_results) <> 'array' or jsonb_array_length(p_results) <> v_n then
    return jsonb_build_object('ok', false, 'error', 'letters_incomplete');
  end if;
  for v_i in 0 .. v_n - 1 loop
    v_item := p_results -> v_i;
    if coalesce((v_item ->> 'i')::int, -1) <> v_i or v_item ->> 'label' is distinct from a.letters[v_i + 1] then
      return jsonb_build_object('ok', false, 'error', 'wrong_letter', 'index', v_i);
    end if;
    if v_item ->> 'model_key' is distinct from a.model_key or v_item ->> 'model_version' is distinct from a.model_version
       or not exists (select 1 from public.recognition_models where key = a.model_key and version = a.model_version and is_active) then
      return jsonb_build_object('ok', false, 'error', 'wrong_model', 'index', v_i);
    end if;
    begin v_conf := (v_item ->> 'confidence')::numeric; exception when others then v_conf := null; end;
    if v_conf is null or v_conf < 0.6 or v_conf > 1 then
      return jsonb_build_object('ok', false, 'error', 'low_confidence', 'index', v_i);
    end if;
    v_sum := v_sum + v_conf;
  end loop;
  if extract(epoch from now() - a.started_at) < v_n * 1.0 then
    return jsonb_build_object('ok', false, 'error', 'too_fast');
  end if;

  update public.sign_universe_attempts set status = 'submitted' where id = a.id;
  v_pos := public.sign_universe_position(v_me);
  insert into public.sign_universe_entries as t (user_id, display_name, normalized_name, letters, status, is_public, verified_at,
                                                 model_key, model_version, mean_confidence, lat, lon, tile)
  values (v_me, a.display_name, a.normalized_name, a.letters, 'active', a.is_public, now(), a.model_key, a.model_version,
          round(v_sum / v_n, 4), (v_pos ->> 'lat')::float8, (v_pos ->> 'lon')::float8, (v_pos ->> 'tile')::smallint)
  on conflict (user_id) do update set display_name = excluded.display_name, normalized_name = excluded.normalized_name,
        letters = excluded.letters, status = 'active', is_public = excluded.is_public, verified_at = excluded.verified_at,
        model_key = excluded.model_key, model_version = excluded.model_version, mean_confidence = excluded.mean_confidence
  returning * into e;
  return jsonb_build_object('ok', true, 'entry', public.sign_universe_item(e, v_me) || jsonb_build_object('letters', to_jsonb(e.letters), 'is_public', e.is_public));
end $$;

create or replace function public.sign_universe_set_public(p_public boolean) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := auth.uid();
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  update public.sign_universe_entries set is_public = coalesce(p_public, true) where user_id = v_me and status <> 'removed';
  if not found then return jsonb_build_object('ok', false, 'error', 'not_joined'); end if;
  return jsonb_build_object('ok', true, 'is_public', coalesce(p_public, true));
end $$;

-- Removes my name from the universe (the account, XP and progress are untouched). The row stays as an empty
-- placeholder so the open spheres learn about the removal; joining again keeps the same place.
create or replace function public.sign_universe_remove() returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := auth.uid();
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  update public.sign_universe_entries
     set status = case when status = 'hidden' then 'hidden' else 'removed' end,
         display_name = '', normalized_name = '', letters = '{}', verified_at = null, mean_confidence = null
   where user_id = v_me and status <> 'removed';
  return jsonb_build_object('ok', true);
end $$;

-- Staff: hide / restore a name (audited).
create or replace function public.admin_sign_universe_hide(p_user uuid, p_hide boolean, p_reason text) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare e public.sign_universe_entries%rowtype;
begin
  perform public.require_staff('admin');
  select * into e from public.sign_universe_entries where user_id = p_user for update;
  if not found then return jsonb_build_object('ok', false, 'error', 'not_found'); end if;
  if p_hide then
    update public.sign_universe_entries set status = 'hidden', hidden_reason = left(p_reason, 300) where user_id = p_user;
  elsif e.status = 'hidden' then
    update public.sign_universe_entries
       set status = case when e.verified_at is not null and e.display_name <> '' then 'active' else 'removed' end, hidden_reason = null
     where user_id = p_user;
  end if;
  perform public.admin_audit(case when p_hide then 'sign_universe_hide' else 'sign_universe_restore' end, 'user', p_user::text,
                             left(p_reason, 300), jsonb_build_object('status', e.status, 'name', e.display_name), null);
  return jsonb_build_object('ok', true);
end $$;

-- ---------------------------------------------------------------------------------------------------------------------
-- Permissions
-- ---------------------------------------------------------------------------------------------------------------------
revoke all on function public.sign_universe_touch(), public.sign_universe_publish(),
  public.sign_universe_visible(uuid, text, boolean, uuid), public.sign_universe_item(public.sign_universe_entries, uuid),
  public.sign_universe_position(uuid) from public, anon, authenticated;
revoke all on function public.sign_universe_letters(text), public.sign_universe_overview(),
  public.sign_universe_list(bigint, int, smallint[]), public.sign_universe_changes(bigint, int), public.sign_universe_get(uuid),
  public.sign_universe_mine(), public.sign_universe_start(text, boolean), public.sign_universe_submit(uuid, jsonb),
  public.sign_universe_set_public(boolean), public.sign_universe_remove(), public.admin_sign_universe_hide(uuid, boolean, text)
  from public, anon;
grant execute on function public.sign_universe_letters(text), public.sign_universe_overview(),
  public.sign_universe_list(bigint, int, smallint[]), public.sign_universe_changes(bigint, int), public.sign_universe_get(uuid),
  public.sign_universe_mine(), public.sign_universe_start(text, boolean), public.sign_universe_submit(uuid, jsonb),
  public.sign_universe_set_public(boolean), public.sign_universe_remove(), public.admin_sign_universe_hide(uuid, boolean, text)
  to authenticated;
