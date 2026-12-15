# Sign games: Guess the Sign, Match the Signs, Camera Challenge, Speed Challenge, Memory

All six games are on the Games screen. Guess the Missing Letter is unchanged. The five sign games share one flow:

1. **Setup.** Pick **Numbers 0–10** or **Letters**. Memory also has Easy, Medium and Hard. The setup screen shows your personal bests.
2. **Start.** `start_game_session` builds the round on the **server**, using the active models' classes:
   - numbers 0–10
   - the 31 letter signs, where `aleff` = ا
3. **Play.** Sima performs each sign using her verified clips from `SignAnimationLibrary`, the same clips the lessons use.
4. **Save.** At the end, `submit_game_session` scores the answers itself and awards XP once, within a daily cap per game. It also checks achievements. The results show what was saved: "+12 XP", "New personal best!", or the daily-limit message.

| Game | Round | Hearts | XP (max per round) | Personal best |
|---|---|---|---|---|
| Guess the Sign | 10 signs with 4 options each. Replay shows the sign again | 3 | 1 per correct + 5 if finished (15) | Most correct |
| Match the Signs | 4 sign cards (pictures of Sima holding each sign) + 4 meanings. Tapping a sign makes Sima perform it | – | 8, or 10 with no mistakes | Fewest mistakes |
| Camera Challenge | 5 numbers or letters to sign. Uses the deck's own model and the 1 s steady hold. Try again / Skip | 3 | 2 per recognized sign (10) | Most recognized |
| Speed Challenge | 60 s. Sima signs, you pick from 4, the next sign follows at once | – | 1 per correct (20) | Most correct |
| Memory | Easy 4, Medium 6 or Hard 8 pairs. A sign card and its meaning make a pair. Turning a sign card makes Sima perform it | – | 6 / 9 / 12, +3 for ≤ pairs + 2 moves | Fewest moves |

**Daily XP limit:** 60 XP per game per UTC day. XP rows use `source_type` 'bonus' and `award_key` `game:<session id>`.

**Achievements:**
- Game Time: finish 1 game.
- Game Explorer: finish all 5 sign games.
- Quick Hands: 15 correct in one Speed Challenge.

## Server rules (migration `20261114221231_sign_games`)
- **Questions:** the round's signs, answer options and memory board are created and stored by the server. Options are 4 different signs from the same deck, in random order.
- **Scoring:** the server re-scores from the stored round. A choice that wasn't offered, answers out of order, answers after the last heart, pairing an already matched sign, or a memory move on a matched card are all refused.
- **Timing comes from the server's clock:**
  - each answer needs a minimum time (0.6 s for Guess, 0.8 s per pairing, 0.5 s per memory move, 1 s per recognized sign)
  - Speed Challenge can't be submitted before 55 s
  - Speed Challenge can't have more answers than 1 per 0.35 s
- **Camera answers** are checked like the lessons: the deck's model, its active version, the expected label, and confidence between 0.6 and 1.
- **One submission per round.** Starting a new round closes an unfinished one; it is kept, but never scored. Rounds expire after 30 minutes. A learner can start at most 40 rounds in 10 minutes.
- **Access:** learners can read only their own `game_sessions` and `game_stats`, and can't write either directly.
- **Nothing was dropped or deleted.** `achievement_metric` was replaced by a superset of itself, and three badges were inserted.

## Unity setup (once)
1. Run **Idak Sawtak > Fixes > Apply Sign Games (keeps your edits)**. On Games.unity it:
   - adds `[CharacterStage]`: Sima for the games, with her camera rendering into `Assets/Art/Games/GamesCharacterView.renderTexture`, plus a SignSnapshotter
   - adds a setup panel to each of the five games
   - adds Sima's view and a Replay button (Guess, Speed, Match, Memory)
   - re-lays Match's cards below Sima
   - makes Memory a 4 × 4 grid (cards 9–16 come from the MemoryCard prefab)
   - gives Camera Challenge the lessons' camera, Try again / Skip, and a large target label

   Each step is skipped when it's already done, and old elements are only hidden. Build Games Scene runs the same code.
2. Open Games.unity and check `[CharacterStage] > Sima` (you can edit her like in Lesson.unity).

## Test checklist (Play mode / device)
| # | Step | Expected |
|---|---|---|
| 1 | Games screen | All six cards say Play. The five sign games show "Numbers & letters" |
| 2 | Guess the Sign > Numbers | Sima signs. 4 numbers. Correct/wrong feedback. Replay works. 10 questions, then results with "+XP" |
| 3 | Guess the Sign > Letters | 4 Arabic letters, shaped correctly. "It was ب" on a wrong answer |
| 4 | Match the Signs | 4 pictures of Sima + 4 meanings, no overlap. Tapping a picture makes Sima sign it. Wrong pairs flash |
| 5 | Camera Challenge > Numbers / Letters | Camera preview. A wrong sign doesn't count. Holding the right sign for 1 s gives "Great job!". Skip costs a heart. Leaving releases the camera |
| 6 | Speed Challenge | 60 s countdown. Answers advance immediately. Results show the correct count and personal best |
| 7 | Memory > Easy / Medium / Hard | 8 / 12 / 16 cards. Turning a sign card makes Sima sign. Mismatches turn back. Moves and time count up |
| 8 | Play the same game many times | XP stops at 60 for that game today, and the results say so |
| 9 | Back from a round / results | Returns to the setup panel. Back again returns to Games |
| 10 | Offline | The setup panel shows a connection message. Nothing is claimed as saved |
| 11 | Missing Letter, lessons, quizzes | Unchanged |
