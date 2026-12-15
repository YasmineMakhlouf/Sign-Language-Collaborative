-- Rolled-back test of migration push_notifications. SAFE TO RUN: temporary users only; ends with 'TEST REPORT'
-- (everything rolled back). Expected: "... ALL PASSED".
create temp table if not exists t_report (n serial, ok boolean, line text);
create or replace function pg_temp.new_user(p_email text, p_username text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_email, '', now(), '{}',
          jsonb_build_object('display_name', p_username), now(), now());
  update public.profiles set username = p_username where id = v;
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
create or replace function pg_temp.qr(p_role text, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  perform set_config('request.jwt.claims', json_build_object('role', p_role)::text, true);
  execute format('set local role %I', p_role);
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
create or replace function pg_temp.pending(p_user uuid) returns text language sql as $$
  select count(*)::text from public.push_outbox o join public.push_devices d on d.id = o.device_id
   where d.user_id = p_user and o.status = 'pending';
$$;

do $$
declare
  a uuid; b uuid;
  ta text := 'tokA_' || repeat('a', 40);
  tb text := 'tokB_' || repeat('b', 40);
  tb2 text := 'tokB2_' || repeat('c', 40);
  ia text := 'inst-a-' || substr(md5(random()::text), 1, 20);
  ib text := 'inst-b-' || substr(md5(random()::text), 1, 20);
  ib2 text := 'inst-b2-' || substr(md5(random()::text), 1, 20);
  conv uuid := gen_random_uuid();
  jobs jsonb;
  job jsonb;
  n1 uuid; n2 uuid;
  t text;
  secret text;
  report text;
  existing text := (select count(*) || ':' || count(*) filter (where read_at is null) from public.notifications);
begin
  update public.push_outbox set status = 'skipped', last_error = 'test_isolation' where status in ('pending', 'sending');
  a := pg_temp.new_user('push_a@example.invalid', 'PushAlpha');
  b := pg_temp.new_user('push_b@example.invalid', 'PushBravo');

  perform pg_temp.chk('anon cannot register', pg_temp.qr('anon', format($q$select public.register_push_device(%L, %L, 'android')::text$q$, ia, ta)), 'ERR 42501%');
  perform pg_temp.chk('invalid installation id refused', pg_temp.q(a, format($q$select public.register_push_device('x', %L, 'android')->>'error'$q$, ta)), 'invalid');
  perform pg_temp.chk('invalid token refused', pg_temp.q(a, format($q$select public.register_push_device(%L, 'bad token!', 'android')->>'error'$q$, ia)), 'invalid');
  perform pg_temp.chk('invalid platform refused', pg_temp.q(a, format($q$select public.register_push_device(%L, %L, 'web')->>'error'$q$, ia, ta)), 'invalid');
  perform pg_temp.chk('A registers (Arabic)', pg_temp.q(a, format($q$select public.register_push_device(%L, %L, 'android', 'ar', '1.0')->>'ok'$q$, ia, ta)), 'true');
  t := pg_temp.q(a, format($q$select public.register_push_device(%L, %L, 'android', 'ar', '1.0')->>'ok'$q$, ia, ta));
  perform pg_temp.chk('A registers again: no duplicate row', t || (select count(*)::text from public.push_devices where user_id = a), 'true1');
  perform pg_temp.chk('B registers (English)', pg_temp.q(b, format($q$select public.register_push_device(%L, %L, 'android', 'en')->>'ok'$q$, ib, tb)), 'true');

  perform pg_temp.chk('client cannot read device tokens', pg_temp.q(a, $q$select count(*)::text from public.push_devices$q$), 'ERR 42501%');
  perform pg_temp.chk('client cannot update device tokens', pg_temp.q(a, $q$update public.push_devices set user_id = user_id returning 1$q$), 'ERR 42501%');
  perform pg_temp.chk('client cannot read the outbox', pg_temp.q(a, $q$select count(*)::text from public.push_outbox$q$), 'ERR 42501%');
  perform pg_temp.chk('client cannot read push texts', pg_temp.q(a, $q$select count(*)::text from public.push_texts$q$), 'ERR 42501%');
  perform pg_temp.chk('client cannot claim jobs', pg_temp.q(a, $q$select public.push_claim(10)::text$q$), 'ERR 42501%');
  perform pg_temp.chk('client cannot complete jobs', pg_temp.q(a, $q$select public.push_complete('[]')::text$q$), 'ERR 42501%');
  perform pg_temp.chk('client cannot check the dispatch secret', pg_temp.q(a, $q$select public.push_verify_dispatch_secret('x')::text$q$), 'ERR 42501%');
  perform pg_temp.chk('client cannot kick the dispatcher', pg_temp.q(a, $q$select public.push_kick()::text$q$), 'ERR 42501%');
  perform pg_temp.chk('anon cannot claim jobs', pg_temp.qr('anon', $q$select public.push_claim(10)::text$q$), 'ERR 42501%');

  select s.decrypted_secret into secret from vault.decrypted_secrets s where s.name = 'push_dispatch_secret';
  perform pg_temp.chk('dispatch secret generated', (length(secret) >= 64)::text, 'true');
  perform pg_temp.chk('service role: wrong secret refused', pg_temp.qr('service_role', $q$select public.push_verify_dispatch_secret('wrong-secret-wrong-secret-wrong-secret')::text$q$), 'false');
  perform pg_temp.chk('service role: right secret accepted', pg_temp.qr('service_role', format($q$select public.push_verify_dispatch_secret(%L)::text$q$, secret)), 'true');

  insert into public.friend_requests (sender_id, receiver_id, status) values (a, b, 'pending');
  perform pg_temp.chk('friend request: in-app notification for B', (select count(*)::text from public.notifications where user_id = b and type = 'friend_request'), '1');
  perform pg_temp.chk('friend request: one push queued for B', pg_temp.pending(b), '1');
  perform pg_temp.chk('friend request: nothing queued for the sender', pg_temp.pending(a), '0');
  perform public.notify(b, 'friend_request', 'again', 'again', '{}'::jsonb,
    (select dedupe_key from public.notifications where user_id = b and type = 'friend_request'), a);
  perform pg_temp.chk('repeated event: no second push', pg_temp.pending(b), '1');

  jobs := pg_temp.qr('service_role', 'select public.push_claim(50)::text')::jsonb;
  perform pg_temp.chk('claim returns the job', jsonb_array_length(jobs)::text, '1');
  job := jobs->0;
  perform pg_temp.chk('job goes to B''s token only', job->>'token', tb);
  perform pg_temp.chk('English title for B', job->>'title', 'New Friend Request');
  perform pg_temp.chk('English body names the sender', job->>'body', '%PushAlpha% sent you a friend request.');
  perform pg_temp.chk('data: recipient is B', job->'data'->>'recipient_id', b::text);
  perform pg_temp.chk('data: opens the requests tab', (job->'data'->>'screen') || '/' || (job->'data'->>'tab'), 'community/requests');
  perform pg_temp.chk('friend request channel is social / high', (job->>'channel') || '/' || (job->>'priority'), 'social/high');
  perform pg_temp.chk('claimed job is locked', (select status from public.push_outbox where id = (job->>'id')::bigint), 'sending');
  perform pg_temp.chk('a second claim gets nothing', jsonb_array_length(pg_temp.qr('service_role', 'select public.push_claim(50)::text')::jsonb)::text, '0');
  perform pg_temp.chk('complete: sent', pg_temp.qr('service_role', format($q$select public.push_complete('[{"id": %s, "outcome": "sent"}]')->>'updated'$q$, job->>'id')), '1');
  perform pg_temp.chk('sent is final', (select status from public.push_outbox where id = (job->>'id')::bigint), 'sent');
  perform pg_temp.chk('completing twice changes nothing', pg_temp.qr('service_role', format($q$select public.push_complete('[{"id": %s, "outcome": "retry"}]')->>'updated'$q$, job->>'id')), '0');
  perform pg_temp.chk('push did not mark the notification read', (select (read_at is null)::text from public.notifications where user_id = b and type = 'friend_request'), 'true');

  update public.friend_requests set status = 'accepted' where sender_id = a and receiver_id = b;
  jobs := pg_temp.qr('service_role', 'select public.push_claim(50)::text')::jsonb;
  perform pg_temp.chk('accepted: push to the sender (Arabic)', (jobs->0->>'token') || '|' || (jobs->0->>'title'), ta || '|تم قبول طلب الصداقة');
  perform pg_temp.chk('accepted: Arabic body with isolated name', jobs->0->>'body', 'تمت الموافقة على طلب صداقتك مع ' || chr(8296) || 'PushBravo' || chr(8297) || '.');
  perform pg_temp.qr('service_role', format($q$select public.push_complete('[{"id": %s, "outcome": "sent"}]')::text$q$, jobs->0->>'id'));

  n1 := public.notify(a, 'new_message', 'PushBravo', 'very private text', jsonb_build_object('screen', 'chat', 'conversation_id', conv, 'user_id', b, 'message_id', gen_random_uuid()),
                      'conversation:' || conv, b, true);
  perform pg_temp.chk('message: one push queued', pg_temp.pending(a), '1');
  perform pg_temp.chk('own message: nothing queued for the sender', (select public.notify(b, 'new_message', 'x', 'x', '{}'::jsonb, 'conversation:self', b, true) is null)::text || pg_temp.pending(b), 'true0');
  perform public.notify(a, 'new_message', 'PushBravo', 'second private text', jsonb_build_object('screen', 'chat', 'conversation_id', conv, 'user_id', b, 'message_id', gen_random_uuid()),
                        'conversation:' || conv, b, true);
  update public.notifications set created_at = clock_timestamp() where id = n1;
  perform pg_temp.chk('same conversation: one history row', (select count(*)::text from public.notifications where user_id = a and dedupe_key = 'conversation:' || conv), '1');
  jobs := pg_temp.qr('service_role', 'select public.push_claim(50)::text')::jsonb;
  perform pg_temp.chk('burst: only the newest message is sent', jsonb_array_length(jobs)::text || '/' ||
    (select count(*)::text from public.push_outbox o where o.notification_id = n1 and o.last_error = 'superseded'), '1/1');
  job := jobs->0;
  perform pg_temp.chk('message title in Arabic', job->>'title', 'رسالة جديدة');
  perform pg_temp.chk('message body names the sender', job->>'body', 'لديك رسالة جديدة من%PushBravo%');
  perform pg_temp.chk('private text never in the push', (strpos(job::text, 'private text') = 0)::text, 'true');
  perform pg_temp.chk('message tag collapses per conversation', job->>'tag', 'conversation:' || conv);
  perform pg_temp.chk('message data opens the conversation', job->'data'->>'conversation_id', conv::text);

  t := pg_temp.qr('service_role', format($q$select public.push_complete('[{"id": %s, "outcome": "retry", "error": "UNAVAILABLE"}]')->>'updated'$q$, job->>'id'));
  perform pg_temp.chk('retry: back to pending later', t || (select status || (next_attempt_at > now())::text from public.push_outbox where id = (job->>'id')::bigint), '1pendingtrue');
  update public.push_outbox set next_attempt_at = now(), attempts = 5 where id = (job->>'id')::bigint;
  jobs := pg_temp.qr('service_role', 'select public.push_claim(50)::text')::jsonb;
  perform pg_temp.qr('service_role', format($q$select public.push_complete('[{"id": %s, "outcome": "retry"}]')::text$q$, jobs->0->>'id'));
  perform pg_temp.chk('retries are limited', (select status from public.push_outbox where id = (jobs->0->>'id')::bigint), 'failed');

  perform pg_temp.chk('B adds a second phone', pg_temp.q(b, format($q$select public.register_push_device(%L, %L, 'android', 'en')->>'ok'$q$, ib2, tb2)), 'true');
  perform public.notify(b, 'achievement_unlocked', 'Achievement unlocked: First Steps', 'x', jsonb_build_object('screen', 'achievements', 'code', 'first_steps'), 'achievement:test_first_steps');
  perform pg_temp.chk('two phones: two pushes', pg_temp.pending(b), '2');
  jobs := pg_temp.qr('service_role', 'select public.push_claim(50)::text')::jsonb;
  perform pg_temp.chk('achievement text names the badge', jobs->0->>'title' || ' / ' || (jobs->0->>'body'), 'Achievement Unlocked / You earned "First Steps".');
  perform pg_temp.chk('achievement channel', jobs->0->>'channel', 'achievements');
  perform pg_temp.chk('invalid token: reported', pg_temp.qr('service_role', format($q$select public.push_complete('[{"id": %s, "outcome": "invalid_token", "error": "UNREGISTERED"}, {"id": %s, "outcome": "sent"}]')->>'updated'$q$,
    jobs->0->>'id', jobs->1->>'id')), '2');
  perform pg_temp.chk('invalid token: device deactivated, token removed', (select count(*)::text from public.push_devices where user_id = b and not active and fcm_token is null and deactivated_reason = 'invalid_token'), '1');

  update public.push_devices set fcm_token = tb, active = true, deactivated_at = null, deactivated_reason = null where installation_id = ib;
  update public.push_devices set fcm_token = tb2, active = true, deactivated_at = null, deactivated_reason = null where installation_id = ib2;
  perform pg_temp.chk('push off: saved', pg_temp.q(b, $q$select public.set_notification_preferences('{"push": false}')->>'push'$q$), 'false');
  perform pg_temp.chk('push off: other preferences kept', pg_temp.q(b, $q$select (public.get_notification_preferences()->>'friends') || (public.get_notification_preferences()->>'enabled')$q$), 'truetrue');
  perform public.notify(b, 'achievement_unlocked', 'Achievement unlocked: Perfect Score', 'x', jsonb_build_object('screen', 'achievements', 'code', 'perfect_score'), 'achievement:test_perfect');
  perform pg_temp.chk('push off: history still created', (select count(*)::text from public.notifications where user_id = b and dedupe_key = 'achievement:test_perfect'), '1');
  perform pg_temp.chk('push off: nothing queued', pg_temp.pending(b), '0');
  perform pg_temp.q(b, $q$select public.set_notification_preferences('{"push": true, "achievements": false}')::text$q$);
  perform pg_temp.chk('category off: no notification, no push', (public.notify(b, 'achievement_unlocked', 't', 'x', '{}'::jsonb, 'achievement:test_off') is null)::text || pg_temp.pending(b), 'true0');
  perform pg_temp.q(b, $q$select public.set_notification_preferences('{"achievements": true}')::text$q$);
  perform pg_temp.chk('unknown preference key refused', pg_temp.q(b, $q$select public.set_notification_preferences('{"pushy": true}')->>'ok'$q$), 'false');

  n1 := public.notify(b, 'weekly_results', 'Top 3 last week: #2!', 'x', jsonb_build_object('screen', 'leaderboard', 'week', -1, 'rank', 2, 'xp', 50), 'weekly:test');
  perform pg_temp.q(b, format($q$select public.mark_notifications_read(array[%L]::uuid[])::text$q$, n1));
  jobs := pg_temp.qr('service_role', 'select public.push_claim(50)::text')::jsonb;
  perform pg_temp.chk('read before sending: skipped', jsonb_array_length(jobs)::text || (select count(*)::text from public.push_outbox where notification_id = n1 and last_error = 'read'), '02');
  perform pg_temp.chk('weekly results text (English)', (public.push_render(n1, 'en')).body, 'Last week you finished #2 with 50 XP.');
  perform pg_temp.chk('weekly results text (Arabic)', (public.push_render(n1, 'ar')).title, 'النتائج الأسبوعية');
  n2 := public.notify(b, 'achievement_unlocked', 'Achievement unlocked: First Steps', 'x', jsonb_build_object('screen', 'achievements', 'code', 'first_steps'), 'achievement:test_ar');
  perform pg_temp.chk('Arabic badge name from the app translations', (public.push_render(n2, 'ar')).body, 'حصلت على إنجاز «الخطوات الأولى».');
  n2 := public.notify(b, 'learning_reminder', 'Keep your 4-day streak!', 'x', jsonb_build_object('screen', 'roadmap'), 'reminder:test');
  perform pg_temp.chk('streak reminder text', (public.push_render(n2, 'en')).title, 'Keep your 4-day streak!');
  n2 := public.notify(b, 'announcement', 'Hello learners', 'News body', '{}'::jsonb, 'announce:test');
  perform pg_temp.chk('unknown type falls back to stored text', (public.push_render(n2, 'ar')).title, 'Hello learners');
  perform pg_temp.qr('service_role', 'select public.push_claim(50)::text');
  update public.push_outbox set status = 'skipped' where status = 'sending';

  t := pg_temp.q(a, format($q$select public.unregister_push_device(%L)->>'ok'$q$, ib2));
  perform pg_temp.chk('A cannot unregister B''s phone', t || (select active::text from public.push_devices where installation_id = ib2), 'truetrue');
  t := pg_temp.q(b, format($q$select public.unregister_push_device(%L)->>'ok'$q$, ib));
  perform pg_temp.chk('B signs out on phone 1', t || (select (not active and fcm_token is null)::text from public.push_devices where installation_id = ib), 'truetrue');
  t := pg_temp.q(a, format($q$select public.register_push_device(%L, %L, 'android', 'en')->>'ok'$q$, ib2, tb2));
  perform pg_temp.chk('account switch: A signs in on B''s phone 2', t || (select (user_id = a)::text from public.push_devices where installation_id = ib2), 'truetrue');
  perform public.notify(b, 'achievement_unlocked', 't', 'x', jsonb_build_object('code', 'streak_3'), 'achievement:test_switch');
  perform pg_temp.chk('after the switch B gets nothing on that phone', pg_temp.pending(b), '0');
  t := pg_temp.q(b, format($q$select public.register_push_device(%L, %L, 'android', 'en')->>'ok'$q$, ib, ta));
  perform pg_temp.chk('token moved to another installation', t || (select (not active and fcm_token is null and deactivated_reason = 'token_moved')::text from public.push_devices where installation_id = ia), 'truetrue');

  perform pg_temp.chk('in-app list still works', pg_temp.q(b, $q$select (public.get_notifications(null, null, 30)->>'ok')$q$), 'true');
  perform pg_temp.chk('in-app unread still counted', pg_temp.q(b, $q$select ((public.get_notification_summary()->>'unread')::int > 0)::text$q$), 'true');
  t := pg_temp.q(b, $q$select public.mark_all_notifications_read()->>'ok'$q$);
  perform pg_temp.chk('mark all read still works', t || (select count(*)::text from public.notifications where user_id = b and read_at is null), 'true0');
  perform pg_temp.chk('reminder generator runs', (public.push_generate_reminders() >= 0)::text, 'true');
  perform public.push_sweep();
  perform pg_temp.chk('cron jobs scheduled', (select count(*)::text from cron.job where jobname in ('push-dispatch-sweep', 'push-learning-reminders')), '2');
  perform pg_temp.chk('existing users'' notifications untouched', (select count(*) || ':' || count(*) filter (where read_at is null) from public.notifications n where n.user_id not in (a, b)), existing);

  select string_agg(line, E'\n' order by n) || E'\n' ||
         case when bool_and(ok) then count(*) || '/' || count(*) || ' ALL PASSED' else (count(*) filter (where ok)) || '/' || count(*) || ' passed' end
    into report from t_report;
  raise exception 'TEST REPORT%', E'\n' || report;
end $$;
