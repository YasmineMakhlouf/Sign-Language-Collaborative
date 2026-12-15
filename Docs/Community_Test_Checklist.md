# Community: two-account test checklist

Database rules are already covered by the rolled-back SQL tests in `Supabase/tests/community_*.sql`
(29 + 98 checks + avatar policy, all passing). This checklist covers what needs real devices: the Unity UI,
the WebSocket connection and persistence across restarts.

**Setup:** two accounts (A and B), e.g. Unity Editor (A) and an Android/iOS build or a second machine (B).

| # | Step | Expected | Result |
|---|---|---|---|
| 1 | A: bottom bar → **Community** (between Games and Progress) | Community opens on **Chats** with the bar still visible; header shows **Live**; switching Learn / Games / Community / Progress / Profile all work and the highlight slides | |
| 2 | A: Discover → "Create username" → `Sima123`, Save | "Available" while typing, then saved | |
| 3 | B: try username `sima123` | "Already taken (usernames ignore upper/lower case)"; Save refused | |
| 4 | B: try `admin_b`, `ab`, `1abc` | Reserved / invalid messages; Save refused | |
| 5 | B: pick another username, Save. Search `Sima123` | A appears (exact match works even if A is private) | |
| 6 | B: **Add**; tap Add again quickly | One request only; card shows "Request sent" + Cancel | |
| 7 | A: Discover | "Friend requests" shows B; Discover badge 1; Community tab badge 1 in the bottom bar | |
| 8 | A: **Accept** | Both see each other under Friends | |
| 9 | A: Chats → New chat (pencil) → B → send "Hello" | Bubble "Sending…" → "Sent" | |
| 10 | B: Chats (don't refresh) | Chat with A appears with unread badge 1 and preview "Hello" | |
| 11 | B: open the chat | Message shown; A's bubble changes to **Seen** without refreshing | |
| 12 | Quit Unity / close the app on both; reopen | History and unread counts are the same (persisted in PostgreSQL) | |
| 13 | B: turn off Wi-Fi; header shows Reconnecting… / Offline. A sends 3 messages. B: Wi-Fi on | B reconnects (Live) and shows the 3 messages once each | |
| 14 | B: offline, send a message | "Not sent · tap to retry"; online again, tap → sent once | |
| 15 | A: send 35 messages; B: open chat, scroll up → "Load earlier messages" | Older messages load above, in order, no duplicates | |
| 16 | A: Chats search "hel" | Finds the chat by message text; "zzz" shows "No chats match" | |
| 17 | A: open B's profile → **Remove friend** | Chat stays readable; composer replaced by "You're not friends anymore…" | |
| 18 | B: re-add, A accepts; A: chat menu (⋯) → **Block** | B can't find A, can't send a request; B's chat with A disappears | |
| 19 | A: Community settings → Blocked users → Unblock | B is unblocked (not friends) | |
| 20 | A: report one of B's messages (tap the bubble) | "Thanks. Your report was sent."; row in `user_reports` with `message_snapshot` | |
| 21 | A: settings → turn off "Allow messages" | B's composer shows "Messages are turned off"; sending refused | |
| 22 | Play a lesson, the quiz and a game | Unchanged behaviour (XP, streak, progress) | |
| 23 | A: tap (or hold) one of B's messages → **Report message**, pick a reason, add details, turn on "Share the 5 earlier messages" | "Thanks. Your report was sent."; the report is in Owner Dashboard → Reports → Pending with the message and context | |
| 24 | A: B's profile (or chat ⋯ menu) → **Report**; report again | One report only; confirmation shown; B is never told | |
| 25 | A: hold one of B's messages → **Delete for me** | Gone for A only; B still sees it; A's unread / preview update | |
| 26 | A: hold own message → **Delete for everyone** | Both phones show "This message was deleted" within a second (WebSocket), previews update | |
| 27 | B offline (Wi-Fi off) while A deletes a message for everyone; B back online | B shows the placeholder after reconnecting; still deleted after reopening the chat / restarting | |
| 28 | A: hold one of B's messages | No "Delete for everyone" option (the server also refuses it) | |
| 29 | Owner: open the report from step 23 after A deleted that message | Evidence still shows the original text; "Remove message" isn't offered for a deleted message | |

Unauthorized access is denied on the server (verified by the SQL tests: a third user reads 0 messages,
0 conversations and 0 read markers, can't call `get_messages` or `send_message` for that conversation, and
anonymous requests are refused).
