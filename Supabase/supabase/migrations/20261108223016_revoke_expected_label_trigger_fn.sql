-- Trigger-only function: nobody needs to call it directly (trigger execution does not check EXECUTE privilege).
revoke all on function public.exercises_check_expected_label() from public, anon, authenticated;
