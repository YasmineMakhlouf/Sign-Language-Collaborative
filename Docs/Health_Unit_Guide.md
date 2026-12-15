# Health unit — setup and test checklist

The Health unit (Unit 3) teaches **Cough, Fever, Oxygen and Pain**. It uses the same learning screen, quiz screen,
roadmap, XP, streak, achievement and progress systems as Numbers and Letters. Only the content, Sima's four `Health_`
clips and the recognition model are new.

## What is where

| Part | Where |
|---|---|
| Model (unchanged) | `D:\Senior Project\AI\runs\final\health_v1_handshape\model.pt` (MD5 `a8f53fe2…`) |
| Deployment package | `D:\Senior Project\AI\deploy\health_v1_handshape_position_preview\1.0.0\` (built by `AI\scripts\build_health_deploy.py`) |
| In Unity | `Assets/AI/Health_v1_handshape_1.0.0/` (recognizer, manifest, readme), `Assets/Resources/Recognition/health_pipeline.bytes`, `face_landmarker.bytes`, `pose_landmarker_lite.bytes` |
| Sima's clips | `Assets/Art/Lesson/Signs/Health_cough.anim`, `Health_fever.anim`, `Health_oxygen.anim`, `Health_pain.anim` |
| Database | migrations `20261116083034_health_unit` + `20261116091119_health_one_lesson` (applied), test `Supabase/tests/health_unit_test.sql` (42/42, rolled back) |

## Content

| Level | Type | Signs | Rules |
|---|---|---|---|
| Health Signs | learning (as Numbers / Letters) | Cough, Fever, Oxygen, Pain | no hearts, finishing completes it, 10 XP once |
| Health Final Quiz | quiz | all four | 10 questions (4 camera, 2 identification, 2 multiple choice, 2 matching), 3 hearts, pass 70 % = 8 of 10 with a heart left, 10 XP once |

Health Signs unlocks after the Letters Final Quiz; the quiz unlocks after Health Signs. (The old "Health Level 2" is kept
unpublished, without exercises.) Badges: **Health Explorer** (Health Signs)
and **Health Master** (final quiz).

## How a Health sign is checked (learner never sees these details)

1. **Hand shape:** the Health model reads it. Below 0.759 confidence the shape is Unknown. Fever is also accepted with
   the back of the hand toward the forehead (automatic, no button). Pain and Oxygen are never turned round.
2. **Position on the face** (MediaPipe face + pose, the Health recorder's preview rule):

   | Sign | Required position |
   |---|---|
   | Cough | the hand covers the mouth |
   | Fever | the hand covers the forehead |
   | Oxygen | the hand covers the mouth **and** the nose |
   | Pain | anywhere |

   No face means a sign that needs a position is Unknown. If the face is lost, the last face is kept for 1 s, then the
   body pose is used.
3. **Over time:** the same answer for most of the last 0.5 s, then held for 1 s on the lesson or quiz screen.
4. **Server:** `submit_lesson` accepts only `health_v1_handshape` 1.0.0, the exercise's own sign and confidence ≥ 0.6.
   A Numbers or Letters reading never completes a Health exercise.

## Unity Editor steps (once)

1. Let Unity import the new files and finish compiling (no errors in the Console).
2. Menu **Idak Sawtak > Health > Apply Health Unit (keeps your edits)**. It:
   - adds the 4 Health entries to the Sign Animation Library (key `Cough`… → `Health_cough.anim`…, Verified on);
   - fixes Roadmap.unity: Unit 3 gets exactly 2 nodes, Health Signs and the quiz (extra nodes are removed and their gap
     closed); the quiz node gets the trophy; the Unit 3 card reads "Health" with a cross icon;
   - checks Sima's stage in Lesson.unity, Quiz.unity and Games.unity (Sima, camera, RenderTexture, library, Character
     layer); it repairs only a missing library reference or a camera that lost the Character layer;
   - lets the lesson badge and quiz answer buttons shrink text to fit "Oxygen" (never larger than now).

   Running it again changes nothing. The dialog lists what it did.
3. Optional: **Idak Sawtak > Health > Check Health Animations**. It should say 4 / 4 with no problems.
4. Optional: **Window > General > Test Runner > EditMode**: run `HealthPackageTests` and `PackageParityTests`.

## Play mode / Android checklist (not yet run)

Play from MainMenu and sign in with an account that has finished Letters (or use the Editor's development unlock).

- Roadmap: Unit 3 "Health" card; 2 nodes (Health Signs, then the quiz with the trophy); Health Signs opens only after the Letters quiz.
- **Sima visible** in Health Signs and the quiz, also after opening the Games tab first (that was the bug).
- Health Signs: Sima signs Cough, Fever, Oxygen, Pain in turn. The badge shows the word. Replay replays it, Continue
  goes on. The camera check runs, and the finish screen shows "+10 XP" the first time. The quiz unlocks.
- **Recognition with your face visible in the camera:**
  - Cough: a fist over the mouth is Cough; the same fist on the chest or forehead is "I don't recognise that sign".
  - Fever: a flat hand on the forehead works with the palm **and** with the back toward the forehead.
  - Oxygen: a claw over the mouth and nose works; over the mouth only does not.
  - Pain: the Pain hand shape anywhere.
- Quiz: intro says 10 questions · 3 hearts; a wrong answer or skip loses a heart (same animation). The third heart lost
  is a fail; 8 or more correct with a heart left is a pass. Retry works; a second pass gives no XP.
- After each lesson: the Learn header, Profile and Progress XP and streak update. Health Explorer and Health Master
  each unlock once.
- Numbers and Letters still work as before (they don't start face tracking).
- Android: frame rate on a Health camera question. Hand, face and pose run together, about 50 ms per frame on the
  development PC.

## Known limitations (from the model's own evaluation)

- The hand shape was trained on 224×224 close-ups from 4–5 recording groups. There is no locked test, and real
  full-frame recordings don't exist yet.
- The position rule is the **uncalibrated preview** the owner approved on 2026-11-15. A hand merely *near* the right place
  is Unknown.
- An Oxygen claw shown with the **back** of the hand to the camera is read as Pain by the model. Pain has no position check.
