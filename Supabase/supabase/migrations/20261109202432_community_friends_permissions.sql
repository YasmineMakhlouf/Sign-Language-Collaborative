-- Community 2c/3: tighten permissions on the existing, empty friend_requests / friendships tables.
-- Before: anon and authenticated had every table privilege (RLS only allowed reading).
-- After: anon has nothing; authenticated can only SELECT (RLS: own rows). Writes go through the 2b functions.

revoke all on public.friend_requests, public.friendships from anon;
revoke insert, update, delete, truncate, references, trigger on public.friend_requests, public.friendships from authenticated;
grant select on public.friend_requests, public.friendships to authenticated;
create index if not exists friend_requests_sender_created on public.friend_requests (sender_id, created_at desc);
