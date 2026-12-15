# Learning levels, final quizzes and the Letters unit

## Structure (roadmap = published lessons)

| Unit | Level | Content | Type | Screen |
|---|---|---|---|---|
| 1 Numbers | 1 | Numbers 0–5 | Learning (`learn`) | Lesson screen |
| 1 Numbers | 2 | Numbers 6–10 | Learning (`learn`) | Lesson screen |
| 1 Numbers | 3 | Numbers Final Quiz (0–10), 15 questions | Final quiz (`quiz`) | Quiz screen |
| 2 Letters | 1 | ا ب ت ث ج | Learning (`learn`) | Lesson screen |
| 2 Letters | 2 | ح خ د ذ ر | Learning | same |
| 2 Letters | 3 | ز س ش ص ض | Learning | same |
| 2 Letters | 4 | ط ظ ع غ ف | Learning | same |
| 2 Letters | 5 | ق ك ل م ن | Learning | same |
| 2 Letters | 6 | ه و ي لا ال ة | Learning | same |
| 2 Letters | 7 | Letters Final Quiz: 20 questions covering all 31 signs | Final quiz | Quiz screen |

## Learning levels vs final quizzes

**Only final quizzes are graded.** The database enforces this: the `lessons_only_quizzes_are_graded` check means any lesson that isn't a quiz has `max_mistakes = 0` and `passing_score = 0`.

### Learning levels (Numbers 1–2, Letters 1–6): one system for both units

Every learning level is a `learn` lesson of `guided_sign` cards, one per sign, played on the **same learning screen** (`LessonScreen`, `Lesson.unity`):
1. **Learn:** the badge shows the number or Arabic letter. Sima signs it automatically; **Replay** signs it again.
2. **Practice:** "Start practice" opens the camera below Sima. The card's own model checks the sign: the Numbers model for numbers, the Letters model for letters.
   - Live feedback: no hand, "…", "I don't recognise that sign", or "I see X. Try signing Y."
   - A sign counts only when it is held steadily for 1 second.
3. **Continue** moves to the next card. **Finish** saves through `submit_lesson`: "Level complete!", 10 XP once, the next level unlocks, achievements are checked.

There are no hearts, no score and no failing: signs not recognized are saved as "skipped".

Only the content differs between units: the sign, Sima's clip and the recognition model.

Identification, multiple-choice and matching questions belong to the **final quizzes** for both units. The ones first generated for Letters Levels 1–6 are kept, unpublished, in "Letters – practice bank".

### Final quizzes (Numbers Level 3, Letters Level 7)

- 3 hearts and a 70% passing score.
  - The 3rd mistake ends the attempt, so in practice you need 13 of 15 (Numbers) or 18 of 20 (Letters). The intro screen says so.
- A wrong answer costs a heart; there's a results screen with pass or fail.
- XP is awarded once. Stars follow the score.
- Sima never demonstrates the answer before you respond: quiz camera questions have no demo. Identification questions show Sima's sign because that *is* the question.

## Recognition

Each camera question names its model in the database, and the app loads only that model:
- Numbers use `numbers_v2_handcount`.
- Letters use `alphabet_v2_combined` 1.0.0.

The server accepts a camera answer only if the model, its version, the expected sign and a confidence of 0.6 or more all match.

## One-time Unity setup

Run **Idak Sawtak > Letters > Apply Letters Patches (keeps your edits)** once more. Steps already done are skipped.

The only new step is in `Lesson.unity`: the sign badge auto-sizes, so لا and ال fit. The roadmap step finds nothing to change (Unit 1 has 3 levels, Unit 2 has 7).

## Known issue in the animations (unresolved)

`Letter_dal.anim` (د) and `Letter_thal.anim` (ذ) still contain identical poses.
- No question asks you to tell them apart by sight.
- Camera practice uses the model, which distinguishes them.
- Fix the ذ clip in `SignEditing.unity` when you have the correct sign.

## Manual tests (Unity, signed in): Numbers Level 1 and Letters Level 1 side by side

| # | Step | Expected (identical for both, except the sign, clip and model) |
|---|---|---|
| 1 | Tap the level on the roadmap | The learning screen (Lesson scene) opens, "1 / 6" for Numbers and "1 / 5" for Letters |
| 2 | First card | The badge shows 0 or ا; Sima signs it automatically; the caption reads "Watch Sima sign it" |
| 3 | Replay | Sima signs it again from the neutral pose |
| 4 | Start practice | Camera below Sima. Feedback: no hand, then "…", then "I see …", then "That's ا! Nicely signed." once the sign is held for 1 s |
| 5 | Continue | Next card; the progress bar advances; Sima signs the next sign |
| 6 | Finish | "Level complete! You went through all 6 numbers / 5 letters…", +10 XP the first time, then "Back to roadmap" |
| 7 | Roadmap | The level is completed with 3 stars; the next level is unlocked |
| 8 | Replay the level | No XP again |
| 9 | Letters Level 6 | لا, ال and ة fit in the badge and render correctly |
| 10 | Final quizzes | Quiz screen with hearts, 70% (13/15 or 18/20 effective), no Sima demo on camera questions, pass or fail |
| 11 | Development builds | The camera feedback line shows the model: `numbers_v2_handcount` for Numbers, `alphabet_v2_combined` for Letters |
