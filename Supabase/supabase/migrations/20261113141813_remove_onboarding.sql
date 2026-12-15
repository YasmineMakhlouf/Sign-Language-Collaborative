-- The first-time tutorial / onboarding was removed from the app. Its backend logic goes too:
--   complete_onboarding() and save_onboarding_step() are dropped (no other function, trigger or policy uses them).
-- KEPT on purpose (historical data, removed only with the owner's explicit approval):
--   profiles.onboarding_completed_at, profiles.onboarding_step and its range check. Nothing reads or writes them any more;
--   users still have no direct write access to them (revoked in onboarding_progress).
-- No user, auth, learning-progress or other record is changed.

drop function if exists public.save_onboarding_step(integer);
drop function if exists public.complete_onboarding();

comment on column public.profiles.onboarding_completed_at is
  'DEPRECATED (onboarding removed 2026-11-13). Historical value only; not read or written by the app.';
comment on column public.profiles.onboarding_step is
  'DEPRECATED (onboarding removed 2026-11-13). Historical value only; not read or written by the app.';
