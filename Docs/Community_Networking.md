# Community chat: networking design (Networking 2)

Idak Sawtak's private chat uses **two channels between the phone and the server**:

| Channel | Protocol | Used for | Code |
|---|---|---|---|
| Request / response | HTTPS (REST, PostgREST RPC) over TCP + TLS | Every *action*: send a message, load history, friend requests, search | `Assets/Scripts/Community/Data/CommunityRepository.cs` |
| Persistent push | **WebSocket** (RFC 6455) over TCP + TLS, Phoenix channel protocol | Server → client *events*: a new message, a read receipt | `Assets/Scripts/Supabase/Realtime/RealtimeSocket.cs`, `Assets/Scripts/Community/Data/CommunityLive.cs` |

There is no separate socket server. Supabase Realtime (an Elixir/Phoenix service) reads PostgreSQL's
write-ahead log through **logical replication** and forwards each committed row to the subscribed sockets.

```
 Phone A (Unity)                        Supabase                               Phone B (Unity)
 ───────────────                        ────────                               ───────────────
 send_message ── HTTPS POST /rest/v1/rpc/send_message ──► PostgreSQL
                                          │ INSERT into messages (RLS, rules, rate limit)
 ◄────────────── 200 {"message": {...}} ──┤ COMMIT ──► WAL ──► Realtime
                                                                  │ checks B's RLS for this row
                                                                  └── WebSocket frame ───────────► "postgres_changes"
                                                                                                    bubble appears
 ◄── WebSocket frame "UPDATE conversation_participants" (B's read marker) ◄── mark_conversation_read ── B opens chat
 "Seen" appears
```

## 1. Client-server communication

- The Unity app is always the **client**. It never talks to another phone directly (no peer-to-peer), so phone
  numbers, IP addresses and locations are never exchanged between users.
- Actions are **stateless HTTP requests** (`UnityWebRequest`). Each carries the user's JWT in
  `Authorization: Bearer …`; PostgreSQL turns it into `auth.uid()` and applies Row Level Security.
- All rules run **on the server** inside `SECURITY DEFINER` functions (only friends, no blocks, 1–1000 characters,
  30 messages per minute). A modified app can't skip them: the tables have no INSERT/UPDATE/DELETE grants at all.

## 2. WebSockets and persistent connections

1. **Handshake.** `ClientWebSocket.ConnectAsync("wss://<project>.supabase.co/realtime/v1/websocket?apikey=…&vsn=1.0.0")`
   sends an HTTP `GET` with `Upgrade: websocket`; the server answers `101 Switching Protocols`. From then on the
   same TCP connection carries **full-duplex frames** in both directions.
2. **Application protocol (Phoenix channels).** Every frame is a JSON object:
   `{"topic", "event", "payload", "ref", "join_ref"}`. The client joins one channel:
   ```json
   {"topic":"realtime:community:<user id>","event":"phx_join","ref":"1","join_ref":"1",
    "payload":{"config":{"postgres_changes":[
        {"event":"INSERT","schema":"public","table":"messages"},
        {"event":"UPDATE","schema":"public","table":"conversation_participants"}]},
      "access_token":"<JWT>"}}
   ```
   The server replies `{"event":"phx_reply","ref":"1","payload":{"status":"ok"}}`. `ref` matches requests to
   replies on an asynchronous connection (like a sequence number).
3. **Server push.** New rows arrive as `{"event":"postgres_changes","payload":{"data":{"type":"INSERT",
   "table":"messages","record":{...}}}}`. The app reacts at once: there is **no polling**.
4. **Keep-alive (heartbeat).** Every 25 s the client sends `{"topic":"phoenix","event":"heartbeat","ref":"n"}`.
   If the previous heartbeat got no reply, the connection is considered dead (half-open TCP connection, e.g. the
   phone switched from Wi-Fi to mobile data) and is dropped.
5. **Message framing.** A WebSocket message may arrive in several frames; `ReceiveLoopAsync` buffers until
   `EndOfMessage` before parsing.
6. **One sender at a time.** `ClientWebSocket` allows one pending send, so sends go through a `SemaphoreSlim`.

## 3. Reconnection and reliability

| Problem | What the app does |
|---|---|
| Connection lost (network change, server restart, heartbeat timeout) | Reconnect with **exponential backoff**: 1, 2, 5, 10, 20, 30 s (+ random jitter so many phones don't reconnect in the same instant). The header shows Live / Reconnecting… / Offline. |
| App sent to background, then reopened | `OnApplicationPause(false)` reconnects immediately instead of waiting for the backoff. |
| Messages sent while this phone was offline | After every **re-subscription** the app calls `get_messages_since(<last seen − 5 s>)` and merges the result (**catch-up**). |
| Token expires during a long session (1 h JWT) | The heartbeat loop asks for a fresh token and sends `access_token` on the channel. |
| The same message arrives twice (RPC reply + WebSocket push + catch-up) | **Idempotency**: every message carries a `client_id` (UUID made on the phone). The database has `unique (sender_id, client_id)`, so a retried send never creates a second row, and the app's `ChatMessageStore` merges rows by `id` and `client_id`. |
| Send fails (offline) | The bubble shows "Not sent · tap to retry"; the retry reuses the same `client_id`. |
| Ordering | Messages are ordered by server time `created_at` (`clock_timestamp()`), ties by `id`. Pending bubbles stay at the bottom until the server assigns their time. |

## 4. Real-time data exchange and security

- **Authorization per row.** Realtime evaluates the subscriber's RLS policy
  `messages_read_participants` for every row before forwarding it, so user C never receives A↔B messages, even
  though everyone subscribes to the same table.
- **Read receipts.** `mark_conversation_read` moves `conversation_participants.last_read_at`; the UPDATE is pushed
  to the other participant, whose bubbles change from "Sent" to "Seen".
- **Unread counts.** Unread = messages from the other user newer than my `last_read_at` (computed by the server).
- **Pagination.** History is loaded newest-first, 30 at a time, using a keyset cursor `(created_at, id)` rather
  than `OFFSET`, so pages stay correct while new messages arrive.
- **Rate limiting** protects the server and other users: 30 messages per minute and 1000 per day per sender,
  20 friend requests per hour.

## 5. Where to look in the code

| Concept | File / function |
|---|---|
| WebSocket connect, frames, heartbeat, backoff | `RealtimeSocket.RunAsync`, `RunConnectedAsync`, `HeartbeatLoopAsync`, `ReceiveLoopAsync` |
| Channel join / reply matching | `RealtimeSocket.BuildJoin`, `Handle` |
| Catch-up after reconnect, duplicate filter | `CommunityLive.OnSubscribed`, `CatchUpAsync`, `Remember` |
| Optimistic send, retry, idempotency | `ConversationPanel.Send`, `DeliverAsync`; `ChatMessageStore.Upsert` |
| Server rules | `public.send_message`, `public.get_messages`, `public.get_messages_since` (migration `community_chat`) |
| Row-level authorization | policies `messages_read_participants`, `conversation_participants_read` |

## 6. How to demonstrate it

1. Sign in on two devices (or the Editor + a phone) with two accounts that are friends.
2. Open the same chat on both; send from A. B's bubble appears without refreshing (WebSocket push).
3. On B, the message is read; A's bubble changes to "Seen" (read-marker UPDATE pushed back).
4. Turn off Wi-Fi on B. The header shows "Reconnecting…". Send three messages from A. Turn Wi-Fi back on:
   B reconnects with backoff, then the catch-up fetch shows the three messages once each.
5. In the Unity console, `[Realtime]` log lines show connection loss, backoff delays and heartbeat timeouts.
