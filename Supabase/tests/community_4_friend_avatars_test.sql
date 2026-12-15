-- Rolled-back test of migration community_friend_avatars (friends can see each other's private avatar).
-- SAFE TO RUN: temporary users and a fake avatar row are created inside the transaction and rolled back.
-- Expected: "TEST REPORT ... non-friend sees=0, friend sees=1, stranger sees=0, owner sees=1".

create or replace function pg_temp.new_user(p_email text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '', now(), '{}', '{}', now(), now());
  return v;
end $$;

create or replace function pg_temp.q(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
  execute 'set local role authenticated';
  begin execute p_sql into v; exception when others then v := 'ERR ' || sqlstate || ' ' || sqlerrm; end;
  execute 'reset role';
  return coalesce(v, 'NULL');
end $$;

do $$
declare a uuid; b uuid; c uuid; r1 text; r2 text; r3 text; r4 text;
begin
  a := pg_temp.new_user('av_a@example.invalid'); b := pg_temp.new_user('av_b@example.invalid'); c := pg_temp.new_user('av_c@example.invalid');
  update public.profiles set is_public = false where id in (a, b, c);
  insert into storage.objects (bucket_id, name, owner) values ('avatars', b || '/avatar.png', b);
  r1 := pg_temp.q(a, format($q$select count(*)::text from storage.objects where name = %L$q$, b || '/avatar.png'));
  insert into public.friendships (user_low, user_high) values (least(a, b), greatest(a, b));
  r2 := pg_temp.q(a, format($q$select count(*)::text from storage.objects where name = %L$q$, b || '/avatar.png'));
  r3 := pg_temp.q(c, format($q$select count(*)::text from storage.objects where name = %L$q$, b || '/avatar.png'));
  r4 := pg_temp.q(b, format($q$select count(*)::text from storage.objects where name = %L$q$, b || '/avatar.png'));
  raise exception 'TEST REPORT (rolled back): non-friend sees=% (expect 0), friend sees=% (expect 1), stranger sees=% (expect 0), owner sees=% (expect 1)', r1, r2, r3, r4;
end $$;
