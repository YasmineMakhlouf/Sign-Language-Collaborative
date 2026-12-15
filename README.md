# Idak Sawtak (إيدك صوتك)

An interactive, gamified mobile application for learning Lebanese Sign Language (LSL).

Idak Sawtak ("your hands are your voice") is an individual Computer Science senior project at the University of Balamand. An animated 3D character, Sima, demonstrates each sign. Learners then practise in front of their phone's front camera, and an on-device recognition pipeline checks the sign they make. The app is built with Unity and uses Supabase for accounts, learning content, progress tracking and the community features.

## Table of contents

- [Motivation and objectives](#motivation-and-objectives)
- [Features](#features)
- [Technology stack](#technology-stack)
- [System architecture](#system-architecture)
- [AI sign recognition](#ai-sign-recognition)
- [Data structures and algorithms](#data-structures-and-algorithms)
- [Backend: database, authentication and services](#backend-database-authentication-and-services)
- [Push notifications](#push-notifications)
- [Database migrations](#database-migrations)
- [Repository structure](#repository-structure)
- [Installation and setup](#installation-and-setup)
- [Testing](#testing)
- [Development status and limitations](#development-status-and-limitations)
- [Future improvements](#future-improvements)
- [Supported platforms](#supported-platforms)
- [Third-party assets and attribution](#third-party-assets-and-attribution)
- [Author](#author)

## Motivation and objectives

The project aims to make learning Lebanese Sign Language easy and engaging, especially for hearing people who want to communicate with the Deaf people around them.

The Health unit focuses on communication accessibility in medical and emergency situations. Its goal is to help hearing people understand when a Deaf person expresses pain, fever, coughing or a need for oxygen. The application is a learning tool: it does not replace professional medical assistance or qualified sign language interpreters.

**Objectives**
- **Accessibility:** make LSL learning available to anyone with a phone, in Arabic or English.
- **Learning:** offer a structured path of units and levels, from numbers and the Arabic alphabet to everyday vocabulary.
- **Interactive practice:** give immediate feedback on the learner's own signing through camera-based recognition.
- **Communication:** connect learners with each other and encourage communication with the Deaf and hard-of-hearing community.

## Features

### Learning
- **Learning roadmap:** units and levels on a visual path, with stars, locked and unlocked levels, and a final quiz for each unit.
- **Lessons:** Sima demonstrates each sign, which can be replayed, and the learner practises it with the camera. Learning levels are completed by finishing them; only final quizzes are graded.
- **Final quizzes:** multiple-choice, identification, matching and camera questions, with 3 hearts and a 70% pass mark. Answers are scored on the server.
- **Detailed Progress and mistake review:** wrong quiz answers are collected per learner and can be retried one by one. A correct retry resolves the mistake without changing the original quiz result.

**Current content**

| Unit | Signs | Lessons | Final quiz |
|---|---|---|---|
| 1. Numbers | 0–10 | Two learning levels | 15 questions |
| 2. Alphabet | 31 Arabic letter signs | Six learning levels | 20 questions |
| 3. Health | Cough, Fever, Oxygen, Pain | One learning lesson | 5 questions (4 camera, 1 matching) |

### Camera-based sign recognition
- Live front-camera practice with hand landmarks drawn over the preview.
- Separate recognition models for Numbers, Letters and Health signs (see [AI sign recognition](#ai-sign-recognition)).
- Camera permission handling in every camera feature (lessons, quizzes, the camera games and Sign Universe). If access is permanently denied, an **Open Settings** action opens the app's system settings, and the camera restarts automatically when the learner returns with access granted.

### Games
Six games are available from the Games tab.

| Game | How it works |
|---|---|
| Guess the Sign | Sima signs a number, letter or health word; the learner picks its meaning before time runs out |
| Match the Signs | Tap a sign card to watch Sima sign it, then tap its meaning |
| Memory Game | Find each sign and its meaning by remembering where the cards are |
| Camera Challenge | Sign the number, letter or health word shown, in front of the camera |
| Speed Challenge | A timed round in one of two modes: *Watch and Guess* (choose the meaning of Sima's signs) or *See and Sign* (sign each target to the camera) |
| Guess the Missing Letter | Six picture levels of Arabic words; the learner signs the missing letter to unlock the next level |

- The first five games use Sima's sign animations and can use Numbers, Letters, Health or a mixed set of signs. Guess, Match, Memory and Camera Challenge have Easy, Medium and Hard settings. Mixed rounds never place look-alike signs (for example ض and ص) together.
- The server builds every round and scores it. Game XP is capped per learner per day.

### Progress and motivation
- XP, daily streaks (based on the learner's time zone), lesson stars and accuracy.
- Gems, earned through achievements and kept separate from XP, can buy a streak freeze that covers one missed day.
- Achievements and badges, with an unlock celebration.
- Progress page with a weekly XP chart and an activity calendar.
- Weekly leaderboard, which learners can opt out of.

### Community
- Unique usernames, which every account must choose.
- Followers and following. Two learners who follow each other become friends.
- User search and suggestions, plus blocking and reporting.
- Privacy options: private account, searchable profile, follower-list visibility, and who can send messages.
- Real-time private chat between friends, with replies, reactions, read receipts and "delete for me" / "delete for everyone".
- In-app notifications with per-type preferences, and Android push notifications.

### Sign Universe
- A rotating 3D sphere of learners' names. A learner adds their name by signing it letter by letter in front of the camera, and anyone can tap a name to watch Sima sign it.

### Account, settings and moderation
- Email and password sign-up with email confirmation by link or code, password reset with an emailed code, a secure session stored in the Android Keystore or iOS Keychain, and account deletion that requires the current password.
- Profile with avatars, privacy options, light and dark themes, reduced motion and text size settings.
- Owner dashboard for moderation (reports, warnings, suspensions, appeals), user management, analytics and content publishing.
- Android Back button support: it closes the open dialog first and then returns to the previous screen. On the Roadmap it moves the app to the background. Restricted accounts cannot leave the account notice screen.

### Language support
- The whole interface is available in **Arabic and English**. The language can be switched in Settings, and the Arabic layout is right-to-left.
- The application name follows the interface language: Idak Sawtak in English, إيدك صوتك in Arabic.
- Translations are stored in `Assets/Resources/Localization/ar.json` and `en.json`. Arabic text is rendered with the Almarai font and proper letter shaping.
- The learning content itself (the Arabic alphabet, Arabic vocabulary and the Lebanese signs) stays Arabic-based in both interface languages.
- Translation happens at runtime by source text, including interface text that comes from the server: lesson titles and prompts, badges, report reasons, notification templates and the placeholders for deleted or moderated messages. Dates use Arabic month and weekday names in Arabic mode.
- User-generated content (names, bios, chat messages) is never translated.
- The owner dashboard is currently English only.

## Technology stack

**Used in the application**

| Area | Technology | Purpose |
|---|---|---|
| Application | Unity 6 (6000.3.11f1), C#, Universal Render Pipeline, uGUI with TextMesh Pro, Input System | Mobile app, UI and 3D character rendering |
| Backend | Supabase: Auth, PostgreSQL with Row Level Security, PostgREST, Realtime, Storage, Edge Functions (TypeScript/Deno), `pg_cron` and `pg_net` | Accounts, content, server-side scoring, chat, avatars and scheduled jobs |
| Push notifications | Firebase Cloud Messaging (Firebase Unity SDK 14.2.0, HTTP v1 API) | Delivering notifications to Android phones |
| Hand, face and pose tracking | Google MediaPipe Hand, Face and Pose Landmarker, through the MediaPipe Unity Plugin 0.16.3 | On-device landmark detection from the camera (face and pose for Health signs only) |
| Sign recognition | Custom multilayer perceptrons running in hand-written C# | Classifying the learner's sign from landmarks |
| Arabic text | RTLTMPro and Arabic RTL Text Engine | Right-to-left text and Arabic letter shaping in TextMesh Pro |
| Native code | Java (Android Keystore) and Objective-C++ (iOS Keychain) | Secure session storage |

**Used only for model development (not part of the app)**

| Technology | Purpose |
|---|---|
| Python, PyTorch | Training the classifiers |
| NumPy | Reference implementations of each recognition pipeline, used to check the C# ports |
| MediaPipe (Python) | Extracting landmarks from the training images |
| Supabase CLI | Deploying Edge Functions |

No ONNX, Sentis or other machine-learning runtime is used in Unity.

## System architecture

```
Unity app (C#) ── camera ──> MediaPipe landmarks ──> on-device recognizers (Numbers / Alphabet / Health)
     │
     ├── HTTPS (PostgREST RPCs, Auth, Storage) ──> Supabase PostgreSQL (RLS + server functions)
     ├── WebSocket (Supabase Realtime) <──────────  chat messages, notifications, Sign Universe changes
     └── Firebase Messaging <── FCM <── push-dispatch Edge Function <── push outbox (pg_net, pg_cron)
```

- The client never writes progress tables directly. Lessons, quizzes, games and Sign Universe names are submitted to database functions. These check the caller, the active model version, the expected label and the confidence before awarding XP.
- XP, badges and gems are recorded in ledgers with unique award keys, so a retried request can never award twice.
- The Realtime connection is a custom WebSocket client that implements the Phoenix channel protocol, with a 25-second heartbeat and reconnection backoff.
- Camera frames stay on the device. Only the recognition result (label, model version and confidence) is sent to the server.

## AI sign recognition

### Recognition pipeline

1. **Camera:** the front camera is read through Unity's `WebCamTexture` at 640×480. The frame is rotated upright. The preview shows the non-mirrored view (a raised right hand appears on the left), while the model input is kept in selfie (mirrored) orientation to match the data the models were developed with.
2. **Landmarks:** MediaPipe's Hand Landmarker finds up to two hands per frame (21 landmarks each). For Health signs, the Face Landmarker (478 points) also locates the face, with the Pose Landmarker as a fallback when the face is lost.
3. **Features and classification:** hand-shape features are computed from the landmarks and classified by a small multilayer perceptron (MLP) trained for this project.
4. **Unknown check:** each frame must pass a rejection test, so a hand that does not resemble any trained sign is reported as "Unknown" rather than forced into a class.
5. **Temporal smoothing:** results are combined over the last 0.5 s of frames: averaged for Numbers and Alphabet (a low average gives "unknown"), and by majority vote for Health. Fewer than 3 frames gives "waiting", and two frames without a hand give "no hand". None of these states counts as a mistake.

### The three models

| | Numbers | Alphabet | Health |
|---|---|---|---|
| Package | `numbers_v2_handcount` 1.0.0 | `alphabet_v2_combined` 1.0.0 | `health_v1_handshape` 1.0.0 |
| Classes | 0–10, one or two hands | 31 Arabic letter signs | Cough, Fever, Oxygen, Pain |
| Features | 28 finger-extension and thumb-folding measures, hands ordered left to right | 87: wrist-centred, palm-scaled points with orientation, depths, joint-bend angles and fingertip distances | The same 87 features as the alphabet |
| Network | MLP 28-128-128-11 | MLP 87-128-128-31 | MLP 87-128-128-4 |
| Unknown check | Probability margin ≥ 0.1633, distance to the 5th-nearest reference hand shape, and a finger check for "2" | Top probability ≥ 0.4003 | Top probability ≥ 0.759, plus a position rule |

**Health position rule.** Fever must touch the forehead, Cough the mouth, Oxygen the mouth and nose; Pain has no position check. A sign shown in the wrong place is reported as Unknown. This rule is a preview that has not yet been calibrated on full-frame recordings.

**Model packages.** Each model is a separate, versioned package containing a binary model file (weights, normalisation values, thresholds and self-test frames, protected by an MD5 checksum), a NumPy reference implementation, a C# port used by Unity and test vectors. The C# recognizer refuses to load a damaged package or one of the wrong type, and the classifier is not exposed on its own, so the Unknown check cannot be skipped. The full technical description of each package is in its own README under [`AI/numbers`](AI/numbers/README.md), [`AI/alphabet`](AI/alphabet/README.md) and [`AI/health`](AI/health/README.md). Those READMEs are part of each package's checksummed manifest and are kept unchanged.

### Data and training

- **Numbers:** numbers 0–5 come from frames of an existing set of video recordings. Sufficient and accurate Lebanese Sign Language data could not be found for some numbers, so the author personally recorded two-hand photos of numbers 6–10.
- **Alphabet:** photos of Lebanese letter signs from nine signers (seven used for development and two kept as a locked test set). The public ArASL dataset was added as supplementary data and is the only source for four letters (`al`, `la`, `toot`, `ya`).
- **Health:** the Health dataset consists of existing close-up recordings of four health-related signs: Cough, Fever, Oxygen, and Pain.
- **Review:** the author, who is learning Lebanese Sign Language through an online course, personally reviewed the signs. During cleaning, a mislabelled number folder was relabelled, photos whose detected hand count did not match the sign were removed, and one letter class was dropped to leave 31.
- **Preprocessing:** each image goes through MediaPipe to extract landmarks, and frames without a usable hand are discarded. Features are normalised by wrist position and palm size so they do not depend on the hand's distance from the camera.
- **Training:** AdamW, cross-entropy with label smoothing (0.1), dropout (0.3) and 3D-rotation augmentation. Evaluation held data out by recording group or by signer (leave-one-person-out), with a separate locked test set where one exists.
- **Explored but not used:** an image-based model (fine-tuned MobileNetV3) was tested first. On the same frames, the landmark-based model was more accurate and more stable, so landmarks were used for all three models.

### Validation and measured results

- **Parity:** the C# ports reproduce the Python reference on the packaged test vectors: Numbers 207 frames and 219 sequence steps, Alphabet 150 frames and 191 steps, Health 789 steps. Damaged packages are refused. This checks that the port is faithful; it does not measure recognition accuracy.
- **Unknown check:** the package documentation reports these results on held-out photos (not live video):

| Model | Correct signs wrongly rejected | Unfamiliar hand shapes still accepted |
|---|---|---|
| Numbers | about 1.8% | about 48% of letter signs |
| Alphabet | 2.2% | 78% of number signs |
| Health | — | 25% of unfamiliar hand shapes pass the shape check (they must still be in the right position, except Pain) |

The rejection step rarely rejects a correct sign, but it does not reliably catch unfamiliar hand shapes, especially for letters, many of which share hand shapes with numbers.

### Limitations
- The models recognise static hand shapes from a limited vocabulary; signs that involve movement are not recognised.
- The Health shape model was trained on close-up frames, while live frames show a smaller hand. An Oxygen sign shown with the back of the hand can be read as Pain.
- The Health position rule is an uncalibrated preview.
- Recognition accuracy on real devices and across different signers has not been formally evaluated. The packages have been validated in Python and desktop .NET, but not in Unity builds on Android or iOS.

## Data structures and algorithms

| Where | Data structure or algorithm | Purpose |
|---|---|---|
| Recognizers | Fixed-length frame queues (sliding window) | Temporal smoothing and a stable hand count |
| Numbers recognizer | Nearest-neighbour distance over a stored reference set of hand shapes | Rejecting hand shapes unlike any training photo |
| Sign Universe placement | MD5 hash of the user id mapped to an equal-area latitude band | A stable, evenly spread position for every name |
| Sign Universe store | Struct-of-arrays with a `Dictionary` (id → slot) and a free-slot `Stack` | Fast add, update and removal of names, reusing free slots |
| Sign Universe labels | Facing test (dot product), MVP projection and a greedy screen-space grid | Readable, non-overlapping name labels |
| Missing Letter | Fisher–Yates shuffle | Unbiased order of words and answer choices |
| Realtime client | Heartbeat timer and stepped reconnection backoff (1–30 s) | Detecting dropped connections and reconnecting |
| Database | Unique award keys, advisory locks and rate limits | Idempotent XP, gems and badges; no duplicate submissions |
| Push | Outbox queue with retries, backoff and expiry | Retrying failed deliveries without blocking the user's action |

## Backend: database, authentication and services

- **Authentication:** Supabase Auth with email and password, email confirmation and password recovery codes. The app refreshes sessions and stores them in the platform keystore. It uses only the publishable key.
- **Database:** PostgreSQL with Row Level Security on every table. Most writes go through `SECURITY DEFINER` functions that check `auth.uid()`, so clients cannot write progress, XP or gems directly. The schema covers learning content and progress, recognition model versions, games, achievements, XP and gems, community, moderation, notifications and push devices.
- **Server-side checks:** a camera answer is accepted only if its model key, active model version and label match the exercise and its confidence is between 0.6 and 1.
- **Roles:** learners and a single owner account, which has access to the moderation dashboard. Suspensions and bans are enforced in the database, and the audit log is append-only.
- **Storage:** a private `avatars` bucket.
- **Edge Functions:** `delete-account` permanently deletes the caller's own account, and `push-dispatch` sends queued notifications through FCM. Both use server-only keys that never reach the app.
- **Scheduled jobs:** `pg_cron` retries pending pushes every minute and sends hourly learning reminders (17:00–20:59 in the learner's time zone).
- **Push pipeline:** a new notification creates one outbox job per device, `pg_net` calls `push-dispatch`, and FCM delivers it. See [Push notifications](#push-notifications).

## Push notifications

Android push notifications use Firebase Cloud Messaging. Every notification, whether a chat message, friend event, achievement or reminder, takes the same path. `public.notifications` is the only notification history, and a push never marks anything as read.

```
notification row created or re-surfaced (triggers on chat messages, follows, badges, reminders...)
  → trigger notifications_push → push_outbox (one job per active device of the recipient)
  → pg_net calls the push-dispatch Edge Function (pg_cron retries every minute)
  → FCM HTTP v1 → Android notification tray
```

Delivery does not depend on the recipient's app being open or on its Realtime connection. Chat messages reach an open app in real time over Supabase Realtime, and reach a background or closed app through FCM.

### What a push shows

| Type | Title | Body | Android channel |
|---|---|---|---|
| Chat message | New Message | `<name>` sent you a message. | Messages (high importance) |
| Reply to your message | New Reply | `<name>` replied to your message. | Messages |
| Reaction | New Reaction | `<name>` reacted to your message. | Messages |
| Friend events | e.g. New Friend | `<name>` followed you back. You are now friends! | Friends / General |
| Achievements, reminders | e.g. Time to Practice | A few minutes of signing today keeps your progress going. | Achievements / Learning reminders |

- Chat pushes never contain the message text. The in-app Notifications list shows a short preview of the text.
- Several messages in one conversation replace each other on the phone instead of stacking (shared tag and collapse key). Older queued jobs for the same conversation are skipped as superseded.
- Nobody is notified about their own messages. Blocked users, per-type preferences and the "Phone notifications" setting are respected.
- Texts follow the language of the receiving phone (Arabic or English). Pushes are marked private on the lock screen, so the content shows unless the phone hides sensitive content.
- Learning reminders are checked hourly and sent between 17:00 and 20:59 in the learner's time zone. A learner gets at most one a day, and only every other day if they ignore them.

### App states

| State | What happens |
|---|---|
| Open | No system notification. The bell and the lists refresh; chat updates live through Realtime. |
| Background or swiped away | Android shows the notification on its channel and lock screen. |
| Tapped | The app opens and waits for the session and the home screen. It then checks that the notification belongs to the signed-in account, marks it read and opens the same screen as the in-app Notifications list (a chat push opens the conversation). |
| Force-stopped | Android delivers nothing until the app is opened again (platform rule). Some manufacturers' battery savers act the same way. |

### Phone registration

The client code is in `Assets/Scripts/Push/PushNotifications.cs`. There is one `push_devices` row per app installation, owned by the account that last registered on it. Tokens are never shown in the app or the logs.

| Event | What happens |
|---|---|
| Sign in, app start with a saved session, session refresh | `register_push_device` runs for the current account. It is skipped only when the same account, token, language and app version were registered in the last 24 h. |
| FCM token refresh | Registers again immediately. If a registration is already running, it runs again once that one finishes. |
| Sign out | New registrations are blocked and any running registration is awaited. Then `unregister_push_device` runs and the FCM token is deleted. The deletion waits at most 15 s, and a slower one finishes in the background. The next account never inherits the old token. |
| Offline sign out | The pending token reset is saved across restarts and retried with backoff while signed out (also on start and resume). Once the app runs online, the old token is deleted, so the phone stops receiving the old account's notifications. If someone signs in first, their registration takes over the row instead. |
| Switching accounts | The installation's row moves to the new account. Jobs already queued for the old account are skipped, because `push_claim` requires the device owner to match the notification owner. |
| Account deletion | The account's rows are deleted with it, and the next sign-in registers again. |
| Reinstall | A new installation and token register as a new row. The old row is deactivated when FCM reports its token invalid. |
| Several phones | One row per phone, up to 10 active per account. |
| Failures | Network or server errors, and a missing FCM token, retry with backoff from 30 s up to 10 min. An expired session retries at the next session refresh. |

### Setup

The database migration (`20261121145146_push_notifications`) and the test RPC (`20261125110000_push_test_notification`) are part of the normal migrations. The Firebase packages are listed under [Installation and setup](#2-add-the-packages-that-are-not-in-the-repository).

1. **Firebase:** in the [Firebase console](https://console.firebase.google.com/), create or open the project. Add an Android app with package name `com.DefaultCompany.SignLanguage`, which is under Player Settings > Android > Identification. Copy its `google-services.json` to `Sign Language/Assets/` (git-ignored).
2. **Server credentials:** in Firebase, open Project settings > Service accounts > Generate new private key. Store the whole JSON as the Supabase Edge Function secret `FCM_SERVICE_ACCOUNT` (Dashboard > Edge Functions > Secrets), then delete the downloaded file. It must never be put in Unity.
3. **Deploy:** from the `Supabase/` folder (not the repository root; see [Set up the backend](#4-set-up-the-backend)), run:
   ```
   npx supabase login
   npx supabase functions deploy push-dispatch --project-ref <project ref> --no-verify-jwt
   ```
   `--no-verify-jwt` is required: the database calls the function with a shared secret stored in Vault (`push_dispatch_secret`), which the function checks before doing anything.
4. **Unity:**
   - In Player Settings > Android > Publishing Settings > Build, tick **Custom Main Gradle Template** and **Custom Gradle Properties Template**.
     - **Custom Main Manifest** may stay ticked. `Assets/Plugins/Android/AndroidManifest.xml` is Firebase's manifest, with `MessagingUnityPlayerActivity` as the launcher.
     - The build step adds the notification permission, default channel, icon and colour on top of it.
   - Run **Assets > External Dependency Manager > Android Resolver > Force Resolve**.
   - Run **Idak Sawtak > Push > Add Phone Notifications Setting**. It adds the "Phone notifications" row to `NotificationSettings.unity` and keeps your edits.
   - **Idak Sawtak > Push > Check Android Push Setup** must report no problems. Then build for Android.

### Testing and diagnostics

- **Automated:** `Supabase/tests/push_notifications_test.sql` (database, rolled back) and the push edit-mode tests in Unity.
- **Send a test push:** run `select public.send_test_push('<user id>');` in the SQL Editor. It goes through the real pipeline, only to that account's phones.
  - A signed-in app can call the same RPC with no argument; it only ever targets the caller. Anonymous callers are refused.
  - The result shows `active_devices`, `queued` and `push_allowed`.
  - Each account can send one test every 30 seconds.
- **Registered phones:** `select user_id, platform, locale, active, last_seen_at, deactivated_reason from public.push_devices;`
- **Delivery log:** `select status, last_error, attempts from public.push_outbox order by id desc limit 20;`
  - `sent` means FCM accepted the push.
  - `skipped` with `read` means the recipient already saw it in the app.
  - `pending` with 0 attempts means `push-dispatch` is not reachable. Check `select status_code, content from net._http_response order by id desc limit 3;` and the function's logs in the Supabase dashboard.
  - No row at all means the recipient has no active phone.

**Device checklist** (account A on the phone, account B elsewhere):
1. Install the build, sign in as A and allow notifications. `push_devices` shows an active row for A.
2. With the app in the background, B sends A a friend request. "New Friend Request" appears, and tapping it opens Community.
3. B sends A a chat message. "New Message" / "B sent you a message." appears without the text, and tapping it opens the conversation.
4. Swipe the app away (do not force-stop) and repeat step 3. Tapping starts the app, signs in and opens the conversation.
5. Lock the phone and repeat step 3. The notification appears on the lock screen.
6. B sends three quick messages. One notification is shown, not three.
7. With the app open in the chat, B sends a message. It appears live, with no system notification.
8. Switch the app language and send again. The text arrives in the new language.
9. Turn off "Phone notifications" in Notification settings. Nothing arrives on the phone, but the in-app list still fills.
10. Sign out of A and send A a message. Nothing arrives, and A's row is inactive.
11. Sign in as another account C. The row now belongs to C, and messages to A no longer arrive. Sign back in as A, and step 3 works again.
12. Sign out with airplane mode on, turn airplane mode off and reopen the app while signed out. Messages to A do not arrive.

## Database migrations

The files in [`Supabase/supabase/migrations/`](Supabase/supabase/migrations/) are the exact SQL applied to the live database, named `<version>_<name>.sql`. To rebuild the database, apply them in version order. As of 2026-11-26, all of them are applied.

- Most were applied as tracked migrations and appear in `supabase_migrations.schema_migrations` under the same version. The files up to 20261109 were verified identical to the live records.
- Some were applied from the Supabase SQL Editor, so the live history records them under a different version or not at all:
  - `push_test_notification` is recorded as 20261123212705.
  - `health_quiz_five_questions` is recorded as 20261124183007.
  - `rebrand_idak_sawtak` is recorded as 20261124204713, and its reserved usernames as `reserve_idak_sawtak_usernames`.
  - `follows_and_admin_users`, `community_privacy_messages_suggestions`, `gems_streak_freeze_privacy_moderation`, `learning_details_review_mistakes` and `review_mistake_retry` are not recorded.
- Two migrations contain `DELETE` statements and were applied from the SQL Editor through the matching scripts in `Supabase/manual/`: `community_friends_remove_block` and `admin_5_delete_user`.
- `Supabase/manual/apply_missing_letter_vocabulary_levels_v2.sql` (Missing Letter words and levels) is applied but is not a numbered migration. `Supabase/manual/proposed_xp_privacy_hardening.sql` is a proposal and is **not** applied.
- Migrations are additive: removed features and content are hidden, unpublished or moved to archive lessons rather than deleted.
- The numbered scripts directly in `Supabase/` (`00_`–`13_`, `users_auth_setup.sql`) and the root `SignLanguage.sql` are earlier drafts. Those marked SUPERSEDED or NOT APPLIED must not be run.

<details>
<summary><strong>Migration history (53 migrations)</strong></summary>

| Version | Name | Summary |
|---|---|---|
| 20261108222328 | recognition_metadata | `recognition_models` table; exercises store their recognition model key and expected label |
| 20261108222413 | numbers_quiz_20_questions | Numbers quiz extended to 20 questions (later reduced) |
| 20261108222623 | submit_lesson_v3 | `submit_lesson`: atomic server grading, hearts, pass rule, XP once, streak |
| 20261108223016 | revoke_expected_label_trigger_fn | Removes direct access to a trigger-only function |
| 20261108225204 | levels_1_2_finish_completes | Numbers learning levels have no hearts; finishing completes them |
| 20261109101353 | numbers_quiz_15_questions | Numbers quiz reduced to 15 questions; removed questions moved to an unpublished question bank |
| 20261109200618 | community_profiles_usernames | Usernames unique ignoring case, format rules, reserved names, community profile fields |
| 20261109202206 | community_friends_tables | `user_blocks` and `user_reports` |
| 20261109202356 | community_friends_functions | Search, profile card, friend requests, reports, suggestions (rate limited) |
| 20261109202432 | community_friends_permissions | Friend tables readable only by signed-in users; writes only through functions |
| 20261109202704 | community_chat | Conversations, participants and messages (participants only), Realtime publication |
| 20261109203000 | community_friends_remove_block | Remove friend, block and unblock (applied from the SQL Editor) |
| 20261109205513 | community_friend_avatars | Friends can view each other's avatars |
| 20261111175654 | admin_1_roles_moderation_schema | Roles, single owner by UUID, moderation, appeals, audit log and report evidence |
| 20261111175837 | admin_2_enforcement_appeals | Suspensions and bans enforced in the database; account status and appeals |
| 20261111180408 | admin_3_dashboard_functions | Dashboard functions: overview, analytics, users, reports, appeals, content publishing |
| 20261111180438 | admin_4_audit_immutable | Audit log and moderation history are append-only |
| 20261111181000 | admin_5_delete_user | Owner-only permanent account deletion with typed confirmation (applied from the SQL Editor) |
| 20261111181715 | admin_6_audit_text | Audit list returns before and after states as text |
| 20261111182523 | admin_7_status_privacy | Account status is only returned for the caller |
| 20261111194525 | community_delete_messages | "Delete for me" and "delete for everyone" (soft delete, pushed over Realtime) |
| 20261111203837 | usernames_mandatory | Every account has a username; placeholder until chosen |
| 20261111204102 | usernames_hidden_until_chosen | Accounts without a chosen username are hidden from search and suggestions |
| 20261111213825 | gamify_1_achievements | Achievements with XP rewards, awarded once by the server |
| 20261111214001 | community_reactions_replies | Message reactions and replies |
| 20261111214204 | notifications_center | Notifications with categories, deduplication, preferences and Realtime |
| 20261111214328 | weekly_leaderboard | Weekly XP leaderboard with opt-out and block filtering |
| 20261111214537 | notifications_cleanup_reactions | Deleted messages also leave reaction notifications |
| 20261112104145 | onboarding_progress | Onboarding progress (feature later removed) |
| 20261113141813 | remove_onboarding | Onboarding functions removed; columns kept as deprecated |
| 20261113194923 | letters_unit | Alphabet unit: 31 signs, learning levels, final quiz and badges |
| 20261113202927 | learning_levels_not_graded | Only final quizzes are graded; Numbers quiz pass mark set to 70% |
| 20261113214234 | letters_learning_like_numbers | Alphabet levels follow the Numbers structure; extra exercises moved to a practice bank |
| 20261113221616 | suggested_friends_v2 | Suggestions: mutual friends first, then a daily rotation; dismissals |
| 20261114101741 | aleff_is_plain_alef | The `aleff` sign is shown as the plain alef ا |
| 20261114221231 | sign_games | Server-built game rounds, scoring, personal bests, daily XP cap and game badges |
| 20261115204915 | app_audit_fixes | One learning-day policy by time zone; streak and stats fixes |
| 20261116083034 | health_unit | Health unit, model registration, lessons, quiz and badges |
| 20261116091119 | health_one_lesson | Health becomes one learning lesson plus the final quiz |
| 20261116115251 | sign_universe | Sign Universe entries, signed-name attempts and change feed |
| 20261116134943 | sign_universe_admin_names | Owner-managed extra names |
| 20261116140211 | sign_universe_mine_boolean | Small fix to the "manage names" flag |
| 20261116210823 | sign_universe_guest_names | The owner signs guest names letter by letter |
| 20261120215648 | mixed_sign_games | Health and mixed decks, Speed modes, configurable timers |
| 20261121145146 | push_notifications | Push devices, outbox, texts, dispatch trigger and cron jobs |
| 20261121230000 | follows_and_admin_users | Followers/following (friends = mutual follow); admin user search and filters |
| 20261122100000 | community_privacy_messages_suggestions | Searchable profile, privacy and messaging rules, suggestion refresh |
| 20261123100000 | gems_streak_freeze_privacy_moderation | Gems ledger, streak freeze, follower-list privacy, appeal repairs |
| 20261124100000 | learning_details_review_mistakes | Detailed Progress and mistake review; idempotent lesson submission |
| 20261124120000 | health_quiz_five_questions | Health quiz reduced to 5 questions; removed questions archived |
| 20261125100000 | review_mistake_retry | Retry a single reviewed mistake, graded on the server |
| 20261125110000 | push_test_notification | `send_test_push` for testing the push pipeline |
| 20261125120000 | rebrand_idak_sawtak | Server-generated texts use Idak Sawtak / إيدك صوتك; reserved usernames |

</details>

## Repository structure

```
Sign-Language/
├── Sign Language/                Unity project (open this folder in Unity)
│   ├── Assets/
│   │   ├── Scenes/               One scene per screen (Roadmap, Lesson, Quiz, Games, Community, ...)
│   │   ├── Scripts/              Application code, grouped by feature:
│   │   │   ├── Auth/, Supabase/        Accounts, sessions and the Supabase client (REST, Realtime, Storage)
│   │   │   ├── Learning/, Roadmap/     Lessons, quizzes, camera, recognition sessions, Sima's animation
│   │   │   ├── HandTracking/           MediaPipe integration and camera-frame geometry
│   │   │   ├── Games/, Gamification/   Games, achievements, XP
│   │   │   ├── Profile/, ProgressPage/, Settings/   Profile, Detailed Progress, account settings
│   │   │   ├── Community/, Notifications/, Push/, Leaderboard/, SignUniverse/
│   │   │   ├── Localization/, Theming/, UI/, Core/   Bilingual text, themes, shared components, app start-up
│   │   │   ├── Admin/                  Owner dashboard and account notices
│   │   │   └── Editor/                 Unity Editor tools that build and update scenes
│   │   ├── AI/                   Deployed recognition packages (C# recognizers, do not edit)
│   │   ├── Resources/            Runtime-loaded data: model files, localization tables, catalogs
│   │   ├── Art/, Prefabs/, UI/, Fonts/, Shaders/   Visual assets
│   │   ├── Plugins/              Native Android/iOS secure storage and the Android manifest
│   │   └── Tests/                Edit-mode tests (recognition parity, orientation, push)
│   └── Packages/manifest.json    Unity package dependencies
├── AI/                           Recognition packages: Python reference pipelines, manifests, test vectors
├── Supabase/                     Run Supabase CLI commands from this folder
│   ├── supabase/                 Supabase CLI project (config.jsonc)
│   │   ├── migrations/           SQL migrations applied to the database
│   │   └── functions/            Edge Functions: delete-account, push-dispatch
│   ├── manual/                   Email templates and scripts applied from the SQL Editor
│   ├── tests/                    Rolled-back SQL test scripts
│   └── tools/                    Content generators for lesson and vocabulary SQL
├── Docs/                         Feature guides and manual test checklists
└── SignLanguage.sql              Early schema draft, superseded by Supabase/supabase/migrations
```

The model files loaded at runtime are in `Assets/Resources/Recognition/`: one `.bytes` file per package, plus the MediaPipe hand, face and pose landmarker models.

## Installation and setup

### Requirements
- Unity **6000.3.11f1**, with Android Build Support (and iOS Build Support if building for iOS).
- A Supabase project, and the Supabase CLI to deploy Edge Functions.
- A Firebase project, for push notifications only.
- Git. Some packages are installed from Git URLs.

### 1. Clone the repository
```
git clone https://github.com/YasmineMakhlouf/Sign-Language.git
```

### 2. Add the packages that are not in the repository
These packages are too large for GitHub. Place the `.tgz` files in `Sign Language/Packages/`; the project's `manifest.json` already references them.

- **MediaPipe Unity Plugin:** `com.github.homuler.mediapipe-0.16.3.tgz` from the [MediaPipeUnityPlugin v0.16.3 release](https://github.com/homuler/MediaPipeUnityPlugin/releases/tag/v0.16.3). Without it, the app still compiles and runs, but camera recognition is reported as unavailable.
- **Firebase Unity SDK 14.2.0:** `com.google.firebase.app-14.2.0.tgz`, `com.google.firebase.messaging-14.2.0.tgz` and `com.google.external-dependency-manager-1.2.190.tgz`, from the [Google APIs for Unity archive](https://developers.google.com/unity/archive). See [Push notifications](#push-notifications) for the rest of the setup.

### 3. Open the project
Open the `Sign Language` folder in Unity Hub with Unity 6000.3.11f1. The first import resolves the Git packages and can take several minutes.

### 4. Set up the backend
> **Supabase CLI:** always run `supabase` / `npx supabase` commands from the `Supabase/` folder, which contains the CLI project in `Supabase/supabase/` (`config.jsonc`, `functions/`, `migrations/`). Do not run them from the repository root: Windows paths are case-insensitive, so the CLI can treat `Supabase/` itself as the project folder and use the wrong configuration or linked project.

1. Create a Supabase project and apply the SQL files in `Supabase/supabase/migrations/` in version order (see [Database migrations](#database-migrations)). Then run `Supabase/manual/apply_missing_letter_vocabulary_levels_v2.sql` for the Missing Letter game.
2. Deploy the Edge Functions in `Supabase/supabase/functions/` with the Supabase CLI, from the `Supabase/` folder: `delete-account` for account deletion, and `push-dispatch` for push notifications (with the `FCM_SERVICE_ACCOUNT` secret, as described in [Push notifications](#push-notifications)).
3. In Supabase Auth, enable email confirmation and paste the email templates from `Supabase/manual/`. Add the app's redirect URL (`sawtakbeidak://auth-callback` by default) to the allowed redirect URLs.
4. In Unity, open **Idak Sawtak > Supabase Settings** and enter the project URL and the **publishable** key.
5. For push notifications, add your own `google-services.json` to `Assets/`.

The settings asset (`Assets/Resources/SupabaseSettings.asset`), `google-services.json` and all service-account files are git-ignored. They must never be committed. The Unity settings must never contain a secret or service-role key; server-side keys belong only in the Edge Functions' environment.

### 5. Run
Open `Assets/Scenes/MainMenu.unity` and press Play, or build for Android from **File > Build Profiles**. The camera requires a webcam in the Editor and camera permission on a device.

### Updating a recognition model
Replace the package files from a new deployment version (`Assets/AI/<package>/` and its `.bytes` file in `Assets/Resources/Recognition/`), then run the edit-mode tests, which check the checksums and the parity test vectors.

## Testing

- **Unity:** Window > General > Test Runner > EditMode. Covers recognition package integrity, Python/C# parity, camera orientation and push routing.
- **Database:** each script in `Supabase/tests/` runs inside a transaction that is always rolled back, so it leaves no data behind. There is one script per feature area (learning units, quizzes, games, community, follows, privacy, gems and streaks, moderation, Sign Universe, push notifications and XP).
- **Manual:** feature guides and device test checklists are in [`Docs/`](Docs/).

## Development status and limitations

The project is a working prototype and is not production-ready.

**Implemented**
- Authentication, profile, settings, password reset and account deletion.
- Mandatory usernames, enforced by the database (the setup screen is generated by an Editor menu; see below).
- Learning roadmap with three units (Numbers, Alphabet, Health), lessons, server-graded final quizzes and mistake review.
- On-device recognition for Numbers, Alphabet and Health signs.
- Six games, XP, gems, streaks with streak freeze, achievements, progress page and weekly leaderboard.
- Community (followers, friends, real-time chat, reactions, reports), in-app and push notifications, and Sign Universe.
- Arabic/English interface with right-to-left layout, light/dark themes and accessibility settings.
- Owner moderation dashboard.

**Partially implemented or still being verified**
- Testing on Android phones is in progress; most testing so far has been in the Unity Editor. iOS has not been tested on a device.
- A pre-presentation quality pass added the following. All of it compiles, but none of it has been tested in Play Mode or on a device yet:
  - Arabic for the remaining learner-facing messages and for dates.
  - Android Back navigation.
  - The camera **Open Settings** flow.
  - A fix for the missing "…" on bold labels.
- These changes are written but take effect only after their Unity Editor menus are run:
  - The mandatory username screen (`UsernameSetup.unity`). Until it is built, new accounts go straight to the Roadmap and can pick a username in Community.
  - The font of the Phone notifications settings row.
  - Removing an unused button and two hidden, unused level arrows.
- The Health recognizer's face-position rule is an uncalibrated preview.
- Some of Sima's sign animations still need refinement.
- Recognition accuracy has not been formally measured with real users (see [AI limitations](#limitations)).

## Future improvements

- More units and sign vocabulary, with matching recognition models.
- Recognition of signs that involve movement, not only static hand shapes.
- Calibrating the Health position rule on full-frame recordings.
- Collecting data from more Lebanese signers and evaluating accuracy on real devices.
- Full device testing on Android and iOS, and performance tuning ahead of a release build.

## Supported platforms

| Platform | Status |
|---|---|
| Unity Editor (Windows) | Primary development and testing environment |
| Android (ARM64) | Target platform; the app has been built and installed on a phone, and device testing is in progress |
| iOS | Planned; Keychain storage, camera permission and deep-link setup are implemented but not yet tested on a device |

## Third-party assets and attribution

- **Sima** is based on the *PicoChan* 3D character by Picola Inc. (`Assets/Picola/PicoChan`). It is used under its publisher's terms.
- **MediaPipe** by Google, through the **MediaPipe Unity Plugin** by homuler.
- **Firebase Unity SDK** by Google, for push notifications.
- **ArASL** (Arabic Alphabets Sign Language dataset), used as supplementary training data for the alphabet model.
- **RTLTMPro** (hk1ll3r) and **Arabic RTL Text Engine** (Akshayykadam), for Arabic text rendering.
- **TextMesh Pro** and other Unity packages, under the Unity Companion License.
- Fonts: Almarai, Fredoka and Comfortaa.

Each third-party component remains under its own licence. This repository does not grant any rights to redistribute them. No licence file is currently provided for the project's own code.

## Author

**Yasmine Makhlouf**, Computer Science, University of Balamand. Individual senior project.
