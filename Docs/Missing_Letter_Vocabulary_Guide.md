# Guess the Missing Letter: level selection and vocabulary levels

## Flow
Games → **Guess the Missing Letter** → **Choose a level** → a level (8 words) → results → Choose a level.

**Back button:**

| Where | Back goes to |
|---|---|
| Choose a level | The Games home |
| Inside a level, before answering anything | Choose a level |
| Inside a level, after answering at least one word | A dialog: "Leave this level? Your answers in this level won't be saved." with **Keep playing** and **Leave** |
| Results ("Back to Levels") | Choose a level |

"Play Again" replays the same level.

## Level selection
- **Layout:** six picture cards in a scrolling 2-column grid, placed inside the scene's SafeArea, below the top bar. Each card shows:
  - the picture
  - "Level N"
  - the category
  - a status line: **Play**, **Locked**, or **Completed · Play again**

| Level | Category | Picture |
|---|---|---|
| 1 | Home | house |
| 2 | Kitchen & Bathroom | fridge |
| 3 | School | school |
| 4 | Nature | tree |
| 5 | Animals | cat |
| 6 | Fruits & Vegetables | apple |

- **Locked:** a gold lock badge (a sprite) and a soft dim over the picture. The picture and name stay readable.
  - Tapping a locked card shows "Complete the previous level to unlock this one!" for 2.5 s and opens nothing.
- **Completed:** three gold stars, and the level stays replayable.
- **Loading and errors:**

| Situation | What the screen shows |
|---|---|
| Loading | "Loading levels…" |
| Signed out | "Sign in to play the levels and save your progress." with **Practice words** |
| Offline, levels never loaded | "Couldn't load the levels…" with **Try again** and **Practice words** |
| Offline, levels loaded earlier | The last server state, with "Couldn't refresh your levels…" |

  The screen never shows a level as unlocked unless the server said so. Practice words are not saved and unlock nothing.

## Unlocking and saving (server side)
- **Unlock rule:** Level 1 is always open. Level N opens only once Level N-1 is **completed**, meaning all 8 words answered with fewer than 3 hearts lost.
- **Checking answers:** `submit_game_level` re-checks every answer: model, active version, the expected letter, and confidence 0.6–1.
  - It refuses a locked level (`level_locked`), an unfinished attempt, duplicate answers, and repeat submissions within 5 s.
  - Learners can't write their progress directly.
- **What doesn't count:** entering or leaving a level unlocks nothing. Running out of hearts saves the attempt, but the level is not completed.
- **Replays:** a completed level stays completed. The best score is kept and attempts are counted.
- **After a level:** the results show "Saving your progress…", then the outcome, for example "Level complete! Level 2 is now unlocked." The selection reloads from Supabase when you go back to it.

## Setup (once)
1. In the Supabase SQL Editor, run `Supabase/manual/apply_missing_letter_vocabulary_levels_v2.sql`.
   - It replaces the first version and is safe to run even if you ran the first version.
   - It is idempotent and changes no existing user data.
2. Optional: run `Supabase/tests/missing_letter_levels_test.sql` in the SQL Editor. It has 33 checks, everything is rolled back, and it should end with "ALL PASSED".
3. In Unity, run **Idak Sawtak > Fixes > Apply App Fixes (keeps your edits)**. On Games.unity it:
   - re-imports the illustrations as sprites
   - adds the level selection (six cards), the "Leave this level?" dialog and the level title
   - hides the old ◀ ▶ buttons

   Each step is skipped if it's already done, so running it again changes nothing. A fresh **Build Games Scene** produces the same objects.

## Manual test checklist
| # | Step | Expected |
|---|---|---|
| 1 | Signed in, new account: Games > Guess the Missing Letter | "Choose a level" with 6 cards and the correct pictures. Level 1 says Play. Levels 2–6 have a gold lock |
| 2 | Tap Level 3 | "Complete the previous level to unlock this one!" No exercise opens |
| 3 | Scroll the grid on a phone (portrait) | Two columns, nothing cut off, no horizontal scroll, notch/safe area respected |
| 4 | Open Level 1, answer 1 word, press Back | "Leave this level?". Keep playing continues; Leave goes back to the selection, and nothing is unlocked |
| 5 | Finish Level 1 losing fewer than 3 hearts | Results: "Level complete! Level 2 is now unlocked." Back to Levels: Level 1 has 3 stars, Level 2 is open |
| 6 | Close the app, reopen it, open the game | Level 1 is still completed and Level 2 is still open |
| 7 | Replay Level 1 and skip 3 words | Out of hearts. Level 1 stays completed and Level 2 stays open |
| 8 | Lose 3 hearts on Level 2 | Not completed: Level 3 stays locked |
| 9 | Airplane mode, then open the game | An error with Try again / Practice words. No level is shown as unlocked by mistake |
| 10 | Sign the missing letter (camera) | Same as before: hold the letter for 1 s, then the gap is filled |
| 11 | Run Apply App Fixes twice | The second run reports "already there". No duplicate LevelSelect or LeaveDialog objects |
| 12 | Numbers / Letters roadmap | Unchanged |

## Arabic word display (fix of 2026-11-14)
**Two causes:**
1. The word label used TMP's simulated **Bold** on the Regular Almarai font. Faux bold adds the font's `boldSpacing` (7 % of an em) after every glyph, which pulled the joined letters apart, in both the masked word and the completed word.
2. The placeholder was built as `prefix ـ␠_␠ـ suffix`, with spaces around the slot. The `_` glyph also sits *below* the baseline (−149…−85 font units, while the joining stroke runs 0…102).

**Fix:**
- The label now uses the real **Almarai Bold** font asset with FontStyles.Normal, and no character or word spacing. `MissingLetterGame` also strips simulated bold at runtime.
- The placeholder has no spaces, for example باب → `بـ_ب`.
  - A tatweel is added only where the neighbouring letters really join the hidden one.
  - Every other letter keeps its form from the full word.
  - The `_` is purple and raised 0.17 em onto the joining line.
- The word sits on a light panel in dark purple, auto-sized from 56 to 110 on one line.

**Check it visually:**
1. Run **Idak Sawtak > Fixes > Apply App Fixes (keeps your edits)**. It switches the font, adds the panel, and removes simulated bold.
2. Run **Idak Sawtak > Games > Preview Missing Letter Words (all 48)**. It builds `Assets/Scenes/Editing/MissingLetterPreview.unity` with every masked and completed word in the game's exact style. It also checks TMP's real layout: missing glyphs, more than one line, text wider than its panel, characters out of right-to-left order, and the slot count.
3. Look through the Game view at 1080 × 1920.
