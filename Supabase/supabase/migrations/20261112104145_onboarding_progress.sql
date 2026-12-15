-- Interactive onboarding: per-account completion + the step reached (so an interrupted tutorial resumes).
--   profiles.onboarding_completed_at: NULL = tutorial not finished (shown after sign-up); set once by
--     complete_onboarding() (finish or skip). Replaying from Settings never needs a database change.
--   profiles.onboarding_step: last step reached (0-20), saved by save_onboarding_step().
--   Accounts that existed before this migration are returning users: they are marked completed (they can replay
--   the tutorial from Settings). Users get no direct UPDATE on these columns; only the functions write them,
--   for auth.uid() only.

alter table public.profiles
  add column if not exists onboarding_completed_at timestamptz,
  add column if not exists onboarding_step smallint not null default 0 check (onboarding_step between 0 and 20);
revoke update (onboarding_completed_at, onboarding_step), insert (onboarding_completed_at, onboarding_step)
  on table public.profiles from anon, authenticated;

update public.profiles set onboarding_completed_at = now() where onboarding_completed_at is null;

create or replace function public.complete_onboarding() returns timestamptz
language plpgsql security definer set search_path = '' as $$
declare
  v_user uuid := auth.uid();
  v_completed timestamptz;
begin
  if v_user is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  update public.profiles set onboarding_completed_at = coalesce(onboarding_completed_at, now())
   where id = v_user returning onboarding_completed_at into v_completed;
  if not found then raise exception 'profile_not_found' using errcode = 'P0002'; end if;
  return v_completed;
end $$;

create or replace function public.save_onboarding_step(p_step integer) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare v_user uuid := auth.uid();
begin
  if v_user is null then raise exception 'not_authenticated' using errcode = '28000'; end if;
  if p_step is null or p_step < 0 or p_step > 20 then return jsonb_build_object('ok', false, 'error', 'invalid'); end if;
  update public.profiles set onboarding_step = p_step where id = v_user;
  return jsonb_build_object('ok', true, 'step', p_step);
end $$;

revoke all on function public.complete_onboarding(), public.save_onboarding_step(integer) from public, anon;
grant execute on function public.complete_onboarding(), public.save_onboarding_step(integer) to authenticated;
