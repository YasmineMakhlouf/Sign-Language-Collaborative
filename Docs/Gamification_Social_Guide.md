# Achievements, Weekly Leaderboard, Reactions & Replies, Notifications, Accessibility

> **Onboarding was removed (2026-11-13).** There is no first-time tutorial, walkthrough or replay option. After login, sign-up or email verification the app opens the Learn screen directly (Username Setup first for a new account).

## Database (applied to project `nahpzoihsnpppbmayhxx`, files in `Supabase/supabase/migrations/`)

| Version | Name | Summary |
|---|---|---|
| 20261111213825 | gamify_1_achievements | 10 achievements (catalog in `badges`, criteria = metric + target, bonus XP). `award_achievements()` runs on the server when a lesson / quiz session finishes (trigger on `lesson_sessions`). Each badge unlocks once (`user_badges` PK) and its bonus XP is added once (`xp_transactions.award_key`). A per-user lock handles concurrent requests. "Century Club" counts lesson XP only, so bonus XP never triggers further awards. Existing learners were back-filled once. |
| 20261111214001 | community_reactions_replies | `message_reactions`: one reaction per person per message, toggled on and off. The summary is stored on `messages.reactions` and reaches clients through the existing Realtime UPDATE and catch-up. Adds `send_message_v2` (replies, same conversation only). Deleted or removed originals turn reply quotes into "unavailable" and clear reactions. |
| 20261111214204 | notifications_center | Notifications are created only by the server (`notify()`): friend request and accepted, new message or reply (one per conversation), reaction, achievement. Repeated events are deduplicated with `(user_id, dedupe_key)`. Includes per-category preferences, block filtering, Realtime, pagination, and mark one or all as read. |
| 20261111214328 | weekly_leaderboard | Weekly XP comes from the XP ledger, Monday 00:00 to Monday 00:00 UTC; lifetime XP is never reset. Ranking: more XP first, then whoever reached that total first, then user id. Includes "Load more" pagination, a privacy switch, block filtering, and a weekly results notification once per week. |
| 20261111214537 | notifications_cleanup_reactions | When a message is deleted, its text is also removed from reaction notifications. |
| 20261112104145 | onboarding_progress | Historical: added the onboarding columns and functions. |
| 20261113141813 | remove_onboarding | Onboarding removed: drops `complete_onboarding()` and `save_onboarding_step()`. The two `profiles.onboarding_*` columns are kept (marked deprecated) until you approve deleting that historical data. |

**Automated tests:**
- `Supabase/tests/gamification_social_test.sql` (rolled back, temporary users only).
- A standalone C# test of the chat message store: 49/49 checks (reactions and replies included).

## Unity: one-time setup (in this order)

1. **Idak Sawtak > Gamification > Build Leaderboard + Notifications Scenes**
   - Creates `Leaderboard.unity` and `Notifications.unity`, plus their row prefabs, the reaction icons, the achievement icon set and the achievement pop-up prefab.
   - Adds both scenes to Build Settings.
   - Then applies all the patches below.
2. To re-apply only the patches: **Idak Sawtak > Gamification > Apply Patches (keeps your edits)**. Each step is skipped if it was already done.
   - Message bubble prefab: reply quote and reactions pill.
   - Community: Reply and reactions in the message options, and a reply bar.
   - Learn header: bell with an unread badge, and a leaderboard (trophy) button.
   - Progress: a "Weekly leaderboard" card, and progress bars on badges.
   - Profile: achievements completion summary; "View All" opens Progress.
   - Settings: Accessibility (Reduce motion, Text size); Notifications opens the notification preferences.

Every screen and prefab can be edited in Edit Mode or Prefab Mode afterwards. Icons and colors are in:
- `Assets/Resources/UI/ReactionCatalog.asset`
- `Assets/Resources/UI/AchievementIcons.asset`

## Adding a new achievement (no code change)

Insert a row in `public.badges`:
- `code`, `title`, `description`
- `icon_path`: an icon key from `AchievementIcons.asset`
- `xp_reward`, `sort_order`
- `criteria`: `{"metric": "...", "target": n}`

The available metrics are:
- `lessons_completed`
- `lesson_completed` (with `lesson_id`)
- `perfect_quizzes`
- `streak`
- `recognitions`
- `base_xp`

A new metric needs one more branch in `public.achievement_metric()`.

## Push notifications (not configured)

There is no push infrastructure in the project: no Firebase / APNs credentials and no `com.unity.mobile.notifications` package. Push was therefore not implemented, and it should not be described as working. In-app notifications work fully: they live, show a badge and are kept on the server.

To add push later:
1. Create a Firebase project. Add the Android app (`google-services.json`) and the iOS app (an APNs key uploaded to Firebase).
2. Install the Firebase Cloud Messaging Unity SDK. Store each device token in a new `device_tokens` table: RLS so users see only their own, and written through an RPC.
3. Create a Supabase Edge Function that sends FCM messages. Keep the FCM service account **only** in Edge Function secrets.
4. Call that function from a Database Webhook on `notifications` INSERT. It must check the user's `user_settings.notify_*` preferences before sending (they are already respected when notifications are created).
5. Ask for notification permission on Android 13+ / iOS only when the user turns notifications on.

## Accessibility notes

- **Text size** (Settings): scales every label. Labels that auto-size shrink back to fit fixed layouts.
- **Reduce motion:**
  - Screen transitions, tweens and celebrations become short fades.
  - The pop-up doesn't bounce.
- **Screen readers** (TalkBack / VoiceOver):
  - Uses Unity 6's `UnityEngine.Accessibility` API (`ScreenReaderBridge`), active only while the phone's screen reader is on.
  - Buttons, toggles, text fields and text are described top to bottom; icon-only buttons have an `AccessibleLabel`.
  - Pop-ups take over the description.
  - Achievement unlocks are announced.
  - **This must be checked on a real device.** It has only been compiled, not run.
- **Not by color alone:**
  - Unread notifications have a dot *and* a bold title.
  - Leaderboard medals show the rank number.
  - Your own row says "(You)".
  - Reactions have icons, a count, and words when tapped.
  - Feedback uses ✓ / ✗ and text.
- **Visual alternative to sound:** celebrations and quiz feedback are visual; no information is given by audio only.
