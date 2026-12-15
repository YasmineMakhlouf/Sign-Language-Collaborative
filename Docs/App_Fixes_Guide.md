# Missing Letter camera game, camera feedback, Settings navigation, Suggested friends

## One-time Unity setup

Run **Idak Sawtak > Fixes > Apply App Fixes (keeps your edits)**. Each step is skipped when it is already done.

1. **Games.unity:** "Guess the Missing Letter" gets the camera frame, a status line, and Try again / Skip. The old letter-choice buttons are removed.
2. **Notifications.unity:** the old settings overlay is removed. The gear now opens Notification settings.
3. **NotificationSettings.unity:** created and added to Build Settings.
4. **Community.unity:** a Refresh button on "Suggested for you".
5. **Quiz.unity and Community.unity:**
   - "♥" labels now read "heart" (the app's fonts have no ♥, so it showed as a box).
   - The reaction captions grow from 18 to 22 pt.

The builders (Build Games Scene, Build Leaderboard + Notifications Scenes, Build Community Scene) produce the same result from scratch.

**Developer only:** **Idak Sawtak > Developer > Show Recognition Diagnostics** (off by default) shows the model name, confidence, fps and hand points on camera screens. Learners never see them, and release builds can't turn it on.

## Guess the Missing Letter

- The word shows one `_` in place of exactly one letter.
- The learner signs that letter to the camera.
  - The Letters model must recognize exactly that letter, held steadily for 1 second.
  - Then the letter fills the gap: "Great job! Sign recognized!"
- **Try again** restarts the attempt.
- **Skip (−1 heart)** appears after 20 s or after two readings of another letter. It shows the word and costs a heart.
- No sign demonstration is shown.
- Only letters with a trained sign can be hidden. In the current words, the plain alef ا (in باندا) has no trained sign, so it is never hidden.

## Navigation

| Tap | Opens | Back returns to |
|---|---|---|
| Profile > Settings | Settings | Profile |
| Settings > Notifications | Notification settings (switches) | Settings |
| Bell (Learn header) | Notification center (list) | Learn |
| Gear in the notification center | Notification settings | Notification center |

## Suggested friends (Community > Discover)

- **Who appears:** every eligible learner (active, public, "Show me in suggestions" on). People with mutual friends come first, then a rotation that changes daily.
- **Who never appears:** you, your friends, anyone with a pending request in either direction, anyone blocked in either direction, and anyone you dismissed.
- **Each card:** avatar, name, @username, "N mutual friends" or "Suggested for you", **Add Friend**, and **Dismiss**.
  - Add Friend sends a request (never a friendship) and the button changes to **Request Sent**.
  - Tap the card to open the profile.
- **Refresh** shows the next learners, then starts over.

## Manual tests (Unity, signed in, camera available)

| # | Steps | Expected |
|---|---|---|
| 1 | Games > Guess the Missing Letter | Picture, the word with one clean `_` (no stray letters or digits), and the camera with "Show your hand to the camera" |
| 2 | Sign a different letter, then a wrong / unclear sign | "That's a different letter. Try again" / "Try again. Sign slowly and clearly". No progress |
| 3 | Sign the missing letter for 1 s | The letter fills the gap; "Great job! Sign recognized!"; Next |
| 4 | Wait 20 s | "Skip (−1 heart)" appears; Skip reveals the word and costs a heart |
| 5 | Close the game | The camera light turns off |
| 6 | Any lesson, quiz or Missing Letter with the camera | No model name, version, % or raw class labels anywhere |
| 7 | Profile > Settings | The Settings screen (Account, Preferences, Accessibility, About) |
| 8 | Settings > Notifications | Notification settings with switches; Back returns to Settings |
| 9 | Learn > bell | The notification list; the gear opens Notification settings; Back returns to the list |
| 10 | Community > Discover | "Suggested for you" lists learners; Add Friend → "Request Sent"; Dismiss removes the card; Refresh shows others |
| 11 | The other account | Sees the request; after it's accepted, both are in each other's Friends list |
| 12 | Regression | Numbers / Letters lessons and quizzes, login, chat and notifications work as before |
