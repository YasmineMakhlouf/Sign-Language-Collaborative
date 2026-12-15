-- Community: friends can see each other's avatar even when a profile is private.
-- Adds one SELECT policy on storage.objects for the private "avatars" bucket. Existing policies are unchanged:
-- own avatar and public profiles stay visible as before; nothing else becomes readable.
create policy "View friends' avatars" on storage.objects for select to authenticated
  using (
    bucket_id = 'avatars'
    and exists (
      select 1 from public.friendships f
       where (f.user_low = (select auth.uid()) and f.user_high::text = (storage.foldername(name))[1])
          or (f.user_high = (select auth.uid()) and f.user_low::text = (storage.foldername(name))[1])
    )
  );
