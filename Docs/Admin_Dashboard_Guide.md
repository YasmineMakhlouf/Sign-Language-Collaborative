# Owner / Admin Dashboard: guide

## 1. Who has access

| Role | Who | Can do |
|---|---|---|
| **Owner** | Only the account registered with `yasminemakhlouf1102@gmail.com` (user id `67f208f4-9bea-4485-8c7a-3aa3e01c1ec7`) | Everything below, including bans, permanent deletion, appeal decisions, publishing content, editing report categories and reading the audit log |
| **Admin** | Nobody yet. Reserved for future delegation | View users, reports and analytics; review reports; warn; suspend for up to 30 days; remove reported messages |
| **User** (`learner`) | Everyone else | Normal app use; can see their own warnings, suspensions and bans, and appeal |

**How access is checked:**
- Access is decided by the database from the signed-in user id and `profiles.role`, never from the email address and never only by hiding buttons.
- Every `admin_*` function rejects non-staff accounts with `not_authorized`.
- Roles can't be changed through the app at all: no app user has write access to the role column, and a trigger refuses role changes during any API request.
- The owner can't be demoted, suspended, banned or deleted, and a second owner can't be created. The only way is a deliberate SQL session that sets `app.owner_transfer = 'on'`.
- No service-role key exists in Unity.

## 2. Opening the dashboard

1. In Unity, run **Idak Sawtak → Admin → Build Admin Dashboard + Account Notice Scenes** once. This creates:
   - `Assets/Scenes/AdminDashboard.unity`
   - `Assets/Scenes/AccountNotice.unity`
   - the prefabs in `Assets/Prefabs/Admin`

   It also adds both scenes to Build Settings and applies three small patches:
   - an **Owner Dashboard** row in Settings
   - the account-status gate in Roadmap
   - the "share earlier messages" switch in the Community report form

   If you have edited those scenes, the patches only add their own objects. You can also run them separately with **Apply Integration Patches**.
2. Run **`Supabase/manual/apply_admin_delete_user.sql`** once in the Supabase SQL Editor. It creates the delete-account function. Running it deletes nothing.
3. Sign in with the owner account. Go to **Profile → Settings → Owner Dashboard**. The row is invisible for everyone else.

## 3. Sections

1. **Overview:** registered, new and active users; suspended and banned; friendships; conversations; messages; pending and resolved reports; pending appeals; completed lessons; learning activity. Includes a 7, 30 or 90-day filter and daily charts. Definitions are shown on screen.
2. **Users:**
   - Search by username, display name, user id or email (email for the owner only).
   - Filter by status (all, active, suspended, banned, staff) and by join date.
   - Tap a user to see:
     - their profile, registration, last sign-in and last activity
     - learning progress
     - Community counts (no message text)
     - current restriction, moderation history and appeals
   - Actions: **Take action** (warning, suspension of 1, 3, 7 or 30 days or 1 year, ban), **Reactivate**, **Delete**.
3. **Reports:**
   - Filter: Pending, Under review, Actioned, Resolved, Dismissed, All. Type: messages or users. Search by the reported username.
   - Safety reports always come first.
   - Switch to **Appeals** to decide appeals.
4. **Community:**
   - **Reported messages:** every message report.
   - **Conversations / With reports:** participants, dates, message counts, removed messages and report counts only. Private message text is never shown here.
5. **Content:** units and lessons with exercise counts, learners who completed them and pass rates. **Publish / Unpublish** is owner only, needs a reason and is audited. Nothing can be deleted.
6. **Analytics:**
   - daily active users, registrations, messages, reports and lessons completed
   - report categories
   - quiz pass rate
   - progress by unit
7. **Audit log** (owner): every administrative action with who, when, what, the target, the reason and the before and after state. Read-only.
8. **Settings:**
   - owner account information
   - roles (read-only)
   - current restrictions
   - Community rules and limits
   - report categories (edit, add, deactivate)

## 4. Reviewing a report

1. **Reports → Pending → tap a report.** Opening it is recorded in the audit log. You see:
   - who reported, who was reported (with their status, previous violations and number of reports), the reason, the description and the date
   - for a message report:
     - the **exact reported message**
     - any **earlier messages the reporter chose to share** (up to 5)
     - whether the message is still visible in the chat

   These are copies made when the report was sent.
2. Tap **Under review** while you investigate. Write an **internal note** (moderators only) with **Save note**.
3. Decide:
   - **Dismiss:** no rule was broken. A note is required.
   - **Resolve:** handled without an account action, e.g. a misunderstanding. A note is required.
   - **Take action:** warning, suspension or ban, with a reason the user will see. The report becomes *Actioned*, and the action is linked to the report.
   - **Remove message:** the message is replaced in both participants' chats by "Message removed by a moderator". The original text is kept for review only, and the owner can **Restore** it.
4. Decided reports can only be reopened by the owner (**Reopen**). Every step appears under "Decisions on this report" and in the audit log.

Users can't edit or delete reports after sending them, because they have no write access to reports at all.

## 5. Moderating users

| Action | Effect |
|---|---|
| Warning | Shown to the user the next time they open the app. They must tap "I understand". Recorded in the history |
| Suspension (1 day to 1 year) | Until it ends: no Community (search, friends, chat, reports), no lesson progress or XP, no profile edits. The user sees the reason and end date and can appeal |
| Ban | The same restrictions, permanently, until reactivated or an appeal is accepted. Owner only |
| Reactivate | Ends a suspension or ban. A banned account can only be reactivated by the owner |
| Delete | Permanent. You must type the exact username. Removes the account, progress, friendships and chats. Reports, evidence, moderation history and the audit log are kept. Owner only; staff accounts can't be deleted |

**Conflicting actions are refused:**
- suspending or banning an already banned account
- reactivating an active account
- moderating yourself, the owner or other staff

Restrictions are enforced by the database, not the app screens:
- Every Community function refuses a restricted account.
- Row-level security hides chat rows from it, including the live WebSocket.
- Guard triggers refuse learning-progress writes and profile edits.

Restricted users can only see their status, read warnings and appeal.

## 6. Appeals

Suspended or banned users write an appeal (20–1000 characters) on the Account Notice screen. They can have only one pending appeal, and at most 3 per 30 days.

To decide one:
1. Go to **Reports → Appeals → tap one**.
2. Read the explanation and the original action.
3. Choose **Accept** (access is restored now) or **Reject**, and write a decision note. The user sees the note.

## 7. Privacy of private chats

- Moderators (including the owner) can't read private conversations. There is no database permission for it.
- The only message text moderators can see is the reported message and the earlier messages the reporter explicitly chose to share. Both are copied into the report at submission time.
- Conversation management shows metadata only: who, when and how many.

## 8. Retention policy for reports and evidence

- Reports, their evidence copies and the moderation history are kept while the Community feature exists. They are **not** removed when the reporter or the reported user deletes their account. Usernames are kept as they were at the time of the report.
- Removed message text is kept in `message_moderation` for review and possible restoration until the conversation itself is deleted.
- The audit log is append-only. Changing or removing records requires a deliberate SQL session with `app.audit_maintenance = 'on'`.
- Recommended review: once a year, the owner may purge decided reports older than 2 years with that maintenance setting, keeping safety-related ones longer if a case is ongoing.

## 9. Tests

**Automated tests** (rolled back; temporary accounts only, no real user is changed):

| Test | Result |
|---|---|
| `Supabase/tests/admin_dashboard_test.sql` | **110 / 110 passed**. Covers: the owner assignment, non-staff access denied, no self-promotion, owner protection, admin limits, search and filters, warn, suspend, ban and reactivate (and conflicts), enforcement in Community, RLS and learning writes, appeals, report submission with context, evidence access, chat privacy, message removal and restoration, report decisions, categories, content publishing permission, analytics accuracy against direct counts, audit records and their immutability, learning data unchanged |
| `Supabase/tests/community_2_3_friends_chat_test.sql` | **98 / 98 passed** after the admin changes (existing Community features still work) |
| status-privacy check (migration admin_7) | passed |
| `Supabase/tests/admin_delete_user_test.sql` | to run **after** the manual SQL Editor step |
| C# compile of all runtime and editor scripts | no errors |
| chat store unit test (`ChatMessageStore`) | 30 / 30 passed |

**Manual Unity tests** (not run yet: they need the Editor or a device):

| # | Step | Expected |
|---|---|---|
| 1 | Build the scenes (section 2). Sign in as the owner → Settings | "Owner Dashboard" row visible |
| 2 | Sign in as a normal test account → Settings | No dashboard row. Opening AdminDashboard.unity directly shows "only for the app owner" |
| 3 | Owner: browse all 8 sections | Real numbers, charts, lists; loading, empty and error states |
| 4 | Test account B reports a message from test account A, sharing context | The report appears as Pending with the message and context |
| 5 | Owner: Under review → Remove message → Take action: 1-day suspension | A sees "Message removed by a moderator"; A's next app start shows the suspension screen |
| 6 | A: send an appeal; owner: Reports → Appeals → Accept | A can use the app again after Refresh / Continue |
| 7 | Owner: warn B | B sees the warning once and taps "I understand" |
| 8 | Owner: unpublish then publish a test lesson (or the question bank) | Appears and disappears for learners; both entries in the audit log |
| 9 | Owner: delete a **test** account (type the username) | The account is gone; its reports and history remain |
| 10 | Play a lesson, the quiz and Community chat with an active account | Everything works as before |
