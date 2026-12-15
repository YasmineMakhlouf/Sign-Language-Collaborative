-- Sawtak Beidak: READ-ONLY check of the avatars Storage policies. Changes nothing.
--
-- The app uploads to   avatars/{auth.uid()}/avatar.png   (upsert = insert or update)
-- and reads avatars with authenticated downloads (no public URLs).
--
-- What each policy should look like (from the earlier inspection, the first three already match):
--   INSERT  WITH CHECK  bucket_id = 'avatars' AND (storage.foldername(name))[1] = auth.uid()::text
--   UPDATE  USING + WITH CHECK  the same condition   (WITH CHECK stops moving a file into another user's folder)
--   DELETE  USING       the same condition
--   SELECT  USING       own folder, OR an avatar that belongs to a PUBLIC profile (so learners can see
--                       each other's public avatars), and nothing else.
--
-- Run this and check the full conditions below (the earlier output was cut off):
--   1. UPDATE must have the folder check in BOTH "using" and "with_check".
--   2. SELECT's second branch (EXISTS ...) must only allow files whose path equals
--      profiles.avatar_path of a profile with is_public = true. If it allows more (e.g. any file, or any
--      profile regardless of is_public), private avatars could be read by other users and the policy
--      must be corrected.
-- If both are as described, NO migration is needed.

select policyname,
       cmd,
       roles::text as roles,
       coalesce(qual, '')       as using_condition,
       coalesce(with_check, '') as with_check_condition
from pg_policies
where schemaname = 'storage'
  and tablename = 'objects'
  and (coalesce(qual, '') ilike '%avatars%' or coalesce(with_check, '') ilike '%avatars%')
order by cmd, policyname;
