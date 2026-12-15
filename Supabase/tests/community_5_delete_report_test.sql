-- Rolled-back test: delete for me / delete for everyone, message and user reports, evidence for the owner.
-- SAFE TO RUN: temporary users only; ends with 'TEST REPORT' (rolled back). Expected: "... ALL PASSED".
create temp table if not exists t_report (n serial, ok boolean, line text);
create or replace function pg_temp.new_user(p_email text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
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
  perform set_config('request.jwt.claims', '', true);
  return coalesce(v, 'NULL');
end $$;
create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns void language plpgsql as $$
begin
  insert into t_report (ok, line) values (p_actual like p_expected, case when p_actual like p_expected then 'PASS  ' || p_label
    else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end);
end $$;

do $$
declare
  o uuid := (select id from public.profiles where role = 'owner');
  a uuid; b uuid; c uuid; x uuid; conv uuid; m1 uuid; m2 uuid; m3 uuid; rep uuid; urep text; since text; i int; r text; report text;
begin
  a := pg_temp.new_user('dl_a@example.invalid'); b := pg_temp.new_user('dl_b@example.invalid'); c := pg_temp.new_user('dl_c@example.invalid');
  update public.profiles set username = 'DelA' where id = a;
  update public.profiles set username = 'DelB' where id = b;
  update public.profiles set username = 'DelC' where id = c;
  perform pg_temp.q(a, format($q$select public.send_friend_request(%L)::text$q$, b));
  perform pg_temp.q(b, format($q$select public.send_friend_request(%L)::text$q$, a));
  conv := (pg_temp.q(a, format($q$select public.get_or_create_conversation(%L)->>'conversation_id'$q$, b)))::uuid;
  m1 := (pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), 'first')->'message'->>'id'$q$, conv)))::uuid;
  m2 := (pg_temp.q(b, format($q$select public.send_message(%L, gen_random_uuid(), 'second secret')->'message'->>'id'$q$, conv)))::uuid;
  m3 := (pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), 'third')->'message'->>'id'$q$, conv)))::uuid;

  -- ---------- Authorization ----------
  perform pg_temp.chk('receiver cannot delete sender''s message for everyone', pg_temp.q(b, format($q$select public.delete_message(%L, 'everyone')->>'error'$q$, m3)), 'not_sender');
  perform pg_temp.chk('outsider cannot delete for everyone', pg_temp.q(c, format($q$select public.delete_message(%L, 'everyone')->>'error'$q$, m1)), 'not_found');
  perform pg_temp.chk('outsider cannot delete for me', pg_temp.q(c, format($q$select public.delete_message(%L, 'me')->>'error'$q$, m1)), 'not_found');
  perform pg_temp.chk('invalid scope refused', pg_temp.q(a, format($q$select public.delete_message(%L, 'all')->>'error'$q$, m1)), 'invalid_scope');
  perform pg_temp.chk('no direct UPDATE of messages', pg_temp.q(b, format($q$update public.messages set body = 'x' where id = %L returning 1$q$, m3)), 'ERR 42501%');
  perform pg_temp.chk('no access to delete-for-me table', pg_temp.q(b, $q$select count(*)::text from public.message_hidden_for$q$), 'ERR 42501%');

  -- ---------- Report a message (with context), then the sender deletes it ----------
  rep := (pg_temp.q(b, format($q$select public.report_message_v2(%L, 'harassment', 'Mean message', false, 5)->>'report_id'$q$, m3)))::uuid;
  perform pg_temp.chk('message reported with context (2 earlier)', (select count(*)::text from public.report_evidence where report_id = rep), '3');
  perform pg_temp.chk('B unread before deletion (replying marked older ones read)', pg_temp.q(b, $q$select public.list_conversations()->'items'->0->>'unread'$q$), '1');
  since := (select created_at::text from public.messages where id = m3);
  perform pg_temp.chk('sender deletes for everyone', pg_temp.q(a, format($q$select public.delete_message(%L, 'everyone')->'message'->>'body'$q$, m3)), 'This message was deleted');
  perform pg_temp.chk('deleting again is harmless', pg_temp.q(a, format($q$select public.delete_message(%L, 'everyone')->>'ok'$q$, m3)), 'true');
  perform pg_temp.chk('stored text replaced', (select body || '|' || (deleted_at is not null)::text from public.messages where id = m3), 'This message was deleted|true');
  perform pg_temp.chk('receiver sees the placeholder', pg_temp.q(b, format($q$select (public.get_messages(%L)->'messages'->0->>'body')$q$, conv)), 'This message was deleted');
  perform pg_temp.chk('original text not in the chat API (receiver)', pg_temp.q(b, format($q$select (public.get_messages(%L)::text like '%%"third"%%')::text$q$, conv)), 'false');
  perform pg_temp.chk('original text not in the chat API (sender)', pg_temp.q(a, format($q$select (public.get_messages(%L)::text like '%%"third"%%')::text$q$, conv)), 'false');
  perform pg_temp.chk('preview shows the placeholder', pg_temp.q(b, $q$select public.list_conversations()->'items'->0->'last_message'->>'body'$q$), 'This message was deleted');
  perform pg_temp.chk('unread no longer counts it', pg_temp.q(b, $q$select public.list_conversations()->'items'->0->>'unread'$q$), '0');
  perform pg_temp.chk('badge no longer counts it', pg_temp.q(b, $q$select public.get_community_badges()->>'unread_messages'$q$), '0');
  perform pg_temp.chk('deleted text not searchable', pg_temp.q(b, $q$select jsonb_array_length(public.list_conversations('third')->'items')::text$q$), '0');
  perform pg_temp.chk('reconnect catch-up delivers the deletion',
    pg_temp.q(b, format($q$select count(*)::text from jsonb_array_elements(public.get_messages_since(%L)->'messages') e where e->>'id' = %L and e->>'deleted_at' is not null$q$, since, m3)), '1');
  perform pg_temp.chk('deleted message can''t be reported', pg_temp.q(b, format($q$select public.report_message_v2(%L, 'spam')->>'error'$q$, m3)), 'message_deleted');

  -- evidence stays available to the owner
  perform pg_temp.chk('report keeps the original text', (select message_snapshot from public.user_reports where id = rep), 'third');
  perform pg_temp.chk('owner sees evidence + deletion', pg_temp.q(o, format($q$select (public.admin_get_report(%L)->'message'->>'deleted') || '/' || jsonb_array_length(public.admin_get_report(%L)->'evidence')$q$, rep, rep)), 'true/3');
  perform pg_temp.chk('owner sees the reported text in evidence', pg_temp.q(o, format($q$select e->>'body' from jsonb_array_elements(public.admin_get_report(%L)->'evidence') e where (e->>'is_reported_message')::boolean$q$, rep)), 'third');
  perform pg_temp.chk('owner can''t "remove" a deleted message', pg_temp.q(o, format($q$select public.admin_hide_message(%L, 'test reason')->>'error'$q$, rep)), 'deleted_by_sender');
  perform pg_temp.chk('owner can''t restore a deleted message', pg_temp.q(o, format($q$select public.admin_restore_message(%L, 'test reason')->>'error'$q$, rep)), 'deleted_by_sender');
  begin
    update public.messages set body = 'third' where id = m3;
    perform pg_temp.chk('deleted text can''t be put back (SQL)', 'restored', 'refused');
  exception when others then perform pg_temp.chk('deleted text can''t be put back (SQL)', sqlerrm, 'deleted_by_sender');
  end;

  -- ---------- Delete for me ----------
  perform pg_temp.chk('B deletes A''s message for himself', pg_temp.q(b, format($q$select public.delete_message(%L, 'me')->>'ok'$q$, m1)), 'true');
  perform pg_temp.chk('gone from B''s history', pg_temp.q(b, format($q$select jsonb_array_length(public.get_messages(%L)->'messages')::text$q$, conv)), '2');
  perform pg_temp.chk('still in A''s history', pg_temp.q(a, format($q$select jsonb_array_length(public.get_messages(%L)->'messages')::text$q$, conv)), '3');
  perform pg_temp.chk('B unread now 0', pg_temp.q(b, $q$select public.list_conversations()->'items'->0->>'unread'$q$), '0');
  perform pg_temp.chk('B''s catch-up skips it', pg_temp.q(b, format($q$select count(*)::text from jsonb_array_elements(public.get_messages_since(now() - interval '1 hour')->'messages') e where e->>'id' = %L$q$, m1)), '0');
  perform pg_temp.chk('B deletes the deleted one for himself too', pg_temp.q(b, format($q$select public.delete_message(%L, 'me')->>'ok'$q$, m3)), 'true');
  perform pg_temp.chk('B''s preview falls back to the newest visible', pg_temp.q(b, $q$select public.list_conversations()->'items'->0->'last_message'->>'body'$q$), 'second secret');
  perform pg_temp.chk('A''s preview unchanged', pg_temp.q(a, $q$select public.list_conversations()->'items'->0->'last_message'->>'body'$q$), 'This message was deleted');
  perform pg_temp.chk('B deletes own message for himself only', pg_temp.q(b, format($q$select public.delete_message(%L, 'me')->>'ok'$q$, m2)), 'true');
  perform pg_temp.chk('A still sees B''s message', pg_temp.q(a, format($q$select (public.get_messages(%L)::text like '%%second secret%%')::text$q$, conv)), 'true');
  perform pg_temp.chk('B''s chat list hides a fully deleted chat', pg_temp.q(b, $q$select jsonb_array_length(public.list_conversations()->'items')::text$q$), '0');
  perform pg_temp.chk('pagination: A pages 1 by 1 over 3', pg_temp.q(a, format($q$select (public.get_messages(%L, null, null, 1)->>'has_more')$q$, conv)), 'true');

  -- ---------- Report a user: duplicates, rate limit, anonymity ----------
  urep := pg_temp.q(b, format($q$select public.report_user(%L, 'harassment', 'Profile is offensive')->>'report_id'$q$, a));
  perform pg_temp.chk('user report saved', (urep is not null and urep not like 'ERR%')::text, 'true');
  perform pg_temp.chk('duplicate user report returns the same report', pg_temp.q(b, format($q$select public.report_user(%L, 'spam')->>'report_id'$q$, a)), urep);
  perform pg_temp.chk('one row only', (select count(*)::text from public.user_reports where reporter_id = b and reported_id = a and message_id is null), '1');
  for i in 1..8 loop
    x := pg_temp.new_user('dl_x' || i || '@example.invalid');
    r := pg_temp.q(b, format($q$select coalesce(public.report_user(%L, 'spam')->>'error', 'ok')$q$, x));
    exit when r <> 'ok';
  end loop;
  perform pg_temp.chk('10 reports per day allowed', r, 'ok');
  x := pg_temp.new_user('dl_y@example.invalid');
  perform pg_temp.chk('11th report in a day refused', pg_temp.q(b, format($q$select public.report_user(%L, 'spam')->>'error'$q$, x)), 'rate_limited');
  perform pg_temp.chk('reported user can''t see who reported', pg_temp.q(a, $q$select count(*)::text from public.user_reports$q$), '0');
  perform pg_temp.chk('owner sees both reports about DelA', pg_temp.q(o, $q$select public.admin_list_reports('all', 'dela')->>'total'$q$), '2');
  perform pg_temp.chk('user report visible as pending', pg_temp.q(o, $q$select (public.admin_list_reports('pending', 'dela', 'user')->'items'->0->>'reason')$q$), 'harassment');

  -- ---------- Restricted accounts ----------
  perform pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'suspend', 'test', 24)::text$q$, a));
  perform pg_temp.chk('suspended user cannot delete', pg_temp.q(a, format($q$select public.delete_message(%L, 'everyone')::text$q$, m1)), 'ERR 42501 account_restricted');

  select string_agg(line, E'\n' order by n) || E'\n' || case when bool_and(ok) then 'ALL PASSED (' || count(*) || ' checks)'
         else count(*) filter (where not ok) || ' FAILED of ' || count(*) end into report from t_report;
  raise exception '%', 'TEST REPORT (rolled back)' || E'\n' || report;
end $$;
