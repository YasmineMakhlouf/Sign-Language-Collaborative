-- Admin 7: account_is_active is callable by signed-in users (RLS policies use it), so it must not reveal
-- whether ANOTHER user is suspended or banned. It now only answers for the caller's own account (every
-- policy and function passes auth.uid()); for anyone else it returns true. Server-side checks of other
-- users use public.account_status, which app users can't call.
create or replace function public.account_is_active(p_user uuid) returns boolean
language sql stable security definer set search_path = '' as $$
  select p_user is null or p_user is distinct from auth.uid() or public.account_status(p_user) = 'active';
$$;
