# Idak Sawtak — database integration plan (learning system)

Status: **proposal, nothing executed on the live database.** Prepared 2026-11-06 from read-only probes of the live
project (publishable key, `select=<column>&limit=0`, which returns no rows) and from the Unity code.
Each migration below stops without changing anything if the database isn't in the expected state.

## 1. What the live database has (probed)

| Table | Columns seen | Used by the app |
|---|---|---|
| units | id, title, description, sort_order, is_published, created_at, updated_at | Roadmap, Progress, Profile |
| lessons | id, unit_id, title, description, sort_order, xp_reward, lesson_type, is_published, **passing_score**, … | Roadmap, Lesson |
| exercises | id, lesson_id, type, prompt, instructions, content, media_path, sign_id, sort_order, … | Lesson |
| exercise_options | id, exercise_id, option_text, is_correct, media_path, sort_order | Lesson (choice exercises) |
| signs | id, label, thumbnail_path, description, … | Lesson |
| lesson_sessions | id, user_id, lesson_id, started_at, completed_at, status, score, correct_answers, xp_earned | nothing writes it yet |
| exercise_attempts | id, session_id, exercise_id, selected_option_id, is_correct, attempted_at | nothing writes it yet |
| user_progress | user_id, lesson_id, status, best_score, updated_at (no id) | Roadmap, Progress, Profile (read) |
| xp_transactions | id, user_id, amount, source_type, source_id, description, created_at | Progress, Profile (sum of amount) |
| streaks | user_id, current_streak, longest_streak, last_active_date, updated_at | Progress, Profile |
| user_settings | user_id, timezone, sound_enabled, notifications_enabled, updated_at | Progress (timezone) |
| profiles | id, username, display_name, age_group, role, … (no xp/level, no onboarding_completed_at yet) | Profile, Settings |
| badges / user_badges | id, code, description, criteria, icon_path / user_id, badge_id, earned_at | Profile (read) |
| ai_model_versions | id, name, version, storage_path, trained_at, is_active, created_at, updated_at | not used |
| sign_practice_attempts | id, created_at, confidence, … | not used |
| notifications | id, type, user_id, created_at | not used |

**No table has a field that names the recognition model or the expected class of an exercise.**
`lessons.lesson_type` is `learn` for Numbers 0–5. Selecting a model from titles is not acceptable, so explicit
metadata is required (migration 11).

## 2. What is missing for a fully working learning system

| Need | Today | Fix |
|---|---|---|
| Which model checks an exercise, and the expected class | nothing | **11** `recognition_models` + `exercises.recognition_model_key`, `exercises.expected_label` |
| Store guided-sign attempts | `exercise_attempts` stores only an option | **12** recognition columns on `exercise_attempts` |
| Mistakes | nothing | **12** views `my_mistakes`, `my_open_mistakes` (latest attempt wrong) |
| Save a finished lesson, XP, streak | `07` drafted but grades guided signs as 100% → **must not run** | **13** `submit_lesson(p_lesson_id, p_answers, p_signs)` v2 |
| Level unlocking | display rule in the app only (RoadmapRules) | **13** server refuses submissions for locked lessons (same order as the app) |
| Pass mark | `lessons.passing_score` exists, unused | **13** completion requires `score >= passing_score` |
| Read published content when signed in | works (Level 1 loads) | 06 only if 05 shows a missing SELECT policy |
| Onboarding completed flag | not needed (onboarding removed 2026-11-13) | — |
| Account deletion | missing | **09** + Edge Function (already drafted, pending) |
| Badges awarded | `badges.criteria` undefined | later stage: define criteria, award inside `submit_lesson` |
| Total XP / level | computed in the app by summing `xp_transactions` | fine for now; optional cached column later |

## 3. Order to run (each after review)

1. **05_inspect_learning_schema.sql** (read-only) — review the output. It shows types, constraints, enums, RLS
   policies and triggers that the publishable key can't see (e.g. whether `lesson_sessions.status` allows `failed`,
   whether `exercise_attempts.selected_option_id` is NOT NULL, existing policies).
2. **11_recognition_metadata.sql** — STEP 1 (schema), STEP 2 (read-only preview), then STEP 3 with the six Numbers
   0–5 exercise ids confirmed. After this the lesson selects `numbers_v2_handcount` from the database and the
   development override is no longer needed.
3. **12_guided_sign_attempts.sql**.
4. **13_submit_lesson_v2.sql** (replaces 07; 07 must never be run).
5. Unity Stage 5 (below), then end-to-end test with a test account.
6. 09 when you want account deletion live (onboarding was removed; 08 deleted).

Decisions to review before 13:
- Pass mark when `lessons.passing_score` is null: currently 0 (any graded score passes).
- A lesson with no graded exercises can't be completed through `submit_lesson` (no XP without a verified answer).
- A failed attempt keeps/sets status `in_progress` and logs the session as `failed`.
- One submission per lesson per 10 seconds.
- Existing `ai_model_versions` / `sign_practice_attempts` are left untouched (see §5).

## 4. Unity work that goes with it (Stage 5, after the migrations run)

- Lesson screen: remember, per guided-sign exercise, the first **Recognized** result whose label equals the
  expected label (model key, model version, label, confidence). Unknown / no hand / collecting / uncertain are never
  sent. Wrong recognized signs may be sent (they become mistakes).
- On Finish: call `submit_lesson` with `p_answers` (choice exercises) and `p_signs` (sign results); show score,
  pass/fail, XP gained, streak; then reload the Roadmap (unlock comes from `user_progress`).
- `LessonProgressRepository`: new argument + new response fields (`passed`, `passing_score`).
- Progress/Profile pages already read `user_progress`, `xp_transactions`, `streaks` — no change needed.
- Mistakes screen (optional): read `my_open_mistakes`.
- Remove the development override once 11 is filled.

## 5. Existing tables not used by this plan

`ai_model_versions` (name, version) and `sign_practice_attempts` (confidence, …) already exist but nothing uses them
and their full columns aren't visible with the publishable key. The plan keeps attempts in `exercise_attempts`
(already linked to `lesson_sessions`, which `submit_lesson` writes) and adds `recognition_models` keyed by the
stable model identifier, because an exercise must point at a model, not at one version row. After you send the 05
output we can decide to drop or reuse those two tables; nothing in 11–13 depends on them.

## 6. Limitation

Recognition runs on the phone, so the server can only check that a reported result is consistent (right model,
version, class, confidence, unlocked lesson, XP once). It can't prove the camera saw the sign. XP is bounded per
lesson and awarded once, lessons unlock in order, and every attempt is logged.
