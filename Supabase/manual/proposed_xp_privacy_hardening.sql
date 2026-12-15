-- PROPOSED (not applied): XP privacy and defence-in-depth. No row is changed, nothing is dropped.
-- 1. public.get_leaderboard (the old all-time / weekly leaderboard) is not used by the app (it uses get_weekly_leaderboard)
--    but is still executable by every signed-in user. It ignores profiles.show_on_leaderboard and account status, so a
--    learner who hid themselves from the leaderboard is still listed with their XP. Remove access; the function stays.
-- 2. public.xp_transactions: anon and authenticated still hold INSERT / UPDATE / DELETE / TRUNCATE grants from the
--    project defaults. Row-level security already blocks every write (only the SELECT policy xp_read_self exists) and
--    XP is only written by SECURITY DEFINER functions, so removing the grants changes nothing for the app.
revoke execute on function public.get_leaderboard(text, boolean, integer) from anon, authenticated;
revoke insert, update, delete, truncate, references, trigger on public.xp_transactions from anon, authenticated;
