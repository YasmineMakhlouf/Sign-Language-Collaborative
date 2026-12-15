# Applied Supabase migrations

These files are the exact SQL applied to the live project (`nahpzoihsnpppbmayhxx`) and recorded in
`supabase_migrations.schema_migrations`. Each file name is `<version>_<name>.sql`, matching the live history.
Verified identical to the live records on 2026-11-09 (MD5 of each file = MD5 of the recorded statements).

| Version | Name | What it does |
|---|---|---|
| 20261108222328 | recognition_metadata | `recognition_models` table; `exercises.recognition_model_key` / `expected_label` (+ check, trigger); filled for Numbers Levels 1–2 and the quiz camera questions |
| 20261108222413 | numbers_quiz_20_questions | Numbers Quiz 14 → 20 questions (11 camera, 3 identification, 3 multiple choice, 3 matching); passing score 90 |
| 20261108222623 | submit_lesson_v3 | `public.submit_lesson(p_lesson_id text, p_answers jsonb)`: atomic server grading, hearts, pass rule, XP once, streak. Documents the camera-result limitation |
| 20261108223016 | revoke_expected_label_trigger_fn | Removes direct EXECUTE on the trigger-only function |
| 20261108225204 | levels_1_2_finish_completes | Levels 1–2: no hearts, passing score 0 (finishing completes them; the quiz stays 3 hearts / 90 %) |
| 20261109101353 | numbers_quiz_15_questions | Numbers Quiz 20 → 15 questions (8 camera, 3 identification, 2 multiple choice, 2 matching), renumbered 1–15 with the same ids; passing score 86.67 (= 13 of 15, exact numeric). The 5 removed questions moved, ids and options intact, to the unpublished lesson "Numbers Quiz – question bank" (sort_order 100). Nothing deleted |

| 20261109200618 | community_profiles_usernames | Community 1: usernames shown as typed (mixed case), unique ignoring case (existing `lower(username)` index); format `^[A-Za-z][A-Za-z0-9_]{2,19}$`; reserved names (`reserved_usernames` + trigger); `profiles.learning_interests`, `show_in_suggestions`, `allow_messages_from`; `check_username_available()` |
| 20261109202206 | community_friends_tables | Community 2a: `user_blocks`, `user_reports` (RLS: owners read their own; admins review reports) |
| 20261109202356 | community_friends_functions | Community 2b: search, profile card, send / respond / cancel friend request, report, friends overview, suggestions (all SECURITY DEFINER, checked against `auth.uid()`, rate limited) |
| 20261109202432 | community_friends_permissions | Community 2c: `friend_requests` / `friendships`: no access for anon, SELECT only for signed-in users (writes only through the functions) |
| 20261109202704 | community_chat | Community 3: `conversations`, `conversation_participants`, `messages` (RLS: participants only), Realtime publication, send / list / page / catch-up / mark-read / badges / report message |
| 20261109203000 | community_friends_remove_block | Community 2b2: `remove_friend`, `block_user`, `unblock_user`. **Applied from the SQL Editor** (the MCP migration tool refuses functions that contain DELETE) with `../manual/apply_community_friends_remove_block.sql`; the recorded text has Windows line endings, otherwise identical to this file |
| 20261109205513 | community_friend_avatars | Storage policy: friends can view each other's avatar (private profiles included) |
| 20261111175654 | admin_1_roles_moderation_schema | Roles owner / admin / learner (one owner max); the owner = the account registered with the owner's email, by UUID; role-change protection trigger; account_moderation, moderation_actions, appeals, admin_audit_log, report_categories, report_evidence, message_moderation; reports keep username snapshots and survive account deletion |
| 20261111175837 | admin_2_enforcement_appeals | Suspensions / bans enforced in the database (Community functions, restrictive RLS on chat tables incl. Realtime, guard triggers on learning-progress writes and profile edits); get_my_account_status, acknowledge_warnings, submit_appeal; report categories; report_message_v2 (optional context) |
| 20261111180408 | admin_3_dashboard_functions | admin_* functions for the dashboard (overview, analytics, users, moderation, reports, evidence, message removal, conversations metadata, appeals, audit, content publishing, categories, settings) |
| 20261111180438 | admin_4_audit_immutable | Audit log and moderation history are append-only (triggers) |
| 20261111181000 | admin_5_delete_user | Owner-only permanent account deletion with typed confirmation. **Applied from the SQL Editor** with `../manual/apply_admin_delete_user.sql` (contains DELETE) |
| 20261111181715 | admin_6_audit_text | Audit list returns before / after state as text |
| 20261111182523 | admin_7_status_privacy | account_is_active only answers for the caller (no leak of other users' status) |
| 20261111194525 | community_delete_messages | Delete for me (`message_hidden_for`) / delete for everyone (sender only, soft delete: text replaced, `deleted_at`, pushed over Realtime); history, catch-up (also returns deletions), previews, unread and search respect deletions; deleted messages can't be reported, restored or used as context; report evidence untouched |
| 20261111203837 | usernames_mandatory | Every account has a username (NOT NULL). The 5 existing accounts without one got generated `user_12345` names (existing usernames untouched); sign-up assigns a placeholder with `username_chosen = false`; `choose_username()`; Community and learning-progress writes refused until chosen; `get_my_account_status` returns `needs_username` |
| 20261111204102 | usernames_hidden_until_chosen | Accounts still on their sign-up placeholder are hidden from search / suggestions and can't receive friend requests until they choose a username |

Rolled-back tests for the admin migrations: `../tests/admin_dashboard_test.sql` (110 checks), `../tests/admin_delete_user_test.sql` (run after the manual step), `../tests/community_5_delete_report_test.sql`, `../tests/usernames_mandatory_test.sql`.

Rolled-back tests for these migrations: `../tests/community_1_usernames_test.sql` (29 checks), `../tests/community_2_3_friends_chat_test.sql` (98 checks), `../tests/community_4_friend_avatars_test.sql`.

The numbered files one folder up (`00_`–`13_`, `users_auth_setup.sql`) are earlier scripts and drafts. Those marked
SUPERSEDED / NOT APPLIED at the top must not be run.
