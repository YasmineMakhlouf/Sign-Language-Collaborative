-- Sign Universe: GUEST names signed in by the app owner (additive; after sign_universe_admin_names 20261116134943).
--
--  • The owner (require_staff('owner'), the existing single-owner role) registers a guest's name by signing every letter
--    with the Alphabet model, exactly like a personal name: admin_sign_universe_guest_start decides the letters, and
--    admin_sign_universe_guest_submit checks the same evidence (model + version, every label, confidence 0.6..1, at least
--    1 s per letter, unused unexpired attempt). The name is stored in sign_universe_curated with its verification, returned
--    with kind = 'guest', never linked to the owner's account and never "me".
--  • Adding or renaming an extra name WITHOUT signing is switched off: admin_sign_universe_name_save now answers
--    'signing_required' (still owner-only). Hide / show / remove are unchanged.
--  • Attempts get a purpose ('personal' default, 'guest'): a personal attempt can't be submitted as a guest name or the
--    other way round, and guest attempts don't use up the personal 20-per-hour limit.
--  • sign_universe_start / sign_universe_submit are replaced with identical bodies plus the purpose filter.
-- No DROP / DELETE; existing rows keep purpose 'personal'; no data changed.

alter table public.sign_universe_attempts add column if not exists purpose text not null default 'personal';
alter table public.sign_universe_attempts add column if not exists target_id uuid;
alter table public.sign_universe_attempts add constraint sign_universe_attempts_purpose check (purpose in ('personal', 'guest'));

alter table public.sign_universe_curated add column if not exists verified_at timestamptz;
alter table public.sign_universe_curated add column if not exists model_key text;
alter table public.sign_universe_curated add column if not exists model_version text;
alter table public.sign_universe_curated add column if not exists mean_confidence real;

-- Extra-name item: kind 'guest' once signed (verified), 'curated' otherwise; no user id, never "me".
create or replace function public.sign_universe_curated_item(c public.sign_universe_curated) returns jsonb
language sql stable set search_path = '' as $$
  select jsonb_build_object('seq', c.seq, 'id', c.id::text, 'kind', case when c.verified_at is not null then 'guest' else 'curated' end,
                            'user_id', null, 'name', c.display_name, 'lat', c.lat, 'lon', c.lon, 'tile', c.tile, 'me', false,
                            'verified', c.verified_at is not null, 'change_seq', c.change_seq)
$$;

-- Personal names: same functions, now limited to personal attempts.
create or replace function public.sign_universe_start(p_display_name text, p_public boolean default true) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); v_check jsonb; v_version text; v_id uuid; v_letters text[];
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  if not public.account_is_active(v_me) then return jsonb_build_object('ok', false, 'error', 'account_restricted'); end if;
  if exists (select 1 from public.sign_universe_entries where user_id = v_me and status = 'hidden') then
    return jsonb_build_object('ok', false, 'error', 'hidden_by_moderator');
  end if;
  if (select count(*) from public.sign_universe_attempts where user_id = v_me and purpose = 'personal' and started_at > now() - interval '1 hour') >= 20 then
    return jsonb_build_object('ok', false, 'error', 'rate_limited');
  end if;
  v_check := public.sign_universe_letters(p_display_name);
  if not (v_check ->> 'ok')::boolean then return v_check; end if;
  select version into v_version from public.recognition_models where key = 'alphabet_v2_combined' and is_active;
  if v_version is null then return jsonb_build_object('ok', false, 'error', 'model_unavailable'); end if;

  update public.sign_universe_attempts set status = 'expired' where user_id = v_me and status = 'active' and purpose = 'personal';
  select array_agg(x order by o) into v_letters from jsonb_array_elements_text(v_check -> 'letters') with ordinality t(x, o);
  insert into public.sign_universe_attempts (user_id, display_name, normalized_name, letters, is_public, model_key, model_version)
  values (v_me, v_check ->> 'name', v_check ->> 'normalized', v_letters, coalesce(p_public, true), 'alphabet_v2_combined', v_version)
  returning id into v_id;
  return jsonb_build_object('ok', true, 'attempt_id', v_id, 'name', v_check ->> 'name', 'letters', v_check -> 'letters',
                            'model_key', 'alphabet_v2_combined', 'model_version', v_version);
end $$;

create or replace function public.sign_universe_submit(p_attempt uuid, p_results jsonb) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); a public.sign_universe_attempts%rowtype; v_n int; v_item jsonb; v_i int; v_conf numeric;
        v_sum numeric := 0; v_pos jsonb; e public.sign_universe_entries%rowtype;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  if not public.account_is_active(v_me) then return jsonb_build_object('ok', false, 'error', 'account_restricted'); end if;
  select * into a from public.sign_universe_attempts where id = p_attempt and user_id = v_me and purpose = 'personal' for update;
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

-- Checks signed evidence against an attempt (shared rules). {ok, error, index, mean}.
create or replace function public.sign_universe_check_evidence(a public.sign_universe_attempts, p_results jsonb) returns jsonb
language plpgsql stable set search_path = '' as $$
declare v_n int := cardinality(a.letters); v_item jsonb; v_i int; v_conf numeric; v_sum numeric := 0;
begin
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
  return jsonb_build_object('ok', true, 'mean', round(v_sum / v_n, 4));
end $$;

-- Owner: start signing a guest's name (p_id: re-sign an existing guest name to rename it).
create or replace function public.admin_sign_universe_guest_start(p_display_name text, p_id uuid default null) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := public.require_staff('owner'); v_check jsonb; v_version text; v_id uuid; v_letters text[];
begin
  if not public.account_is_active(v_me) then return jsonb_build_object('ok', false, 'error', 'account_restricted'); end if;
  if p_id is not null and not exists (select 1 from public.sign_universe_curated where id = p_id and status <> 'removed') then
    return jsonb_build_object('ok', false, 'error', 'not_found');
  end if;
  if (select count(*) from public.sign_universe_attempts where user_id = v_me and purpose = 'guest' and started_at > now() - interval '1 hour') >= 200 then
    return jsonb_build_object('ok', false, 'error', 'rate_limited');
  end if;
  v_check := public.sign_universe_letters(p_display_name);
  if not (v_check ->> 'ok')::boolean then return v_check; end if;
  select version into v_version from public.recognition_models where key = 'alphabet_v2_combined' and is_active;
  if v_version is null then return jsonb_build_object('ok', false, 'error', 'model_unavailable'); end if;
  update public.sign_universe_attempts set status = 'expired' where user_id = v_me and status = 'active' and purpose = 'guest';
  select array_agg(x order by o) into v_letters from jsonb_array_elements_text(v_check -> 'letters') with ordinality t(x, o);
  insert into public.sign_universe_attempts (user_id, display_name, normalized_name, letters, is_public, model_key, model_version, purpose, target_id)
  values (v_me, v_check ->> 'name', v_check ->> 'normalized', v_letters, true, 'alphabet_v2_combined', v_version, 'guest', p_id)
  returning id into v_id;
  return jsonb_build_object('ok', true, 'attempt_id', v_id, 'name', v_check ->> 'name', 'letters', v_check -> 'letters',
                            'model_key', 'alphabet_v2_combined', 'model_version', v_version);
end $$;

-- Owner: submit the signed letters of a guest's name. Same evidence rules as a personal name.
create or replace function public.admin_sign_universe_guest_submit(p_attempt uuid, p_results jsonb) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
declare v_me uuid := public.require_staff('owner'); a public.sign_universe_attempts%rowtype; v_ev jsonb; v_pos jsonb; v_id uuid;
        c public.sign_universe_curated%rowtype; v_old text;
begin
  select * into a from public.sign_universe_attempts where id = p_attempt and user_id = v_me and purpose = 'guest' for update;
  if not found then return jsonb_build_object('ok', false, 'error', 'attempt_not_found'); end if;
  if a.status <> 'active' then return jsonb_build_object('ok', false, 'error', 'attempt_closed'); end if;
  if now() > a.expires_at then
    update public.sign_universe_attempts set status = 'expired' where id = a.id;
    return jsonb_build_object('ok', false, 'error', 'attempt_expired');
  end if;
  v_ev := public.sign_universe_check_evidence(a, p_results);
  if not (v_ev ->> 'ok')::boolean then return v_ev; end if;
  update public.sign_universe_attempts set status = 'submitted' where id = a.id;

  if a.target_id is null then
    v_id := gen_random_uuid();
    v_pos := public.sign_universe_position_seed('sign-universe:curated:' || v_id::text);
    insert into public.sign_universe_curated (id, created_by, updated_by, display_name, normalized_name, letters, lat, lon, tile,
                                              verified_at, model_key, model_version, mean_confidence)
    values (v_id, v_me, v_me, a.display_name, a.normalized_name, a.letters, (v_pos ->> 'lat')::float8, (v_pos ->> 'lon')::float8,
            (v_pos ->> 'tile')::smallint, now(), a.model_key, a.model_version, (v_ev ->> 'mean')::real)
    returning * into c;
    perform public.admin_audit('sign_universe_guest_add', 'sign_universe_name', c.id::text, null, null, jsonb_build_object('name', c.display_name));
  else
    select display_name into v_old from public.sign_universe_curated where id = a.target_id and status <> 'removed' for update;
    if not found then return jsonb_build_object('ok', false, 'error', 'not_found'); end if;
    update public.sign_universe_curated
       set display_name = a.display_name, normalized_name = a.normalized_name, letters = a.letters, updated_by = v_me,
           verified_at = now(), model_key = a.model_key, model_version = a.model_version, mean_confidence = (v_ev ->> 'mean')::real
     where id = a.target_id
    returning * into c;
    perform public.admin_audit('sign_universe_guest_edit', 'sign_universe_name', c.id::text, null,
                               jsonb_build_object('name', v_old), jsonb_build_object('name', c.display_name));
  end if;
  return jsonb_build_object('ok', true, 'entry', public.sign_universe_curated_item(c) || jsonb_build_object('status', c.status, 'letters', to_jsonb(c.letters)));
end $$;

-- Adding / renaming without signing is switched off (owner decision 2026-11-16). Still owner-only.
create or replace function public.admin_sign_universe_name_save(p_id uuid, p_display_name text) returns jsonb
language plpgsql volatile security definer set search_path = '' as $$
begin
  perform public.require_staff('owner');
  return jsonb_build_object('ok', false, 'error', 'signing_required');
end $$;

-- The management list also says whether each name was signed.
create or replace function public.admin_sign_universe_names(p_after_seq bigint default 0, p_limit int default 100) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_limit int := least(greatest(coalesce(p_limit, 100), 1), 500); v_items jsonb; v_last bigint; v_count int;
begin
  perform public.require_staff('owner');
  select coalesce(jsonb_agg(jsonb_build_object('id', c.id, 'seq', c.seq, 'name', c.display_name, 'status', c.status,
                                               'letters', to_jsonb(c.letters), 'verified', c.verified_at is not null,
                                               'created_at', c.created_at, 'updated_at', c.updated_at)
                            order by c.seq), '[]'::jsonb), max(c.seq), count(*)
    into v_items, v_last, v_count
    from (select * from public.sign_universe_curated x where x.seq > coalesce(p_after_seq, 0) and x.status <> 'removed'
           order by x.seq limit v_limit) c;
  return jsonb_build_object('ok', true, 'items', v_items, 'next_after', coalesce(v_last, p_after_seq, 0), 'has_more', v_count = v_limit,
    'total', (select count(*) from public.sign_universe_curated where status <> 'removed'));
end $$;

revoke all on function public.sign_universe_check_evidence(public.sign_universe_attempts, jsonb) from public, anon, authenticated;
revoke all on function public.admin_sign_universe_guest_start(text, uuid), public.admin_sign_universe_guest_submit(uuid, jsonb)
  from public, anon;
grant execute on function public.admin_sign_universe_guest_start(text, uuid), public.admin_sign_universe_guest_submit(uuid, jsonb)
  to authenticated;
