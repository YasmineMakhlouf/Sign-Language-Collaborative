-- Rolled-back test of migrations gamify_1_achievements, community_reactions_replies, notifications_center,
-- weekly_leaderboard. SAFE TO RUN: temporary users only; ends with 'TEST REPORT' (everything rolled back).
-- Expected: "... ALL PASSED".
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
create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns void language plpgsql as $$
begin
  insert into t_report (ok, line) values (p_actual like p_expected, case when p_actual like p_expected then 'PASS  ' || p_label
    else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end);
end $$;
create or replace function pg_temp.friends(a uuid, b uuid) returns void language sql as $$
  insert into public.friendships (user_low, user_high) values (least(a, b), greatest(a, b)) on conflict do nothing;
$$;

do $$
declare
  a uuid; b uuid; c uuid; d uuid;
  quiz uuid := (select l.id from public.lessons l join public.units u on u.id = l.unit_id where u.title = 'Numbers' and l.lesson_type = 'quiz' and l.is_published limit 1);
  l1 uuid := (select l.id from public.lessons l join public.units u on u.id = l.unit_id where u.title = 'Numbers' and l.title = 'Numbers 0–5' limit 1);
  ex uuid;
  s uuid;
  conv uuid; conv_bc uuid;
  m1 uuid; m2 uuid; m3 uuid; mc uuid;
  xp_before bigint;
  lifetime bigint;
  report text;
  t text;
  week_start timestamptz := public.week_start_utc(now());
begin
  a := pg_temp.new_user('gs_a@example.invalid', 'GsAlpha');
  b := pg_temp.new_user('gs_b@example.invalid', 'GsBravo');
  c := pg_temp.new_user('gs_c@example.invalid', 'GsCharlie');
  d := pg_temp.new_user('gs_d@example.invalid', 'GsDelta');

  -- ================= Achievements =================
  -- 10 from gamify_1_achievements + 2 from letters_unit (Letter Explorer, Alphabet Master).
  -- 12 original + 3 sign games (game_first, game_explorer, speed_15) + 2 Health (health_explorer, health_master)
  perform pg_temp.chk('catalog has the 17 achievements', (select count(*)::text from public.badges where is_active), '17');
  perform pg_temp.chk('new user: nothing earned', pg_temp.q(a, $q$select public.get_achievements()->>'earned'$q$), '0');
  perform pg_temp.chk('client cannot insert badges', pg_temp.q(a, format($q$insert into public.user_badges (user_id, badge_id) select %L, id from public.badges limit 1 returning 1$q$, a)), 'ERR 42501%');
  perform pg_temp.chk('client cannot insert XP', pg_temp.q(a, format($q$insert into public.xp_transactions (user_id, source_type, amount, award_key) values (%L, 'bonus', 999, 'x') returning 1$q$, a)), 'ERR 42501%');
  perform pg_temp.chk('client cannot call award_achievements', pg_temp.q(a, format($q$select public.award_achievements(%L)::text$q$, a)), 'ERR 42501%');

  -- A finished lesson session (as submit_lesson does): progress + XP, then the session update fires the trigger.
  insert into public.user_progress (user_id, lesson_id, status, best_score, attempts_count, first_completed_at, last_played_at)
    values (a, l1, 'completed', 100, 1, now(), now());
  insert into public.xp_transactions (user_id, source_type, source_id, amount, award_key) values (a, 'lesson', l1, 10, 'lesson:' || l1 || ':' || a);
  insert into public.lesson_sessions (user_id, lesson_id, status) values (a, l1, 'in_progress') returning id into s;
  update public.lesson_sessions set status = 'completed', completed_at = now() where id = s;
  perform pg_temp.chk('lesson completion unlocks First Steps + Number Explorer',
    (select string_agg(b.code, ',' order by b.sort_order) from public.user_badges ub join public.badges b on b.id = ub.badge_id where ub.user_id = a),
    'first_steps,number_explorer');
  perform pg_temp.chk('bonus XP awarded once each (10 + 15)',
    (select sum(amount)::text from public.xp_transactions where user_id = a and source_type = 'achievement'), '25');

  -- Repeats / retries / concurrency-safe re-evaluation
  perform public.award_achievements(a);
  perform public.award_achievements(a);
  insert into public.lesson_sessions (user_id, lesson_id, status) values (a, l1, 'in_progress') returning id into s;
  update public.lesson_sessions set status = 'completed', completed_at = now() where id = s;
  perform pg_temp.chk('repeating the lesson unlocks nothing twice', (select count(*)::text from public.user_badges where user_id = a), '2');
  perform pg_temp.chk('bonus XP not awarded twice', (select sum(amount)::text from public.xp_transactions where user_id = a and source_type = 'achievement'), '25');
  perform pg_temp.chk('sync_achievements returns uncelebrated', pg_temp.q(a, $q$select jsonb_array_length(public.sync_achievements()->'uncelebrated')::text$q$), '2');
  perform pg_temp.chk('mark celebrated', pg_temp.q(a, $q$select public.mark_achievements_celebrated(array['first_steps','number_explorer'])->>'ok'$q$), 'true');
  perform pg_temp.chk('celebrated ones are not shown again', pg_temp.q(a, $q$select jsonb_array_length(public.sync_achievements()->'uncelebrated')::text$q$), '0');

  -- Century Club counts base XP only: 90 more lesson XP (total 100 base) unlocks; bonuses alone never do.
  perform pg_temp.chk('bonus XP does not count toward Century Club', pg_temp.q(a,
    $q$select (i->>'progress') from jsonb_array_elements(public.get_achievements()->'items') i where i->>'code' = 'century_club'$q$), '10');
  insert into public.xp_transactions (user_id, source_type, amount, award_key) values (a, 'adjustment', 90, 'test:base:' || a);
  perform public.award_achievements(a);
  perform pg_temp.chk('Century Club at 100 base XP', (select count(*)::text from public.user_badges ub join public.badges b on b.id = ub.badge_id
     where ub.user_id = a and b.code = 'century_club'), '1');
  xp_before := (select sum(amount) from public.xp_transactions where user_id = a);
  perform public.award_achievements(a);
  perform pg_temp.chk('no recursive awards from bonus XP', (select sum(amount)::text from public.xp_transactions where user_id = a), xp_before::text);

  -- Streaks, perfect quiz, recognitions
  insert into public.streaks (user_id, current_streak, longest_streak, last_active_date) values (a, 3, 3, current_date)
    on conflict (user_id) do update set current_streak = 3, longest_streak = 3;
  ex := (select e.id from public.exercises e where e.lesson_id = quiz and e.recognition_model_key is not null limit 1);
  insert into public.lesson_sessions (user_id, lesson_id, status) values (a, quiz, 'in_progress') returning id into s;
  insert into public.exercise_attempts (session_id, exercise_id, answer_data, is_correct) values (s, ex, '{"result":"recognized"}', true);
  insert into public.user_progress (user_id, lesson_id, status, best_score, attempts_count) values (a, quiz, 'completed', 100, 1);
  update public.lesson_sessions set status = 'completed', mistakes_used = 0, completed_at = now() where id = s;
  perform pg_temp.chk('streak / perfect quiz / quiz pass / camera unlocked',
    (select string_agg(b.code, ',' order by b.sort_order) from public.user_badges ub join public.badges b on b.id = ub.badge_id
      where ub.user_id = a and b.code in ('number_master', 'perfect_score', 'streak_3', 'camera_beginner', 'streak_7')),
    'number_master,perfect_score,streak_3,camera_beginner');
  perform pg_temp.chk('locked badge shows progress (Sign Expert 1/50)', pg_temp.q(a,
    $q$select (i->>'progress') || '/' || (i->>'target') from jsonb_array_elements(public.get_achievements()->'items') i where i->>'code' = 'sign_expert'$q$), '1/50');
  perform pg_temp.chk('one notification per achievement', (select count(*)::text from public.notifications where user_id = a and type = 'achievement_unlocked'),
    (select count(*)::text from public.user_badges where user_id = a));

  -- ================= Weekly leaderboard =================
  insert into public.xp_transactions (user_id, source_type, amount, award_key, created_at) values
    (b, 'adjustment', 40, 'test:b1', week_start + interval '1 hour'),
    (c, 'adjustment', 40, 'test:c1', week_start + interval '2 hours'),     -- tie with b, reached later
    (d, 'adjustment', 500, 'test:d1', week_start - interval '1 day'),      -- last week only
    (b, 'adjustment', 30, 'test:b0', week_start - interval '2 days');      -- last week
  lifetime := (select sum(amount) from public.xp_transactions where user_id = b);
  perform pg_temp.chk('weekly total = this week''s XP only (b: 40)', pg_temp.q(a,
    $q$select (i->>'weekly_xp') from jsonb_array_elements(public.get_weekly_leaderboard(0)->'items') i where i->>'username' = 'GsBravo'$q$), '40');
  perform pg_temp.chk('tie-break: reached first ranks higher', pg_temp.q(a,
    $q$select string_agg(i->>'username', ',' order by (i->>'rank')::int) from jsonb_array_elements(public.get_weekly_leaderboard(0)->'items') i
       where i->>'username' in ('GsBravo', 'GsCharlie')$q$), 'GsBravo,GsCharlie');
  perform pg_temp.chk('previous week ranking', pg_temp.q(a,
    $q$select (i->>'weekly_xp') from jsonb_array_elements(public.get_weekly_leaderboard(-1)->'items') i where i->>'username' = 'GsDelta'$q$), '500');
  perform pg_temp.chk('last week''s XP not in this week', pg_temp.q(a,
    $q$select count(*)::text from jsonb_array_elements(public.get_weekly_leaderboard(0)->'items') i where i->>'username' = 'GsDelta'$q$), '0');
  perform pg_temp.chk('lifetime XP untouched by weekly view', (select sum(amount)::text from public.xp_transactions where user_id = b), lifetime::text);
  perform pg_temp.chk('my position returned', pg_temp.q(b, $q$select (public.get_weekly_leaderboard(0)->'me'->>'weekly_xp')$q$), '40');
  perform pg_temp.chk('pagination: limit 1 has more', pg_temp.q(a, $q$select (public.get_weekly_leaderboard(0, 1, 0)->>'has_more')$q$), 'true');
  perform pg_temp.chk('pagination: page 2 starts at rank 2', pg_temp.q(a, $q$select (public.get_weekly_leaderboard(0, 1, 1)->'items'->0->>'rank')$q$), '2');
  perform pg_temp.chk('no email / role in rows', pg_temp.q(a, $q$select (public.get_weekly_leaderboard(0)->'items'->0) ?| array['email','role','bio']$q$)::text, 'false');
  insert into public.user_blocks (blocker_id, blocked_id) values (c, a);
  perform pg_temp.chk('blocked users are hidden (both ways)', pg_temp.q(a,
    $q$select count(*)::text from jsonb_array_elements(public.get_weekly_leaderboard(0)->'items') i where i->>'username' = 'GsCharlie'$q$), '0');
  perform pg_temp.chk('hide from leaderboard', pg_temp.q(b, $q$select public.set_leaderboard_visibility(false)->>'visible'$q$), 'false');
  perform pg_temp.chk('hidden user not listed for others', pg_temp.q(d,
    $q$select count(*)::text from jsonb_array_elements(public.get_weekly_leaderboard(0)->'items') i where i->>'username' = 'GsBravo'$q$), '0');
  perform pg_temp.chk('hidden user still sees own rank', pg_temp.q(b, $q$select (public.get_weekly_leaderboard(0)->'me'->>'rank') is not null$q$)::text, 'true');
  perform pg_temp.chk('client cannot read others'' XP rows', pg_temp.q(a, format($q$select count(*)::text from public.xp_transactions where user_id = %L$q$, d)), '0');
  -- Weekly results notification: once per week
  perform pg_temp.chk('weekly result notification created', pg_temp.q(d, $q$select count(*)::text from jsonb_array_elements(public.get_notifications()->'items') i where i->>'type' = 'weekly_results'$q$), '1');
  perform pg_temp.chk('weekly result not duplicated', pg_temp.q(d, $q$select count(*)::text from jsonb_array_elements(public.get_notifications()->'items') i where i->>'type' = 'weekly_results'$q$), '1');
  update public.profiles set show_on_leaderboard = true where id = b;

  -- ================= Reactions & replies =================
  perform pg_temp.friends(a, b);
  conv := (pg_temp.q(a, format($q$select public.get_or_create_conversation(%L)->>'conversation_id'$q$, b)))::uuid;
  m1 := (pg_temp.q(a, format($q$select public.send_message_v2(%L, gen_random_uuid(), 'Hello Bravo')->'message'->>'id'$q$, conv)))::uuid;
  perform pg_temp.chk('old send_message still works', pg_temp.q(b, format($q$select public.send_message(%L, gen_random_uuid(), 'hi')->>'ok'$q$, conv)), 'true');
  m2 := (pg_temp.q(b, format($q$select public.send_message_v2(%L, gen_random_uuid(), 'Hi Alpha!', %L)->'message'->>'id'$q$, conv, m1)))::uuid;
  perform pg_temp.chk('reply references the original', (select reply_to_id::text from public.messages where id = m2), m1::text);
  perform pg_temp.chk('reply preview: sender + text', (select (reply_preview->>'sender_id') || '|' || (reply_preview->>'body') from public.messages where id = m2), a::text || '|Hello Bravo');
  perform pg_temp.chk('reply notification for the original sender', (select type from public.notifications where user_id = a and dedupe_key = 'conversation:' || conv), 'message_reply');

  perform pg_temp.friends(b, c);
  conv_bc := (pg_temp.q(b, format($q$select public.get_or_create_conversation(%L)->>'conversation_id'$q$, c)))::uuid;
  mc := (pg_temp.q(c, format($q$select public.send_message_v2(%L, gen_random_uuid(), 'secret')->'message'->>'id'$q$, conv_bc)))::uuid;
  perform pg_temp.chk('cannot reply across conversations', pg_temp.q(b, format($q$select public.send_message_v2(%L, gen_random_uuid(), 'x', %L)->>'error'$q$, conv, mc)), 'reply_unavailable');
  perform pg_temp.chk('non-participant cannot react', pg_temp.q(a, format($q$select public.toggle_reaction(%L, 'like')->>'error'$q$, mc)), 'not_found');

  perform pg_temp.chk('react on', pg_temp.q(b, format($q$select public.toggle_reaction(%L, 'like')->>'active'$q$, m1)), 'true');
  perform pg_temp.chk('summary count 1', (select (reactions->0->>'n') || ':' || (reactions->0->>'r') from public.messages where id = m1), '1:like');
  perform pg_temp.chk('who reacted', (select reactions->0->'u'->>0 from public.messages where id = m1), b::text);
  perform pg_temp.chk('react off (toggle)', pg_temp.q(b, format($q$select public.toggle_reaction(%L, 'like')->>'active'$q$, m1)), 'false');
  perform pg_temp.chk('summary empty after toggle off', (select reactions::text from public.messages where id = m1), '[]');
  perform pg_temp.chk('react again', pg_temp.q(b, format($q$select public.toggle_reaction(%L, 'love')->>'active'$q$, m1)), 'true');
  perform pg_temp.chk('switching replaces the reaction', pg_temp.q(b, format($q$select public.toggle_reaction(%L, 'clap')->'message'->'reactions'->0->>'r'$q$, m1)), 'clap');
  perform pg_temp.chk('back to like', pg_temp.q(b, format($q$select public.toggle_reaction(%L, 'like')->>'active'$q$, m1)), 'true');
  perform pg_temp.chk('one active reaction per person', (select count(*)::text from public.message_reactions where message_id = m1 and user_id = b and active), '1');
  perform pg_temp.chk('both can react (2 kinds)', pg_temp.q(a, format($q$select jsonb_array_length(public.toggle_reaction(%L, 'laugh')->'message'->'reactions')::text$q$, m1)), '2');
  perform pg_temp.chk('invalid reaction refused', pg_temp.q(a, format($q$select public.toggle_reaction(%L, 'poop')->>'error'$q$, m1)), 'invalid_reaction');
  perform pg_temp.chk('reaction notification, deduplicated', (select count(*)::text from public.notifications where user_id = a and type = 'message_reaction'), '3');
  perform pg_temp.chk('updated_at set (catch-up sees reactions)', (select (updated_at is not null)::text from public.messages where id = m1), 'true');
  perform pg_temp.chk('catch-up returns the reaction change', pg_temp.q(a, format($q$select count(*)::text from jsonb_array_elements(public.get_messages_since(now() - interval '1 minute')->'messages') m
     where m->>'id' = %L and jsonb_array_length(m->'reactions') = 2$q$, m1)), '1');

  -- Deletion
  perform pg_temp.chk('delete original for everyone', pg_temp.q(a, format($q$select public.delete_message(%L, 'everyone')->>'ok'$q$, m1)), 'true');
  perform pg_temp.chk('deleted message has no reactions', (select reactions::text from public.messages where id = m1), '[]');
  perform pg_temp.chk('reply preview becomes unavailable', (select (reply_preview->>'unavailable') || coalesce(reply_preview->>'body', '-') from public.messages where id = m2), 'true-');
  perform pg_temp.chk('cannot react to a deleted message', pg_temp.q(b, format($q$select public.toggle_reaction(%L, 'like')->>'error'$q$, m1)), 'message_unavailable');
  perform pg_temp.chk('cannot reply to a deleted message', pg_temp.q(b, format($q$select public.send_message_v2(%L, gen_random_uuid(), 'x', %L)->>'error'$q$, conv, m1)), 'reply_unavailable');
  perform pg_temp.chk('reaction rows kept (evidence)', (select count(*)::text from public.message_reactions where message_id = m1), '4');
  perform pg_temp.chk('deleted text leaves the notification', (select count(*)::text from public.notifications where data->>'message_id' = m1::text and body like '%Hello Bravo%'), '0');

  -- Blocking
  m3 := (pg_temp.q(a, format($q$select public.send_message_v2(%L, gen_random_uuid(), 'still here')->'message'->>'id'$q$, conv)))::uuid;
  insert into public.user_blocks (blocker_id, blocked_id) values (a, b);
  perform pg_temp.chk('blocked: reaction refused', pg_temp.q(b, format($q$select public.toggle_reaction(%L, 'like')->>'error'$q$, m3)), 'unavailable');
  perform pg_temp.chk('blocked: reply refused', pg_temp.q(b, format($q$select public.send_message_v2(%L, gen_random_uuid(), 'x', %L)->>'error'$q$, conv, m3)), 'unavailable');
  perform pg_temp.chk('blocked: notifications from them hidden', pg_temp.q(a,
    format($q$select count(*)::text from jsonb_array_elements(public.get_notifications()->'items') i where i->'actor'->>'user_id' = %L$q$, b)), '0');
  perform pg_temp.chk('blocked: friend request makes no notification', coalesce((select public.notify(a, 'friend_request', 't', 'b', '{}', 'blocked-test', b))::text, 'skipped'), 'skipped');

  -- ================= Notifications =================
  perform pg_temp.chk('friend request -> notification', pg_temp.q(c, format($q$select public.send_friend_request(%L)->>'status'$q$, d)), 'pending');
  perform pg_temp.chk('one friend_request notification', (select count(*)::text from public.notifications where user_id = d and type = 'friend_request'), '1');
  -- (Each action runs in its own statement: a subquery in the same expression would be evaluated first.)
  t := pg_temp.q(c, format($q$select coalesce(public.send_friend_request(%L)->>'error', 'ok')$q$, d));
  perform pg_temp.chk('retried request: still one', (select count(*)::text from public.notifications where user_id = d and type = 'friend_request'), '1');
  t := pg_temp.q(d, format($q$select public.respond_friend_request((select id from public.friend_requests where sender_id = %L and receiver_id = %L), true)->>'status'$q$, c, d));
  perform pg_temp.chk('accept -> sender notified', t || ':' || (select count(*)::text from public.notifications where user_id = c and type = 'friend_accepted'), 'friends:1');
  perform pg_temp.chk('messages collapse into one per conversation', (select count(*)::text from public.notifications where user_id = b and dedupe_key = 'conversation:' || conv)
     || ':' || (select (count(*) >= 2)::text from public.messages where conversation_id = conv and sender_id = a), '1:true');
  perform pg_temp.chk('unread count', pg_temp.q(b, $q$select (public.get_notification_summary()->>'unread')::int > 0$q$), 'true');
  t := pg_temp.q(b, format($q$select public.mark_conversation_read(%L)->>'ok'$q$, conv));
  perform pg_temp.chk('reading the chat reads its notification', t || ':' || (select (read_at is not null)::text from public.notifications where user_id = b and dedupe_key = 'conversation:' || conv), 'true:true');
  perform pg_temp.chk('mark one read', pg_temp.q(d, $q$select public.mark_notifications_read(array(select id from public.notifications where user_id = auth.uid() limit 1))->>'ok'$q$), 'true');
  t := pg_temp.q(d, $q$select public.mark_all_notifications_read()->>'ok'$q$);
  perform pg_temp.chk('mark all read', t || ':' || (select count(*)::text from public.notifications where user_id = d and read_at is null), 'true:0');
  perform pg_temp.chk('client cannot insert notifications', pg_temp.q(a, format($q$insert into public.notifications (user_id, type, title) values (%L, 'announcement', 'x') returning 1$q$, a)), 'ERR 42501%');
  perform pg_temp.chk('client cannot read others'' notifications', pg_temp.q(a, format($q$select count(*)::text from public.notifications where user_id = %L$q$, d)), '0');
  perform pg_temp.chk('client cannot call notify', pg_temp.q(a, format($q$select public.notify(%L, 'announcement', 'x', 'y', '{}', 'k')::text$q$, d)), 'ERR 42501%');
  perform pg_temp.chk('preferences: messages off', pg_temp.q(b, $q$select public.set_notification_preferences('{"messages": false}')->>'messages'$q$), 'false');
  perform pg_temp.chk('invalid preference refused', pg_temp.q(b, $q$select public.set_notification_preferences('{"spam": true}')->>'error'$q$), 'invalid');
  t := pg_temp.q(c, format($q$select public.send_message_v2(%L, gen_random_uuid(), 'hey')->>'ok'$q$, conv_bc));
  perform pg_temp.chk('preference respected (no message notification)', t || ':' || (select body from public.notifications where user_id = b and dedupe_key = 'conversation:' || conv_bc), 'true:secret');
  perform pg_temp.chk('pagination cursor', pg_temp.q(a, $q$select (public.get_notifications(null, null, 1)->>'has_more')$q$), 'true');

  select string_agg(line, E'\n' order by t_report.n) || E'\n' || case when bool_and(ok) then 'ALL PASSED (' || count(*) || ' checks)'
         else count(*) filter (where not ok) || ' FAILED of ' || count(*) end into report from t_report;
  raise exception '%', 'TEST REPORT (rolled back)' || E'\n' || report;
end $$;
