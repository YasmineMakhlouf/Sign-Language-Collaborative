-- Sign Universe: extra names added by the app OWNER (additive; applies after sign_universe 20261116115251).
--
--  • Every account (learner, admin and the owner) keeps exactly ONE personal entry (sign_universe_entries, primary key
--    user_id — unchanged), verified by signing every letter with the Alphabet model.
--  • Only the OWNER may add any number of extra names, in a SEPARATE table, sign_universe_curated, without camera
--    verification. Authorization reuses the existing role system: public.require_staff('owner') (profiles.role = 'owner').
--    That role is held by exactly one account (unique index profiles_single_owner) and cannot be changed from the app
--    (trigger profiles_protect_role). Admins are refused unless the owner decides otherwise later. No e-mail checks.
--    These rows have no user id, are returned with kind = 'curated' and are never "me", never "verified", and never linked to an account, so they cannot pass for a
--    real user's personal name. The app labels them "اسم أضافه فريق عالم الإشارات".
--  • Curated names share the personal entries' seq numbering (one keyset for paging) and change numbering + feed trigger
--    (Realtime), and get a stable place from md5('sign-universe:curated:' || id).
--  • The reading functions are replaced with versions that return both kinds; their signatures are unchanged and every
--    item gains "id" and "kind". Existing rows are not touched. No DROP / DELETE statements.

-- ---------------------------------------------------------------------------------------------------------------------
-- Table
-- ---------------------------------------------------------------------------------------------------------------------
create table if not exists public.sign_universe_curated (
  id              uuid primary key default gen_random_uuid(),
  seq             bigint not null unique default nextval('public.sign_universe_entries_seq_seq'),
  created_by      uuid references public.profiles (id) on delete set null,
  updated_by      uuid references public.profiles (id) on delete set null,
  display_name    text not null default '',
  normalized_name text not null default '',
  letters         text[] not null default '{}',
  status          text not null default 'active' check (status in ('active', 'hidden', 'removed')),
  lat             double precision not null check (lat between -90 and 90),
  lon             double precision not null check (lon between -180 and 180),
  tile            smallint not null check (tile between 0 and 287),
  change_seq      bigint not null default nextval('public.sign_universe_change_seq'),
  created_at      timestamptz not null default now(),
  updated_at      timestamptz not null default now(),
  constraint sign_universe_curated_has_name check (
    status = 'removed' or (char_length(display_name) between 1 and 40 and cardinality(letters) between 2 and 16))
);
comment on table public.sign_universe_curated is
  'Sign Universe names added by the app owner (no camera verification, not linked to any account; shown as kind=curated).';

create index if not exists sign_universe_curated_visible_seq on public.sign_universe_curated (seq) where status = 'active';
create index if not exists sign_universe_curated_visible_tile on public.sign_universe_curated (tile, seq) where status = 'active';
create index if not exists sign_universe_curated_change on public.sign_universe_curated (change_seq);

alter table public.sign_universe_curated enable row level security;
revoke all on public.sign_universe_curated from anon, authenticated;

-- Same change number + Realtime feed row as personal entries.
create trigger sign_universe_curated_touch before insert or update on public.sign_universe_curated
  for each row execute function public.sign_universe_touch();
create trigger sign_universe_curated_publish after insert or update on public.sign_universe_curated
  for each row execute function public.sign_universe_publish();

-- ---------------------------------------------------------------------------------------------------------------------
-- Items
-- ---------------------------------------------------------------------------------------------------------------------
-- Place on the sphere from any seed (same formula as sign_universe_position).
create or replace function public.sign_universe_position_seed(p_seed text) returns jsonb
language plpgsql immutable set search_path = '' as $$
declare h bytea := decode(md5(p_seed), 'hex'); u double precision; v double precision; lat double precision; lon double precision;
begin
  u := (get_byte(h, 0)::bigint * 16777216 + get_byte(h, 1) * 65536 + get_byte(h, 2) * 256 + get_byte(h, 3)) / 4294967296.0;
  v := (get_byte(h, 4)::bigint * 16777216 + get_byte(h, 5) * 65536 + get_byte(h, 6) * 256 + get_byte(h, 7)) / 4294967296.0;
  lat := degrees(asin((1 - 2 * u) * sin(radians(70))));
  lon := v * 360 - 180;
  return jsonb_build_object('lat', lat, 'lon', lon,
    'tile', least(11, floor((lat + 90) / 15))::int * 24 + least(23, floor((lon + 180) / 15))::int);
end $$;

-- Personal item: now also "id" (= the user id) and "kind" = 'personal'.
create or replace function public.sign_universe_item(e public.sign_universe_entries, p_viewer uuid) returns jsonb
language sql stable set search_path = '' as $$
  select jsonb_build_object('seq', e.seq, 'id', e.user_id::text, 'kind', 'personal', 'user_id', e.user_id, 'name', e.display_name,
                            'lat', e.lat, 'lon', e.lon, 'tile', e.tile, 'me', e.user_id = p_viewer, 'change_seq', e.change_seq)
$$;

-- Curated item: no user id, never "me".
create or replace function public.sign_universe_curated_item(c public.sign_universe_curated) returns jsonb
language sql stable set search_path = '' as $$
  select jsonb_build_object('seq', c.seq, 'id', c.id::text, 'kind', 'curated', 'user_id', null, 'name', c.display_name,
                            'lat', c.lat, 'lon', c.lon, 'tile', c.tile, 'me', false, 'change_seq', c.change_seq)
$$;

-- ---------------------------------------------------------------------------------------------------------------------
-- Reading (same signatures; both kinds)
-- ---------------------------------------------------------------------------------------------------------------------
create or replace function public.sign_universe_overview() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_tiles jsonb; v_total int; v_mine jsonb;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  select coalesce(jsonb_agg(jsonb_build_object('t', tile, 'n', n) order by tile), '[]'::jsonb), coalesce(sum(n), 0)
    into v_tiles, v_total
    from (select u.tile, count(*)::int n from (
            select e.tile from public.sign_universe_entries e
             where e.status = 'active' and (e.is_public or e.user_id = v_me)
               and public.sign_universe_visible(e.user_id, e.status, e.is_public, v_me)
            union all
            select c.tile from public.sign_universe_curated c where c.status = 'active') u
          group by u.tile) t;
  select public.sign_universe_item(e, v_me) into v_mine from public.sign_universe_entries e where e.user_id = v_me and e.status = 'active';
  return jsonb_build_object('ok', true, 'total', v_total, 'tiles', v_tiles, 'mine', v_mine,
    'change_seq', greatest(coalesce((select max(change_seq) from public.sign_universe_entries), 0),
                           coalesce((select max(change_seq) from public.sign_universe_curated), 0)));
end $$;

create or replace function public.sign_universe_list(p_after_seq bigint default 0, p_limit int default 500, p_tiles smallint[] default null)
returns jsonb language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_limit int := least(greatest(coalesce(p_limit, 500), 1), 1000); v_items jsonb; v_last bigint; v_count int;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  if p_tiles is not null and cardinality(p_tiles) > 64 then raise exception 'too_many_tiles' using errcode = '22023'; end if;
  select coalesce(jsonb_agg(u.item order by u.s), '[]'::jsonb), max(u.s), count(*)
    into v_items, v_last, v_count
    from (select x.s, x.item from (
            (select e.seq s, public.sign_universe_item(e, v_me) item from public.sign_universe_entries e
              where e.seq > coalesce(p_after_seq, 0) and e.status = 'active' and (e.is_public or e.user_id = v_me)
                and (p_tiles is null or e.tile = any (p_tiles))
                and public.sign_universe_visible(e.user_id, e.status, e.is_public, v_me)
              order by e.seq limit v_limit)
            union all
            (select c.seq, public.sign_universe_curated_item(c) from public.sign_universe_curated c
              where c.seq > coalesce(p_after_seq, 0) and c.status = 'active' and (p_tiles is null or c.tile = any (p_tiles))
              order by c.seq limit v_limit)) x
          order by x.s limit v_limit) u;
  return jsonb_build_object('ok', true, 'items', v_items, 'next_after', coalesce(v_last, p_after_seq, 0), 'has_more', v_count = v_limit);
end $$;

-- Changes of both kinds after p_after_change. Rows the viewer may not see come back as {id, kind, visible:false}.
create or replace function public.sign_universe_changes(p_after_change bigint, p_limit int default 200) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_limit int := least(greatest(coalesce(p_limit, 200), 1), 500); v_items jsonb; v_last bigint; v_count int;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  select coalesce(jsonb_agg(u.item order by u.cs), '[]'::jsonb), max(u.cs), count(*)
    into v_items, v_last, v_count
    from (select x.cs, x.item from (
            (select e.change_seq cs,
                    case when public.sign_universe_visible(e.user_id, e.status, e.is_public, v_me)
                         then public.sign_universe_item(e, v_me) || '{"visible": true}'
                         else jsonb_build_object('id', e.user_id::text, 'kind', 'personal', 'user_id', e.user_id, 'visible', false,
                                                 'change_seq', e.change_seq) end item
               from public.sign_universe_entries e where e.change_seq > coalesce(p_after_change, 0)
              order by e.change_seq limit v_limit)
            union all
            (select c.change_seq,
                    case when c.status = 'active' then public.sign_universe_curated_item(c) || '{"visible": true}'
                         else jsonb_build_object('id', c.id::text, 'kind', 'curated', 'visible', false, 'change_seq', c.change_seq) end
               from public.sign_universe_curated c where c.change_seq > coalesce(p_after_change, 0)
              order by c.change_seq limit v_limit)) x
          order by x.cs limit v_limit) u;
  return jsonb_build_object('ok', true, 'items', v_items, 'next_after', coalesce(v_last, p_after_change, 0), 'has_more', v_count = v_limit);
end $$;

-- One visible curated name with its letters (for Sima's playback).
create or replace function public.sign_universe_get_curated(p_id uuid) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); c public.sign_universe_curated%rowtype;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  select * into c from public.sign_universe_curated where id = p_id and status = 'active';
  if not found then return jsonb_build_object('ok', false, 'error', 'not_found'); end if;
  return jsonb_build_object('ok', true, 'entry', public.sign_universe_curated_item(c) || jsonb_build_object('letters', to_jsonb(c.letters)));
end $$;

-- My own entry, whatever its state; now also whether I may manage extra names (owner only). The app shows
-- "إدارة الأسماء" only then; the management functions check it again themselves.
create or replace function public.sign_universe_mine() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); e public.sign_universe_entries%rowtype; v_admin boolean;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  v_admin := public.staff_role(v_me) = 'owner';
  select * into e from public.sign_universe_entries where user_id = v_me;
  if not found or e.status = 'removed' then return jsonb_build_object('ok', true, 'joined', false, 'can_manage_names', v_admin); end if;
  return jsonb_build_object('ok', true, 'joined', e.status = 'active', 'hidden_by_moderator', e.status = 'hidden', 'can_manage_names', v_admin,
    'entry', public.sign_universe_item(e, v_me) || jsonb_build_object('letters', to_jsonb(e.letters), 'is_public', e.is_public,
             'verified_at', e.verified_at));
end $$;

-- ---------------------------------------------------------------------------------------------------------------------
-- Owner: manage extra names (every call checks require_staff('owner') and is audited)
-- ---------------------------------------------------------------------------------------------------------------------
create or replace function public.admin_sign_universe_names(p_after_seq bigint default 0, p_limit int default 100) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_limit int := least(greatest(coalesce(p_limit, 100), 1), 500); v_items jsonb; v_last bigint; v_count int;
begin
  perform public.require_staff('owner');
  select coalesce(jsonb_agg(jsonb_build_object('id', c.id, 'seq', c.seq, 'name', c.display_name, 'status', c.status,
                                               'letters', to_jsonb(c.letters), 'created_at', c.created_at, 'updated_at', c.updated_at)
                            order by c.seq), '[]'::jsonb), max(c.seq), count(*)
    into v_items, v_last, v_count
    from (select * from public.sign_universe_curated x where x.seq > coalesce(p_after_seq, 0) and x.status <> 'removed'
           order by x.seq limit v_limit) c;
  return jsonb_build_object('ok', true, 'items', v_items, 'next_after', coalesce(v_last, p_after_seq, 0), 'has_more', v_count = v_limit,
    'total', (select count(*) from public.sign_universe_curated where status <> 'removed'));
end $$;

-- Add (p_id null) or rename (p_id given) an extra name. The name follows the same rules as personal names, so Sima can
-- fingerspell it.
create or replace function public.admin_sign_universe_name_save(p_id uuid, p_display_name text) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_admin uuid := public.require_staff('owner'); v_check jsonb; v_letters text[]; v_id uuid; v_pos jsonb;
        c public.sign_universe_curated%rowtype; v_old text;
begin
  v_check := public.sign_universe_letters(p_display_name);
  if not (v_check ->> 'ok')::boolean then return v_check; end if;
  select array_agg(x order by o) into v_letters from jsonb_array_elements_text(v_check -> 'letters') with ordinality t(x, o);
  if p_id is null then
    v_id := gen_random_uuid();
    v_pos := public.sign_universe_position_seed('sign-universe:curated:' || v_id::text);
    insert into public.sign_universe_curated (id, created_by, updated_by, display_name, normalized_name, letters, lat, lon, tile)
    values (v_id, v_admin, v_admin, v_check ->> 'name', v_check ->> 'normalized', v_letters,
            (v_pos ->> 'lat')::float8, (v_pos ->> 'lon')::float8, (v_pos ->> 'tile')::smallint)
    returning * into c;
    perform public.admin_audit('sign_universe_name_add', 'sign_universe_name', c.id::text, null, null, jsonb_build_object('name', c.display_name));
  else
    select display_name into v_old from public.sign_universe_curated where id = p_id and status <> 'removed' for update;
    if not found then return jsonb_build_object('ok', false, 'error', 'not_found'); end if;
    update public.sign_universe_curated
       set display_name = v_check ->> 'name', normalized_name = v_check ->> 'normalized', letters = v_letters, updated_by = v_admin
     where id = p_id
    returning * into c;
    perform public.admin_audit('sign_universe_name_edit', 'sign_universe_name', c.id::text, null,
                               jsonb_build_object('name', v_old), jsonb_build_object('name', c.display_name));
  end if;
  return jsonb_build_object('ok', true, 'entry', public.sign_universe_curated_item(c) || jsonb_build_object('status', c.status, 'letters', to_jsonb(c.letters)));
end $$;

create or replace function public.admin_sign_universe_name_set_hidden(p_id uuid, p_hidden boolean) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_admin uuid := public.require_staff('owner'); v_old text;
begin
  select status into v_old from public.sign_universe_curated where id = p_id and status <> 'removed' for update;
  if not found then return jsonb_build_object('ok', false, 'error', 'not_found'); end if;
  update public.sign_universe_curated set status = case when p_hidden then 'hidden' else 'active' end, updated_by = v_admin where id = p_id;
  perform public.admin_audit(case when p_hidden then 'sign_universe_name_hide' else 'sign_universe_name_show' end, 'sign_universe_name',
                             p_id::text, null, jsonb_build_object('status', v_old), jsonb_build_object('status', case when p_hidden then 'hidden' else 'active' end));
  return jsonb_build_object('ok', true, 'status', case when p_hidden then 'hidden' else 'active' end);
end $$;

-- Removes an extra name: the row stays (empty, status 'removed') so open spheres learn about it through the feed.
create or replace function public.admin_sign_universe_name_remove(p_id uuid) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_admin uuid := public.require_staff('owner'); v_old text;
begin
  select display_name into v_old from public.sign_universe_curated where id = p_id and status <> 'removed' for update;
  if not found then return jsonb_build_object('ok', false, 'error', 'not_found'); end if;
  update public.sign_universe_curated
     set status = 'removed', display_name = '', normalized_name = '', letters = '{}', updated_by = v_admin
   where id = p_id;
  perform public.admin_audit('sign_universe_name_remove', 'sign_universe_name', p_id::text, null, jsonb_build_object('name', v_old), null);
  return jsonb_build_object('ok', true);
end $$;

-- ---------------------------------------------------------------------------------------------------------------------
-- Permissions
-- ---------------------------------------------------------------------------------------------------------------------
revoke all on function public.sign_universe_position_seed(text), public.sign_universe_curated_item(public.sign_universe_curated)
  from public, anon, authenticated;
revoke all on function public.sign_universe_get_curated(uuid), public.admin_sign_universe_names(bigint, int),
  public.admin_sign_universe_name_save(uuid, text), public.admin_sign_universe_name_set_hidden(uuid, boolean),
  public.admin_sign_universe_name_remove(uuid) from public, anon;
grant execute on function public.sign_universe_get_curated(uuid), public.admin_sign_universe_names(bigint, int),
  public.admin_sign_universe_name_save(uuid, text), public.admin_sign_universe_name_set_hidden(uuid, boolean),
  public.admin_sign_universe_name_remove(uuid) to authenticated;
-- The replaced functions keep the grants they already had (CREATE OR REPLACE keeps privileges).
