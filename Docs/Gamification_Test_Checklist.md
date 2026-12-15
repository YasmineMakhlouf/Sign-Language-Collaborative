# Manual test checklist (Unity, two accounts A and B, both with chosen usernames)

Do the setup in `Gamification_Social_Guide.md` first.

| # | Steps | Expected |
|---|---|---|
| 1 | A: finish Numbers 0–5 | After the results, the "Achievement unlocked!" pop-up shows **First Steps** (+10), then **Number Explorer** (+15). Profile XP goes up by the lesson XP plus 25 |
| 2 | A: replay the same lesson | No new pop-up; the XP total is unchanged |
| 3 | A: Progress tab | Achievements show "2 of 10 earned · 20%". Locked badges show progress (e.g. 1/50) and "+XP"; earned ones show the date |
| 4 | Profile | Achievements summary; "View All" opens Progress |
| 5 | A: close the app on the pop-up, reopen | The pop-up shows once more (it wasn't marked seen), then never again, on any phone |
| 6 | Progress > Weekly leaderboard | Ranking shows A with this week's XP. Top 3 have medals with numbers, your row says "(You)", the countdown ticks, and "Last week" works |
| 7 | Turn "Show me on the leaderboard" off | B no longer sees A; A still sees their own rank |
| 8 | B blocks A | They don't see each other on the leaderboard |
| 9 | A and B friends, chat: long-press B's message > Love | Both phones show the reactions pill live. Tap the same reaction again to remove it. Tap the pill to see who reacted, in words |
| 10 | Reply to a message | A reply bar appears above the input; the sent bubble shows the quote. Tapping the quote scrolls to and highlights the original |
| 11 | Delete the original for everyone | The other phone's reply quote becomes "Original message unavailable" and its reactions disappear |
| 12 | Airplane mode, react from the other phone, reconnect | The reaction appears after reconnecting (catch-up) |
| 13 | B sends A a friend request | A's bell shows 1 live. Notifications lists it; tapping opens Community > Discover |
| 14 | B messages A twice | One "B" notification with the newest text; opening the chat marks it read |
| 15 | Notifications > gear > turn Messages off; B messages A | No new message notification |
| 16 | "Mark all read" | The badge disappears |
| 17 | Settings > Accessibility > Text size | Text grows on every screen; Larger fits without overlapping key buttons (check small phones) |
| 18 | Reduce motion on | Screen changes and the pop-up appear without sliding or bouncing |
| 19 | TalkBack / VoiceOver on (device) | Buttons are read with names (e.g. "Notifications, 3 unread"); double-tap activates |
| 20 | Regression: log in, Numbers quiz, Community chat, delete / report messages | Everything works as before |
| 21 | Sign up a new account, verify the email, choose a username | Goes straight to the Learn screen — no tutorial |
| 22 | Log in with an existing account / reopen the app | Goes straight to the Learn screen — no tutorial; Settings has no "Replay tutorial" |
