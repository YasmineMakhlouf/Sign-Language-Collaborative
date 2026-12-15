-- Rolled-back test of the Owner/Admin Dashboard backend (migrations admin_1 .. admin_4).
-- SAFE TO RUN: everything happens in one transaction that ends with 'TEST REPORT' (rolled back).
-- Moderation is only ever applied to temporary test users created here. The real owner account is used
-- only as the acting moderator inside the rolled-back transaction; no real user is warned, suspended,
-- banned or deleted. Expected: a message starting with "TEST REPORT" and ending with "ALL PASSED".

create temp table if not exists t_report (n serial, ok boolean, line text);

create or replace function pg_temp.new_user(p_email text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data,
                          raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '', now(), '{}',
          jsonb_build_object('display_name', split_part(p_email, '@', 1)), now(), now());
  return v;
end $$;

create or replace function pg_temp.q(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  if p_user is null then
    perform set_config('request.jwt.claims', '{"role":"anon"}', true);
    execute 'set local role anon';
  else
    perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
    execute 'set local role authenticated';
  end if;
  begin execute p_sql into v; exception when others then v := 'ERR ' || sqlstate || ' ' || sqlerrm; end;
  execute 'reset role';
  perform set_config('request.jwt.claims', '', true);
  return coalesce(v, 'NULL');
end $$;

create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns void language plpgsql as $$
begin
  insert into t_report (ok, line) values (p_actual like p_expected,
    case when p_actual like p_expected then 'PASS  ' || p_label
         else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end);
end $$;

do $$
declare
  o uuid := (select id from public.profiles where role = 'owner');
  a uuid; b uuid; c uuid; d uuid;
  conv uuid; msg uuid; rep uuid; appeal uuid; r text; report text;
  learning_before text;
begin
  learning_before := concat_ws('/', (select count(*) from public.lessons), (select count(*) from public.exercises),
    (select count(*) from public.user_progress), (select count(*) from public.lesson_sessions), (select count(*) from public.xp_transactions),
    (select string_agg(id::text || is_published, ',' order by id) from public.lessons));

  -- ---------- Owner account ----------
  perform pg_temp.chk('exactly one owner', (select count(*)::text from public.profiles where role = 'owner'), '1');
  perform pg_temp.chk('owner is the designated account (by UUID)',
    (select (o = u.id)::text from auth.users u where lower(u.email) = 'yasminemakhlouf1102@gmail.com'), 'true');
  perform pg_temp.chk('no admins promoted', (select count(*)::text from public.profiles where role = 'admin'), '0');
  perform pg_temp.chk('owner whoami', pg_temp.q(o, $q$select public.admin_whoami()->>'role'$q$), 'owner');

  a := pg_temp.new_user('adm_a@example.invalid'); b := pg_temp.new_user('adm_b@example.invalid');
  c := pg_temp.new_user('adm_c@example.invalid'); d := pg_temp.new_user('adm_d@example.invalid');
  update public.profiles set username = 'AdmTestA' where id = a;
  update public.profiles set username = 'AdmTestB' where id = b;
  update public.profiles set username = 'AdmTestC' where id = c;
  update public.profiles set username = 'AdmTestD' where id = d;

  -- ---------- Regular users are denied ----------
  perform pg_temp.chk('user whoami has no role', pg_temp.q(a, $q$select coalesce(public.admin_whoami()->>'role', 'none')$q$), 'none');
  perform pg_temp.chk('user: admin_overview denied', pg_temp.q(a, $q$select public.admin_overview(30)::text$q$), 'ERR 42501 not_authorized');
  perform pg_temp.chk('user: admin_list_users denied', pg_temp.q(a, $q$select public.admin_list_users()::text$q$), 'ERR 42501 not_authorized');
  perform pg_temp.chk('user: admin_list_reports denied', pg_temp.q(a, $q$select public.admin_list_reports()::text$q$), 'ERR 42501 not_authorized');
  perform pg_temp.chk('user: moderate denied', pg_temp.q(a, format($q$select public.admin_moderate_user(%L, 'ban', 'test')::text$q$, b)), 'ERR 42501 not_authorized');
  perform pg_temp.chk('user: publish denied', pg_temp.q(a, format($q$select public.admin_set_published('unit', %L, false, 'x x')::text$q$,
    (select id from public.units limit 1))), 'ERR 42501 not_authorized');
  perform pg_temp.chk('user: cannot read audit log', pg_temp.q(a, $q$select count(*)::text from public.admin_audit_log$q$), 'ERR 42501%');
  perform pg_temp.chk('user: cannot read moderation history', pg_temp.q(a, $q$select count(*)::text from public.moderation_actions$q$), 'ERR 42501%');
  perform pg_temp.chk('user: cannot read account status table', pg_temp.q(a, $q$select count(*)::text from public.account_moderation$q$), 'ERR 42501%');
  perform pg_temp.chk('user: cannot read evidence', pg_temp.q(a, $q$select count(*)::text from public.report_evidence$q$), 'ERR 42501%');
  perform pg_temp.chk('user: cannot promote self', pg_temp.q(a, format($q$update public.profiles set role = 'owner' where id = %L returning role$q$, a)), 'ERR 42501%');
  perform pg_temp.chk('anon: whoami not callable', pg_temp.q(null, $q$select public.admin_whoami()::text$q$), 'ERR 42501%');

  -- Role protection from SQL sessions
  begin
    update public.profiles set role = 'learner' where id = o;
    perform pg_temp.chk('owner cannot be demoted (SQL)', 'demoted', 'refused');
  exception when others then perform pg_temp.chk('owner cannot be demoted (SQL)', sqlerrm, 'owner_role_protected');
  end;
  begin
    update public.profiles set role = 'owner' where id = a;
    perform pg_temp.chk('no second owner', 'promoted', 'refused');
  exception when others then perform pg_temp.chk('no second owner', sqlerrm, 'owner_role_protected');
  end;
  begin
    perform set_config('request.jwt.claims', json_build_object('sub', o, 'role', 'authenticated')::text, true);
    update public.profiles set role = 'admin' where id = a;
    perform pg_temp.chk('no role change during an API request', 'changed', 'refused');
  exception when others then perform pg_temp.chk('no role change during an API request', sqlerrm, 'role_change_not_allowed');
  end;
  perform set_config('request.jwt.claims', '', true);

  -- ---------- Owner protection ----------
  perform pg_temp.chk('owner cannot moderate self', pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'warn', 'test reason')->>'error'$q$, o)), 'cannot_moderate_self');

  -- ---------- Users: search & filters ----------
  perform pg_temp.chk('search by username', pg_temp.q(o, $q$select public.admin_list_users('admtestb')->'items'->0->>'username'$q$), 'AdmTestB');
  perform pg_temp.chk('search by id prefix', pg_temp.q(o, format($q$select (public.admin_list_users(%L)->>'total')$q$, left(c::text, 8))), '1');
  perform pg_temp.chk('owner sees emails', pg_temp.q(o, $q$select public.admin_list_users('admtestb')->'items'->0->>'email'$q$), 'adm_b@example.invalid');
  perform pg_temp.chk('joined-days filter', pg_temp.q(o, $q$select (public.admin_list_users('admtest', 'all', 1)->>'total')$q$), '4');
  perform pg_temp.chk('user detail', pg_temp.q(o, format($q$select public.admin_get_user(%L)->'user'->>'status'$q$, b)), 'active');

  -- ---------- Warn, suspend, appeal ----------
  perform pg_temp.chk('warn needs a reason', pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'warn', '')->>'error'$q$, b)), 'reason_required');
  perform pg_temp.chk('warn B', pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'warn', 'Rude message')->>'status'$q$, b)), 'active');
  perform pg_temp.chk('B sees 1 warning', pg_temp.q(b, $q$select jsonb_array_length(public.get_my_account_status()->'warnings')::text$q$), '1');
  perform pg_temp.chk('B acknowledges', pg_temp.q(b, $q$select public.acknowledge_warnings()->>'acknowledged'$q$), '1');
  perform pg_temp.chk('warning cleared', pg_temp.q(b, $q$select jsonb_array_length(public.get_my_account_status()->'warnings')::text$q$), '0');

  -- friendship + chat between A and B (before the suspension)
  perform pg_temp.q(a, format($q$select public.send_friend_request(%L)::text$q$, b));
  perform pg_temp.q(b, format($q$select public.send_friend_request(%L)::text$q$, a));
  conv := (pg_temp.q(a, format($q$select public.get_or_create_conversation(%L)->>'conversation_id'$q$, b)))::uuid;
  perform pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), 'hi B')::text$q$, conv));
  perform pg_temp.q(b, format($q$select public.send_message(%L, gen_random_uuid(), 'context one')::text$q$, conv));
  perform pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), 'context two')::text$q$, conv));
  msg := (pg_temp.q(b, format($q$select public.send_message(%L, gen_random_uuid(), 'the offending message')->'message'->>'id'$q$, conv)))::uuid;
  perform pg_temp.q(a, format($q$select public.send_message(%L, gen_random_uuid(), 'secret after report')::text$q$, conv));

  perform pg_temp.chk('suspend B 24 h', pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'suspend', 'Harassment', 24)->>'status'$q$, b)), 'suspended');
  perform pg_temp.chk('B status suspended', pg_temp.q(b, $q$select public.get_my_account_status()->>'status'$q$), 'suspended');
  perform pg_temp.chk('suspended: cannot send', pg_temp.q(b, format($q$select public.send_message(%L, gen_random_uuid(), 'x')::text$q$, conv)), 'ERR 42501 account_restricted');
  perform pg_temp.chk('suspended: cannot search', pg_temp.q(b, $q$select public.search_users('admtesta')::text$q$), 'ERR 42501 account_restricted');
  perform pg_temp.chk('suspended: messages hidden (RLS)', pg_temp.q(b, $q$select count(*)::text from public.messages$q$), '0');
  perform pg_temp.chk('suspended: friendships hidden (RLS)', pg_temp.q(b, $q$select count(*)::text from public.friendships$q$), '0');
  perform pg_temp.chk('suspended: cannot edit profile', pg_temp.q(b, format($q$update public.profiles set bio = 'x' where id = %L returning bio$q$, b)), 'ERR 42501 account_restricted');
  begin
    perform set_config('request.jwt.claims', json_build_object('sub', b, 'role', 'authenticated')::text, true);
    update public.streaks set current_streak = current_streak where user_id = b;
    perform pg_temp.chk('suspended: learning writes refused (guard trigger)', 'written', 'refused');
  exception when others then perform pg_temp.chk('suspended: learning writes refused (guard trigger)', sqlerrm, 'account_restricted');
  end;
  perform set_config('request.jwt.claims', '', true);
  perform pg_temp.chk('A (active) still uses Community', pg_temp.q(a, $q$select (public.list_conversations()->>'ok')$q$), 'true');
  perform pg_temp.chk('appeal too short', pg_temp.q(b, $q$select public.submit_appeal('sorry')->>'error'$q$), 'too_short');
  appeal := (pg_temp.q(b, $q$select public.submit_appeal('I am sorry, it was a misunderstanding between friends.')->>'appeal_id'$q$))::uuid;
  perform pg_temp.chk('appeal submitted', (appeal is not null)::text, 'true');
  perform pg_temp.chk('one pending appeal only', pg_temp.q(b, $q$select public.submit_appeal('Please, another appeal right away...')->>'error'$q$), 'appeal_pending');
  perform pg_temp.chk('active user cannot appeal', pg_temp.q(a, $q$select public.submit_appeal('I would like to appeal nothing at all.')->>'error'$q$), 'not_restricted');
  perform pg_temp.chk('owner sees the appeal', pg_temp.q(o, $q$select public.admin_list_appeals('pending')->'items'->0->'user'->>'username'$q$), 'AdmTestB');

  -- ---------- Bans & conflicts ----------
  perform pg_temp.chk('ban C', pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'ban', 'Spam bot')->>'status'$q$, c)), 'banned');
  perform pg_temp.chk('suspend a banned user refused', pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'suspend', 'again', 24)->>'error'$q$, c)), 'already_banned');
  perform pg_temp.chk('ban twice refused', pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'ban', 'again')->>'error'$q$, c)), 'already_banned');
  perform pg_temp.chk('reactivate active refused', pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'reactivate', 'nothing')->>'error'$q$, a)), 'already_active');
  perform pg_temp.chk('banned: cannot use Community', pg_temp.q(c, $q$select public.get_friends_overview()::text$q$), 'ERR 42501 account_restricted');
  perform pg_temp.chk('banned user may still appeal', pg_temp.q(c, $q$select public.get_my_account_status()->>'can_appeal'$q$), 'true');
  perform pg_temp.chk('reactivate C (owner)', pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'reactivate', 'Mistake')->>'status'$q$, c)), 'active');

  -- ---------- Admin role (delegation) limits ----------
  update public.profiles set role = 'admin' where id = d;
  perform pg_temp.chk('admin whoami', pg_temp.q(d, $q$select public.admin_whoami()->>'role'$q$), 'admin');
  perform pg_temp.chk('admin cannot ban', pg_temp.q(d, format($q$select public.admin_moderate_user(%L, 'ban', 'test')->>'error'$q$, a)), 'owner_only');
  perform pg_temp.chk('admin cannot suspend > 30 days', pg_temp.q(d, format($q$select public.admin_moderate_user(%L, 'suspend', 'test', 1000)->>'error'$q$, a)), 'owner_only');
  perform pg_temp.chk('admin cannot touch the owner', pg_temp.q(d, format($q$select public.admin_moderate_user(%L, 'warn', 'test')->>'error'$q$, o)), 'protected_account');
  perform pg_temp.chk('admin cannot read audit log', pg_temp.q(d, $q$select public.admin_list_audit()::text$q$), 'ERR 42501 not_authorized');
  perform pg_temp.chk('admin cannot decide appeals', pg_temp.q(d, format($q$select public.admin_decide_appeal(%L, true, 'ok ok')::text$q$, appeal)), 'ERR 42501 not_authorized');
  perform pg_temp.chk('admin cannot publish', pg_temp.q(d, format($q$select public.admin_set_published('unit', %L, true, 'x x x')::text$q$, (select id from public.units limit 1))), 'ERR 42501 not_authorized');
  perform pg_temp.chk('admin cannot see emails', pg_temp.q(d, $q$select coalesce(public.admin_list_users('admtestb')->'items'->0->>'email', 'hidden')$q$), 'hidden');
  perform pg_temp.chk('admin can suspend a user up to 30 days', pg_temp.q(d, format($q$select public.admin_moderate_user(%L, 'suspend', 'test', 24)->>'status'$q$, a)), 'suspended');
  perform pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'reactivate', 'test done')::text$q$, a));

  -- ---------- Reports, evidence, privacy ----------
  rep := (pg_temp.q(a, format($q$select public.report_message_v2(%L, 'harassment', 'Keeps insulting me', false, 2)->>'report_id'$q$, msg)))::uuid;
  perform pg_temp.chk('A reported B''s message with 2 context messages', (select count(*)::text from public.report_evidence where report_id = rep), '3');
  perform pg_temp.chk('evidence: exact reported message', (select body from public.report_evidence where report_id = rep and is_reported_message), 'the offending message');
  perform pg_temp.chk('evidence never includes later messages', (select count(*)::text from public.report_evidence where report_id = rep and body = 'secret after report'), '0');
  perform pg_temp.chk('reporter cannot change report', pg_temp.q(a, format($q$update public.user_reports set status = 'dismissed' where id = %L returning 1$q$, rep)), 'ERR 42501%');
  perform pg_temp.chk('owner lists pending report', pg_temp.q(o, $q$select public.admin_list_reports('pending', 'admtestb')->'items'->0->>'reason'$q$), 'harassment');
  perform pg_temp.chk('previous violations counted', pg_temp.q(o, $q$select public.admin_list_reports('pending', 'admtestb')->'items'->0->>'previous_violations'$q$), '2');
  perform pg_temp.chk('report detail shows evidence', pg_temp.q(o, format($q$select jsonb_array_length(public.admin_get_report(%L)->'evidence')::text$q$, rep)), '3');
  perform pg_temp.chk('viewing evidence is audited', (select count(*)::text from public.admin_audit_log where action = 'report.view' and target_id = rep::text), '1');
  perform pg_temp.chk('owner cannot read private messages directly', pg_temp.q(o, $q$select count(*)::text from public.messages$q$), '0');
  perform pg_temp.chk('conversation list = metadata only',
    pg_temp.q(o, $q$select (public.admin_list_conversations('admtest')::text like '%secret after report%')::text$q$), 'false');
  perform pg_temp.chk('conversation metadata counts', pg_temp.q(o, $q$select public.admin_list_conversations('admtest')->'items'->0->>'message_count'$q$), '5');
  perform pg_temp.chk('dismiss needs a note', pg_temp.q(o, format($q$select public.admin_update_report(%L, 'dismissed')->>'error'$q$, rep)), 'reason_required');
  perform pg_temp.chk('mark under review', pg_temp.q(o, format($q$select public.admin_update_report(%L, 'under_review', 'Looking at it')->>'status'$q$, rep)), 'under_review');
  perform pg_temp.chk('internal note', pg_temp.q(o, format($q$select public.admin_note_report(%L, 'Second insult this week')->>'ok'$q$, rep)), 'true');

  -- message moderation
  perform pg_temp.chk('hide the reported message', pg_temp.q(o, format($q$select public.admin_hide_message(%L, 'Insult')->>'hidden'$q$, rep)), 'true');
  perform pg_temp.chk('participants see the placeholder',
    pg_temp.q(a, format($q$select body from public.messages where id = %L$q$, msg)), 'Message removed by a moderator');
  perform pg_temp.chk('original kept for review only', (select original_body from public.message_moderation where message_id = msg), 'the offending message');
  perform pg_temp.chk('hide twice refused', pg_temp.q(o, format($q$select public.admin_hide_message(%L, 'Insult')->>'error'$q$, rep)), 'already_hidden');
  perform pg_temp.chk('action from report marks it actioned',
    pg_temp.q(o, format($q$select public.admin_moderate_user(%L, 'warn', 'Second warning', null, %L)->>'status'$q$, b, rep)), 'suspended');
  perform pg_temp.chk('report actioned', (select status from public.user_reports where id = rep), 'actioned');
  perform pg_temp.chk('decided report: admin cannot reopen', pg_temp.q(d, format($q$select public.admin_update_report(%L, 'under_review', 'x')->>'error'$q$, rep)), 'already_decided');
  perform pg_temp.chk('owner restores message', pg_temp.q(o, format($q$select public.admin_restore_message(%L, 'Context showed a joke')->>'hidden'$q$, rep)), 'false');
  perform pg_temp.chk('message text back', (select body from public.messages where id = msg), 'the offending message');

  -- ---------- Appeal decision ----------
  perform pg_temp.chk('appeal needs a note', pg_temp.q(o, format($q$select public.admin_decide_appeal(%L, true, '')->>'error'$q$, appeal)), 'reason_required');
  perform pg_temp.chk('accept appeal', pg_temp.q(o, format($q$select public.admin_decide_appeal(%L, true, 'First offence')->>'status'$q$, appeal)), 'accepted');
  perform pg_temp.chk('B active again', pg_temp.q(b, $q$select public.get_my_account_status()->>'status'$q$), 'active');
  perform pg_temp.chk('B can chat again', pg_temp.q(b, format($q$select public.send_message(%L, gen_random_uuid(), 'thanks')->>'ok'$q$, conv)), 'true');
  perform pg_temp.chk('appeal decided once', pg_temp.q(o, format($q$select public.admin_decide_appeal(%L, false, 'again')->>'error'$q$, appeal)), 'already_decided');

  -- ---------- Categories ----------
  perform pg_temp.chk('deactivate spam', pg_temp.q(o, $q$select public.admin_save_report_category('spam', 'Spam', null, false)->>'ok'$q$), 'true');
  perform pg_temp.chk('inactive category refused', pg_temp.q(a, format($q$select public.report_user(%L, 'spam')->>'error'$q$, c)), 'invalid_reason');
  perform pg_temp.chk('form lists active categories', pg_temp.q(a, $q$select jsonb_array_length(public.get_report_categories()->'items')::text$q$), '5');
  perform pg_temp.chk('new category', pg_temp.q(o, $q$select public.admin_save_report_category('cheating', 'Cheating', 'Abusing the app', true)->>'ok'$q$), 'true');
  perform pg_temp.chk('report with new category', pg_temp.q(a, format($q$select public.report_user(%L, 'cheating')->>'ok'$q$, c)), 'true');

  -- ---------- Content ----------
  perform pg_temp.chk('content list', pg_temp.q(o, $q$select (jsonb_array_length(public.admin_list_content()->'units') > 0)::text$q$), 'true');
  perform pg_temp.chk('publish needs a reason', pg_temp.q(o, format($q$select public.admin_set_published('lesson', %L, true, '')->>'error'$q$,
    (select id from public.lessons where not is_published limit 1))), 'reason_required');
  perform pg_temp.chk('owner toggles a lesson (rolled back)', pg_temp.q(o, format($q$select public.admin_set_published('lesson', %L, true, 'test toggle')->>'is_published'$q$,
    (select id from public.lessons where not is_published limit 1))), 'true');

  -- ---------- Analytics accuracy ----------
  perform pg_temp.chk('overview: total users', pg_temp.q(o, $q$select public.admin_overview(30)->>'total_users'$q$), (select count(*)::text from public.profiles));
  perform pg_temp.chk('overview: messages', pg_temp.q(o, $q$select public.admin_overview(30)->>'messages_total'$q$), (select count(*)::text from public.messages));
  perform pg_temp.chk('overview: pending reports', pg_temp.q(o, $q$select public.admin_overview(30)->>'reports_pending'$q$),
    (select count(*)::text from public.user_reports where status in ('open', 'under_review')));
  perform pg_temp.chk('overview: friendships', pg_temp.q(o, $q$select public.admin_overview(30)->>'friendships'$q$), (select count(*)::text from public.friendships));
  perform pg_temp.chk('series: registrations sum', pg_temp.q(o, $q$select sum((x->>'value')::int)::text from jsonb_array_elements(public.admin_timeseries('registrations', 90)->'items') x$q$),
    (select count(*)::text from auth.users where created_at >= ((now() at time zone 'utc')::date - 89)));
  perform pg_temp.chk('series: 30 days', pg_temp.q(o, $q$select jsonb_array_length(public.admin_timeseries('messages', 30)->'items')::text$q$), '30');
  perform pg_temp.chk('analytics: categories', pg_temp.q(o, $q$select (jsonb_array_length(public.admin_analytics(30)->'report_categories') >= 6)::text$q$), 'true');

  -- ---------- Audit ----------
  perform pg_temp.chk('actions audited', (select (count(*) >= 15)::text from public.admin_audit_log where actor_id = o), 'true');
  perform pg_temp.chk('audit has previous/new state', (select (previous_state->>'effective_status') || '>' || (new_state->>'effective_status')
     from public.admin_audit_log where action = 'user.suspend' and target_id = b::text order by id limit 1), 'active>suspended');
  perform pg_temp.chk('owner reads audit', pg_temp.q(o, $q$select (public.admin_list_audit()->>'total')::int > 0$q$), 'true');
  perform pg_temp.chk('owner cannot edit audit via API', pg_temp.q(o, $q$update public.admin_audit_log set reason = 'x' returning 1$q$), 'ERR 42501%');
  begin
    update public.admin_audit_log set reason = 'tampered' where actor_id = o;
    perform pg_temp.chk('audit append-only (SQL)', 'edited', 'refused');
  exception when others then perform pg_temp.chk('audit append-only (SQL)', sqlerrm, 'audit records are append-only');
  end;
  begin
    update public.moderation_actions set reason = 'tampered' where target_user_id = b;
    perform pg_temp.chk('moderation history append-only (SQL)', 'edited', 'refused');
  exception when others then perform pg_temp.chk('moderation history append-only (SQL)', sqlerrm, 'moderation history is append-only');
  end;

  perform pg_temp.chk('learning data unchanged (except the rolled-back toggle)', learning_before,
    concat_ws('/', (select count(*) from public.lessons), (select count(*) from public.exercises), (select count(*) from public.user_progress),
      (select count(*) from public.lesson_sessions), (select count(*) from public.xp_transactions),
      (select string_agg(id::text || case when id = (select id from public.lessons where title like '%question bank%') then 'false' else is_published::text end, ',' order by id) from public.lessons)));

  select string_agg(line, E'\n' order by n) || E'\n' ||
         case when bool_and(ok) then 'ALL PASSED (' || count(*) || ' checks)' else count(*) filter (where not ok) || ' FAILED of ' || count(*) end
    into report from t_report;
  raise exception '%', 'TEST REPORT (rolled back)' || E'\n' || report;
end $$;
