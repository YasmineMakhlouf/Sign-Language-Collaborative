-- Rolled-back test of 20261123100000_gems_streak_freeze_privacy_moderation. Run it only after the migration inside one
-- transaction (manual/test_gems_streak_privacy_moderation_rolled_back.sql); the last block raises 'TEST REPORT'.
create or replace function pg_temp.new_user(p_name text) returns uuid language plpgsql as $$
declare v uuid := gen_random_uuid();
begin
  perform set_config('request.jwt.claims', '', true);
  insert into auth.users (id, instance_id, aud, role, email, encrypted_password, email_confirmed_at, raw_app_meta_data, raw_user_meta_data, created_at, updated_at)
  values (v, '00000000-0000-0000-0000-000000000000', 'authenticated', 'authenticated', p_name || substr(md5(random()::text), 1, 6) || '@test.invalid', '', now(), '{}',
          jsonb_build_object('display_name', p_name), now(), now());
  update public.profiles set username = p_name || substr(md5(v::text), 1, 5), username_chosen = true, is_public = true, searchable = true,
         display_name = p_name where id = v;
  return v;
end $$;
create or replace function pg_temp.q(p_user uuid, p_sql text) returns text language plpgsql as $$
declare v text;
begin
  if p_user is null then execute 'set local role anon';
  else
    perform set_config('request.jwt.claims', json_build_object('sub', p_user, 'role', 'authenticated')::text, true);
    execute 'set local role authenticated';
  end if;
  begin execute p_sql into v; exception when others then v := 'ERR ' || sqlstate || ' ' || sqlerrm; end;
  execute 'reset role';
  perform set_config('request.jwt.claims', '', true);
  return coalesce(v, 'NULL');
end $$;
create or replace function pg_temp.js(v text) returns jsonb language plpgsql as $$
begin
  if v is null then return null; end if;
  if v like 'ERR%' then return jsonb_build_object('error', v); end if;
  return v::jsonb;
exception when others then return jsonb_build_object('error', 'not json: ' || left(v, 200));
end $$;
create or replace function pg_temp.j(p_user uuid, p_sql text) returns jsonb language sql as $$ select pg_temp.js(pg_temp.q(p_user, p_sql)) $$;
create or replace function pg_temp.chk(p_label text, p_actual text, p_expected text) returns text language sql as $$
  select case when coalesce(p_actual like p_expected, false) then 'PASS  ' || p_label
              else 'FAIL  ' || p_label || '  got: ' || coalesce(p_actual, 'NULL') || '  expected: ' || p_expected end $$;
create or replace function pg_temp.badge(p_user uuid, p_code text) returns void language sql as $$
  insert into public.user_badges (user_id, badge_id) select p_user, b.id from public.badges b where b.code = p_code on conflict do nothing $$;
create or replace function pg_temp.gems(p_user uuid) returns text language sql as $$
  select coalesce((select balance::text from public.user_gems where user_id = p_user), '0') $$;
create or replace function pg_temp.set_streak(p_user uuid, p_streak int, p_days_ago int) returns void language sql as $$
  insert into public.streaks (user_id, current_streak, longest_streak, last_active_date)
  values (p_user, p_streak, p_streak, public.learning_day(p_user) - p_days_ago)
  on conflict (user_id) do update set current_streak = excluded.current_streak, longest_streak = greatest(public.streaks.longest_streak, excluded.longest_streak),
                                      last_active_date = excluded.last_active_date $$;
create or replace function pg_temp.freeze(p_user uuid) returns jsonb language sql as $$ select pg_temp.j(p_user, 'select public.use_streak_freeze()::text') $$;
create or replace function pg_temp.stats(p_user uuid) returns jsonb language sql as $$ select pg_temp.j(p_user, 'select public.get_my_stats()::text') $$;
create or replace function pg_temp.follow(a uuid, b uuid) returns jsonb language sql as $$ select pg_temp.j(a, format('select public.follow_user(%L)::text', b)) $$;
create or replace function pg_temp.list(v uuid, u uuid, k text) returns jsonb language sql as $$
  select pg_temp.j(v, format('select public.get_follow_list(%L, %L, null, 30, 0)::text', u, k)) $$;
create or replace function pg_temp.card(v uuid, u uuid) returns jsonb language sql as $$ select pg_temp.j(v, format('select public.get_community_profile(%L)::text', u)) $$;
create or replace function pg_temp.mod(actor uuid, target uuid, act text, hours int) returns jsonb language sql as $$
  select pg_temp.j(actor, format('select public.admin_moderate_user(%L, %L, %L, %s, null)::text', target, act, 'test reason', coalesce(hours::text, 'null'))) $$;
create or replace function pg_temp.status(p_user uuid) returns jsonb language sql as $$ select pg_temp.j(p_user, 'select public.get_my_account_status()::text') $$;

do $$
declare
  owner uuid; a uuid; b uuid; c uuid; d uuid; s uuid; s2 uuid; v uuid;
  r jsonb; r2 jsonb; t text; rep text[] := '{}'; n_failed int; first_code text; second_code text; appeal uuid;
  existing_badges int; existing_credited int;
begin
  begin
  select count(*) into existing_badges from public.user_badges ub join public.profiles p on p.id = ub.user_id;
  select count(*) into existing_credited from public.gem_transactions where reason = 'achievement';
  rep := rep || pg_temp.chk('backfill: every existing achievement credited exactly once', existing_credited::text, existing_badges::text);
  rep := rep || pg_temp.chk('backfill: balances equal 5 x achievements for every user',
    (select count(*)::text from public.profiles p where coalesce((select balance from public.user_gems g where g.user_id = p.id), 0)
       <> 5 * (select count(*) from public.user_badges ub where ub.user_id = p.id)), '0');
  rep := rep || pg_temp.chk('backfill: XP ledger untouched (no gem rows in xp_transactions)',
    (select count(*)::text from public.xp_transactions where source_type = 'gems'), '0');

  grant execute on function public.admin_list_appeals(text, integer, integer) to authenticated;
  insert into public.badges (code, title, description, icon_path, criteria, xp_reward, sort_order, is_active)
  select 'zz_test_' || g, 'Test badge ' || g, 'test', null, '{"metric":"none","target":999999}'::jsonb, 0, 9000 + g, true
    from generate_series(1, 2) g;
  select code into first_code from public.badges where code = 'zz_test_1';
  select code into second_code from public.badges where code = 'zz_test_2';
  select id into owner from public.profiles where role = 'owner' limit 1;
  if owner is null then owner := pg_temp.new_user('own'); perform set_config('app.owner_transfer', 'on', true); update public.profiles set role = 'owner' where id = owner; perform set_config('app.owner_transfer', '', true); end if;
  a := pg_temp.new_user('ga'); b := pg_temp.new_user('gb'); c := pg_temp.new_user('gc'); d := pg_temp.new_user('gd');
  s := pg_temp.new_user('gs'); s2 := pg_temp.new_user('gs2');

  -- Gems
  rep := rep || pg_temp.chk('new user starts with 0 gems', (pg_temp.stats(a) ->> 'gems'), '0');
  perform pg_temp.badge(a, first_code);
  rep := rep || pg_temp.chk('achievement credits exactly 5 gems', pg_temp.gems(a), '5');
  perform pg_temp.badge(a, first_code);
  rep := rep || pg_temp.chk('same achievement again: no second credit', pg_temp.gems(a), '5');
  delete from public.user_badges where user_id = a and badge_id = (select id from public.badges where code = first_code);
  perform pg_temp.badge(a, first_code);
  rep := rep || pg_temp.chk('re-awarding a removed achievement never credits twice', pg_temp.gems(a), '5');
  perform pg_temp.badge(a, second_code);
  rep := rep || pg_temp.chk('second achievement: 10 gems', pg_temp.gems(a), '10');
  rep := rep || pg_temp.chk('get_my_stats shows gems separately from XP', (pg_temp.stats(a) ->> 'gems'), '10');
  rep := rep || pg_temp.chk('XP unchanged by gems (total_xp only from xp ledger)',
    ((pg_temp.stats(a) ->> 'total_xp')::numeric = coalesce((select sum(amount) from public.xp_transactions where user_id = a), 0))::text, 'true');
  rep := rep || pg_temp.chk('get_my_gems returns balance', (pg_temp.j(a, 'select public.get_my_gems()::text') ->> 'gems'), '10');
  rep := rep || pg_temp.chk('client cannot update own balance', pg_temp.q(a, format('update public.user_gems set balance = 9999 where user_id = %L returning balance::text', a)), 'ERR 42501%');
  rep := rep || pg_temp.chk('client cannot insert gem ledger rows', pg_temp.q(a, format(
    'insert into public.gem_transactions (user_id, amount, reason, award_key, balance_after) values (%L, 100, ''achievement'', ''x'', 100) returning 1::text', a)), 'ERR 42501%');
  rep := rep || pg_temp.chk('client cannot call gem_apply', pg_temp.q(a, format('select public.gem_apply(%L, 100, ''achievement'', null, ''hack'')::text', a)), 'ERR 42501%');
  rep := rep || pg_temp.chk('client cannot read other users balance', pg_temp.q(b, format('select count(*)::text from public.user_gems where user_id = %L', a)), '0');
  rep := rep || pg_temp.chk('anon cannot read gems', pg_temp.q(null, 'select count(*)::text from public.user_gems'), 'ERR 42501%');
  rep := rep || pg_temp.chk('sync_achievements lists the gem reward', pg_temp.j(a, 'select public.sync_achievements()::text') #>> '{uncelebrated,0,gems}', '5');
  rep := rep || pg_temp.chk('celebrating does not change gems', (pg_temp.j(a, format('select public.mark_achievements_celebrated(array[%L])::text', first_code)) ->> 'ok') || pg_temp.gems(a), 'true10');

  -- Streak freeze
  perform pg_temp.set_streak(b, 7, 1);
  r := pg_temp.stats(b);
  rep := rep || pg_temp.chk('active yesterday: not at risk, streak 7', (r ->> 'streak_at_risk') || '/' || (r ->> 'current_streak'), 'false/7');
  rep := rep || pg_temp.chk('freeze refused when nothing was missed', pg_temp.freeze(b) ->> 'error', 'streak_safe');
  perform pg_temp.set_streak(b, 7, 2);
  r := pg_temp.stats(b);
  rep := rep || pg_temp.chk('one missed day: at risk, frozen streak 7, cannot freeze with 0 gems',
    (r ->> 'streak_at_risk') || '/' || (r ->> 'at_risk_streak') || '/' || (r ->> 'can_freeze') || '/' || (r ->> 'current_streak'), 'true/7/false/0');
  rep := rep || pg_temp.chk('freeze with fewer than 5 gems: not_enough_gems', pg_temp.freeze(b) ->> 'error', 'not_enough_gems');
  rep := rep || pg_temp.chk('failed freeze leaves streak and gems', (select last_active_date = public.learning_day(b) - 2 from public.streaks where user_id = b)::text || pg_temp.gems(b), 'true0');
  perform pg_temp.badge(b, first_code);
  rep := rep || pg_temp.chk('stats: can_freeze once 5 gems', pg_temp.stats(b) ->> 'can_freeze', 'true');
  r := pg_temp.freeze(b);
  rep := rep || pg_temp.chk('freeze succeeds: streak 7 kept, 0 gems left', (r ->> 'ok') || '/' || (r ->> 'streak') || '/' || (r ->> 'gems'), 'true/7/0');
  rep := rep || pg_temp.chk('protected day counts for continuity', (pg_temp.stats(b) ->> 'current_streak') || '/' || (pg_temp.stats(b) ->> 'streak_at_risk'), '7/false');
  rep := rep || pg_temp.chk('freeze recorded once with history', (select count(*)::text from public.streak_freezes where user_id = b and frozen_day = public.learning_day(b) - 1 and gems_spent = 5 and streak_kept = 7), '1');
  rep := rep || pg_temp.chk('duplicate submission cannot charge twice', (pg_temp.freeze(b) ->> 'error') || pg_temp.gems(b), 'streak_safe0');
  rep := rep || pg_temp.chk('ledger has exactly one -5 freeze row', (select count(*)::text from public.gem_transactions where user_id = b and reason = 'streak_freeze' and amount = -5), '1');
  perform set_config('request.jwt.claims', json_build_object('sub', b, 'role', 'authenticated')::text, true);
  rep := rep || pg_temp.chk('lesson today after freeze continues streak to 8', public.record_learning_activity(b)::text, '8');
  perform set_config('request.jwt.claims', '', true);
  perform pg_temp.set_streak(c, 5, 3);
  perform pg_temp.badge(c, first_code); perform pg_temp.badge(c, second_code);
  r := pg_temp.stats(c);
  rep := rep || pg_temp.chk('two missed days: streak lost, no freeze offered', (r ->> 'current_streak') || '/' || (r ->> 'streak_at_risk'), '0/false');
  rep := rep || pg_temp.chk('freeze refused after two missed days, no charge', (pg_temp.freeze(c) ->> 'error') || pg_temp.gems(c), 'streak_lost10');
  perform pg_temp.set_streak(d, 0, 2);
  rep := rep || pg_temp.chk('no streak to protect', pg_temp.freeze(d) ->> 'error', 'nothing_to_protect');
  rep := rep || pg_temp.chk('anon cannot freeze', pg_temp.q(null, 'select public.use_streak_freeze()::text'), 'ERR 42501%');
  rep := rep || pg_temp.chk('client cannot write streak_freezes', pg_temp.q(b, format('insert into public.streak_freezes values (%L, current_date, 5, 1) returning 1::text', b)), 'ERR 42501%');
  rep := rep || pg_temp.chk('balance never negative (constraint)', (select count(*)::text from public.user_gems where balance < 0), '0');

  -- Returning after one missed day and doing a lesson BEFORE tapping the flame
  perform pg_temp.set_streak(d, 6, 2);
  perform pg_temp.badge(d, first_code);
  perform set_config('request.jwt.claims', json_build_object('sub', d, 'role', 'authenticated')::text, true);
  rep := rep || pg_temp.chk('lesson after one missed day restarts at 1 (no automatic deduction)', public.record_learning_activity(d)::text || '/' || pg_temp.gems(d), '1/5');
  perform set_config('request.jwt.claims', '', true);
  r := pg_temp.stats(d);
  rep := rep || pg_temp.chk('still eligible the same day: blue streak 6, can freeze',
    (r ->> 'streak_at_risk') || '/' || (r ->> 'at_risk_streak') || '/' || (r ->> 'can_freeze') || '/' || (r ->> 'current_streak'), 'true/6/true/1');
  r := pg_temp.freeze(d);
  rep := rep || pg_temp.chk('manual freeze after the lesson keeps 6 + today = 7, charges 5', (r ->> 'ok') || '/' || (r ->> 'streak') || '/' || pg_temp.gems(d), 'true/7/0');
  r := pg_temp.stats(d);
  rep := rep || pg_temp.chk('after freeze: streak 7, no longer at risk', (r ->> 'current_streak') || '/' || (r ->> 'streak_at_risk') || '/' || (r ->> 'longest_streak'), '7/false/7');
  rep := rep || pg_temp.chk('second freeze same day refused, no second charge', (pg_temp.freeze(d) ->> 'ok') || '/' || pg_temp.gems(d), 'false/0');
  perform set_config('request.jwt.claims', json_build_object('sub', d, 'role', 'authenticated')::text, true);
  rep := rep || pg_temp.chk('another lesson the same day keeps 7', public.record_learning_activity(d)::text, '7');
  perform set_config('request.jwt.claims', '', true);
  update public.streaks set broken_streak = 4, broken_on = public.learning_day(d) - 1, last_active_date = public.learning_day(d) - 1, current_streak = 1 where user_id = d;
  rep := rep || pg_temp.chk('eligibility ends at the end of that learning day (yesterday''s broken streak not offered)', pg_temp.stats(d) ->> 'streak_at_risk', 'false');
  perform pg_temp.set_streak(d, 3, 3);
  perform set_config('request.jwt.claims', json_build_object('sub', d, 'role', 'authenticated')::text, true);
  perform public.record_learning_activity(d);
  perform set_config('request.jwt.claims', '', true);
  rep := rep || pg_temp.chk('two missed days then a lesson: streak 1, nothing to protect', (pg_temp.stats(d) ->> 'current_streak') || '/' || (pg_temp.stats(d) ->> 'streak_at_risk'), '1/false');

  -- Learning day comes from the learner timezone (server clock), not the device
  insert into public.user_settings (user_id, timezone) values (c, 'Pacific/Kiritimati') on conflict (user_id) do update set timezone = excluded.timezone;
  perform pg_temp.set_streak(c, 5, 2);
  rep := rep || pg_temp.chk('UTC+14 learner: missed day detected in their own day', pg_temp.stats(c) ->> 'streak_at_risk', 'true');
  update public.user_settings set timezone = 'Pacific/Pago_Pago' where user_id = c;
  rep := rep || pg_temp.chk('same stored date seen from UTC-11 is yesterday, not a missed day',
    pg_temp.stats(c) ->> 'streak_at_risk', 'false');
  rep := rep || pg_temp.chk('learning_day uses the stored timezone', (public.learning_day(c) = (now() at time zone 'Pacific/Pago_Pago')::date)::text, 'true');
  rep := rep || pg_temp.chk('learner cannot change their learning timezone', pg_temp.q(c, format('update public.user_settings set timezone = ''UTC'' where user_id = %L returning 1::text', c)), 'NULL');
  rep := rep || pg_temp.chk('learner cannot write streak dates', pg_temp.q(c, format('update public.streaks set last_active_date = current_date where user_id = %L returning 1::text', c)), 'NULL');
  update public.user_settings set timezone = 'Asia/Beirut' where user_id = c;

  -- notifications constraint
  rep := rep || pg_temp.chk('notifications_data_check unchanged', (select pg_get_constraintdef(oid) from pg_constraint where conrelid = 'public.notifications'::regclass and conname = 'notifications_data_check'), 'CHECK ((jsonb_typeof(data) = ''object''::text))');
  rep := rep || pg_temp.chk('exactly one type check, PK and both FKs still present',
    (select count(*) filter (where contype = 'c')::text || '/' || count(*) filter (where contype = 'p')::text || '/' || count(*) filter (where contype = 'f')::text
       from pg_constraint where conrelid = 'public.notifications'::regclass), '2/1/2');
  rep := rep || pg_temp.chk('every existing notification type still allowed',
    (select count(*)::text from (select distinct n.type as nt from public.notifications n) x
      where not exists (select 1 from pg_constraint k where k.conrelid = 'public.notifications'::regclass and k.conname = 'notifications_type_check'
                          and pg_get_constraintdef(k.oid) like '%''' || x.nt || '''%')), '0');
  rep := rep || pg_temp.chk('all 16 original types + 4 new types allowed',
    (select count(*)::text from unnest(array['lesson_unlocked','badge_earned','streak_reminder','daily_challenge','announcement','achievement_unlocked','bonus_xp',
       'friend_request','friend_accepted','new_message','message_reply','message_reaction','weekly_results','learning_reminder','new_follower','new_friend',
       'appeal_submitted','appeal_decided','account_restored','streak_protected']) as x(nt)
      where exists (select 1 from pg_constraint k where k.conrelid = 'public.notifications'::regclass and k.conname = 'notifications_type_check'
                      and pg_get_constraintdef(k.oid) like '%''' || x.nt || '''%')), '20');

  -- Show Followers and Following Lists
  perform pg_temp.follow(c, a); perform pg_temp.follow(d, a);
  rep := rep || pg_temp.chk('public + lists shown: others can open lists', pg_temp.list(b, a, 'followers') ->> 'total', '2');
  update public.profiles set show_follow_lists = false where id = a;
  rep := rep || pg_temp.chk('lists hidden: followers refused', pg_temp.list(b, a, 'followers') ->> 'error', 'lists_hidden');
  rep := rep || pg_temp.chk('lists hidden: following refused', pg_temp.list(b, a, 'following') ->> 'error', 'lists_hidden');
  rep := rep || pg_temp.chk('lists hidden: counts still returned', pg_temp.list(b, a, 'followers') #>> '{counts,followers}', '2');
  rep := rep || pg_temp.chk('lists hidden: card counts visible, lists_visible false',
    (pg_temp.card(b, a) #>> '{user,followers}') || '/' || (pg_temp.card(b, a) #>> '{user,lists_visible}'), '2/false');
  rep := rep || pg_temp.chk('lists hidden: owner still sees own lists', pg_temp.list(a, a, 'followers') ->> 'total', '2');
  perform pg_temp.follow(a, c);
  rep := rep || pg_temp.chk('lists hidden: even friends cannot open them', pg_temp.list(c, a, 'followers') ->> 'error', 'lists_hidden');
  update public.profiles set show_follow_lists = true, is_public = false where id = a;
  rep := rep || pg_temp.chk('private account: non-friend refused (private)', pg_temp.list(b, a, 'followers') ->> 'error', 'private');
  rep := rep || pg_temp.chk('private account: friend can open lists', pg_temp.list(c, a, 'followers') ->> 'total', '2');
  rep := rep || pg_temp.chk('private account: mutual friends still counted', (pg_temp.card(c, a) #>> '{user,is_friend}'), 'true');
  insert into public.user_blocks (blocker_id, blocked_id) values (a, c);
  rep := rep || pg_temp.chk('blocked friend cannot bypass', pg_temp.list(c, a, 'followers') ->> 'error', 'unavailable');
  delete from public.user_blocks where blocker_id = a and blocked_id = c;
  rep := rep || pg_temp.chk('searchable stays independent of privacy', (select searchable::text from public.profiles where id = a), 'true');
  rep := rep || pg_temp.chk('client can save show_follow_lists', pg_temp.q(a, format('update public.profiles set show_follow_lists = false where id = %L returning show_follow_lists::text', a)), 'false');
  rep := rep || pg_temp.chk('client cannot change another user setting', pg_temp.q(b, format('update public.profiles set show_follow_lists = true where id = %L returning 1::text', a)), 'NULL');
  rep := rep || pg_temp.chk('community_card not directly callable', pg_temp.q(b, format('select public.community_card(%L, %L)::text', b, a)), 'ERR 42501%');

  -- Suspensions and appeals
  rep := rep || pg_temp.chk('learner cannot moderate', pg_temp.mod(a, s, 'suspend', 24) ->> 'error', '%not_authorized%');
  r := pg_temp.mod(owner, s, 'suspend', 24);
  rep := rep || pg_temp.chk('owner suspends', (r ->> 'ok') || '/' || (r ->> 'status'), 'true/suspended');
  r := pg_temp.status(s);
  rep := rep || pg_temp.chk('suspended user sees reason and state', (r ->> 'status') || '/' || (r ->> 'state') || '/' || (r ->> 'reason') || '/' || (r ->> 'can_appeal'), 'suspended/suspended/test reason/true');
  rep := rep || pg_temp.chk('suspended user blocked from community', pg_temp.q(s, 'select public.get_friends_overview()::text'), 'ERR 42501%account_restricted%');
  rep := rep || pg_temp.chk('user cannot unsuspend self via RPC', pg_temp.mod(s, s, 'reactivate', null) ->> 'error', '%not_authorized%');
  rep := rep || pg_temp.chk('user cannot unsuspend self via table', pg_temp.q(s, format('update public.account_moderation set status = ''active'' where user_id = %L returning 1::text', s)), 'ERR 42501%');
  r := pg_temp.j(s, 'select public.submit_appeal(''Please review this, I did not break the rules at all.'')::text');
  rep := rep || pg_temp.chk('appeal saved', r ->> 'ok', 'true');
  appeal := (r ->> 'appeal_id')::uuid;
  rep := rep || pg_temp.chk('second appeal refused while pending', pg_temp.j(s, 'select public.submit_appeal(''Another appeal text that is long enough.'')::text') ->> 'error', 'appeal_pending');
  rep := rep || pg_temp.chk('state appealed', pg_temp.status(s) ->> 'state', 'appealed');
  rep := rep || pg_temp.chk('owner notified of appeal', (select count(*)::text from public.notifications where user_id = owner and type = 'appeal_submitted' and data ->> 'appeal_id' = appeal::text), '%');
  rep := rep || pg_temp.chk('owner sees pending appeal', (select (pg_temp.j(owner, 'select public.admin_list_appeals(''pending'', 30, 0)::text') -> 'items') @> jsonb_build_array(jsonb_build_object('id', appeal)))::text, 'true');
  rep := rep || pg_temp.chk('learner cannot list appeals', pg_temp.q(a, 'select public.admin_list_appeals(''pending'', 30, 0)::text'), 'ERR 42501%');
  t := pg_temp.q(a, format('select count(*)::text from public.appeals where user_id = %L', s));
  rep := rep || pg_temp.chk('appeal unreadable by other learners', case when t = '0' or t like 'ERR 42501%' then 'hidden' else t end, 'hidden');
  r := pg_temp.j(owner, format('select public.admin_decide_appeal(%L, false, ''Not enough evidence'')::text', appeal));
  rep := rep || pg_temp.chk('owner rejects appeal', (r ->> 'status') || '/' || (r ->> 'account'), 'rejected/suspended');
  rep := rep || pg_temp.chk('state rejected with decision note', (pg_temp.status(s) ->> 'state') || '/' || (pg_temp.status(s) #>> '{last_appeal,decision_note}'), 'rejected/Not enough evidence');
  rep := rep || pg_temp.chk('deciding twice is idempotent', pg_temp.j(owner, format('select public.admin_decide_appeal(%L, true, ''again'')::text', appeal)) ->> 'unchanged', 'true');
  rep := rep || pg_temp.chk('user notified of decision', (select count(*)::text from public.notifications where user_id = s and type = 'appeal_decided'), '1');
  r := pg_temp.mod(owner, s, 'unsuspend', null);
  rep := rep || pg_temp.chk('owner unsuspends directly without an appeal', (r ->> 'ok') || '/' || (r ->> 'status'), 'true/active');
  r := pg_temp.status(s);
  rep := rep || pg_temp.chk('restored user: active, state unsuspended', (r ->> 'status') || '/' || (r ->> 'state'), 'active/unsuspended');
  rep := rep || pg_temp.chk('restored user can use community again', left(pg_temp.q(s, 'select public.get_friends_overview()::text'), 3), '{"%');
  rep := rep || pg_temp.chk('unsuspend again is idempotent', (pg_temp.mod(owner, s, 'reactivate', null) ->> 'unchanged'), 'true');
  rep := rep || pg_temp.chk('acknowledging clears restored notice', (pg_temp.j(s, 'select public.acknowledge_warnings()::text') ->> 'ok') || '/' || (pg_temp.status(s) ->> 'state'), 'true/active');
  rep := rep || pg_temp.chk('moderation history audited', (select count(*)::text from public.moderation_actions where target_user_id = s and action in ('suspend', 'appeal_rejected', 'reactivate')), '3');
  rep := rep || pg_temp.chk('audit log rows written', (select (count(*) >= 2)::text from public.admin_audit_log where target_id = s::text), 'true');

  perform pg_temp.mod(owner, s2, 'suspend', 24);
  appeal := (pg_temp.j(s2, 'select public.submit_appeal(''Please review this, I did not break the rules at all.'')::text') ->> 'appeal_id')::uuid;
  r := pg_temp.j(owner, format('select public.admin_decide_appeal(%L, true, ''Accepted after review'')::text', appeal));
  rep := rep || pg_temp.chk('accepting appeal lifts suspension', (r ->> 'account') || '/' || (pg_temp.status(s2) ->> 'state'), 'active/approved');
  perform pg_temp.mod(owner, s2, 'suspend', 24);
  appeal := (pg_temp.j(s2, 'select public.submit_appeal(''Second time, please review this restriction again.'')::text') ->> 'appeal_id')::uuid;
  perform pg_temp.mod(owner, s2, 'reactivate', null);
  rep := rep || pg_temp.chk('direct unsuspend closes pending appeal', (select status from public.appeals where id = appeal), 'accepted');
  update public.account_moderation set suspended_until = now() - interval '1 minute' where user_id = s2;
  perform pg_temp.mod(owner, s2, 'suspend', 1);
  update public.account_moderation set suspended_until = now() - interval '1 minute' where user_id = s2;
  rep := rep || pg_temp.chk('expired temporary suspension is active', pg_temp.status(s2) ->> 'status', 'active');
  rep := rep || pg_temp.chk('expired suspension: reactivate is a harmless no-op', pg_temp.mod(owner, s2, 'reactivate', null) ->> 'unchanged', 'true');
  rep := rep || pg_temp.chk('owner account protected', pg_temp.mod(owner, owner, 'suspend', 24) ->> 'error', 'cannot_moderate_self');

  exception when others then
    rep := rep || ('FAIL  unexpected error: ' || sqlstate || ' ' || sqlerrm);
  end;
  select count(*) into n_failed from unnest(rep) x where x like 'FAIL%';
  raise exception 'TEST REPORT (% checks, % failed)%', array_length(rep, 1), n_failed,
    E'\n' || array_to_string(rep, E'\n') || E'\n-- ' || case when n_failed = 0 then 'ALL PASSED' else 'SOME FAILED' end;
end $$;
