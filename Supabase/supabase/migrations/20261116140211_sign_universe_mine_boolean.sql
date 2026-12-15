-- Sign Universe: sign_universe_mine().can_manage_names is always true or false (was null for learners, because
-- public.staff_role() returns null for them and null = 'owner' is null). Same function, same signature, same rule
-- (owner only); only the null becomes false. Additive; replaces one function; no data touched.
create or replace function public.sign_universe_mine() returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare v_me uuid := auth.uid(); e public.sign_universe_entries%rowtype; v_admin boolean;
begin
  if v_me is null then raise exception 'not_authenticated' using errcode = '42501'; end if;
  v_admin := coalesce(public.staff_role(v_me) = 'owner', false);
  select * into e from public.sign_universe_entries where user_id = v_me;
  if not found or e.status = 'removed' then return jsonb_build_object('ok', true, 'joined', false, 'can_manage_names', v_admin); end if;
  return jsonb_build_object('ok', true, 'joined', e.status = 'active', 'hidden_by_moderator', e.status = 'hidden', 'can_manage_names', v_admin,
    'entry', public.sign_universe_item(e, v_me) || jsonb_build_object('letters', to_jsonb(e.letters), 'is_public', e.is_public,
             'verified_at', e.verified_at));
end $$;
