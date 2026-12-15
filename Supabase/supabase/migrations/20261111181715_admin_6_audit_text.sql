-- Admin 6: audit list also returns the before / after state as plain text (for the dashboard's detail view).

create or replace function public.admin_list_audit(p_action text default null, p_search text default null,
                                                   p_limit integer default 50, p_offset integer default 0) returns jsonb
language plpgsql stable security definer set search_path = '' as $$
declare
  v_me uuid := public.require_staff('owner');
  q text := nullif(lower(btrim(coalesce(p_search, ''))), '');
  v_total integer;
  v_items jsonb;
begin
  with filtered as (
    select l.* from public.admin_audit_log l
     where (nullif(p_action, '') is null or l.action like p_action || '%')
       and (q is null or position(q in lower(coalesce(l.target_id, ''))) > 0 or position(q in lower(coalesce(l.reason, ''))) > 0
            or position(q in lower(l.action)) > 0)
  )
  select (select count(*) from filtered),
         coalesce((select jsonb_agg(jsonb_build_object(
            'id', f.id, 'created_at', f.created_at, 'actor_id', f.actor_id, 'actor_role', f.actor_role,
            'actor', (select username from public.profiles where id = f.actor_id),
            'action', f.action, 'target_type', f.target_type, 'target_id', f.target_id,
            'target_label', case when f.target_type = 'user' then (select username from public.profiles where id::text = f.target_id) end,
            'reason', f.reason, 'previous_state', f.previous_state, 'new_state', f.new_state,
            'previous_text', f.previous_state::text, 'new_text', f.new_state::text) order by f.id desc)
          from (select * from filtered order by id desc
                limit public.admin_clamp(p_limit, 50, 1, 100) offset public.admin_clamp(p_offset, 0, 0, 100000)) f), '[]'::jsonb)
    into v_total, v_items;
  return jsonb_build_object('ok', true, 'total', v_total, 'items', v_items);
end $$;
