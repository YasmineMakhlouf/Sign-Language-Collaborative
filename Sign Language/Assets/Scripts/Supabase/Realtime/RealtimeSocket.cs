using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace SawtakBeidak.Supabase.Realtime
{
    public enum RealtimeState
    {
        Offline,
        Connecting,
        Subscribing,
        Live,
        Reconnecting,
    }

    [Serializable]
    public class PostgresChangeFilter
    {
        public string @event = "*";
        public string schema = "public";
        public string table;

        public PostgresChangeFilter(string table, string changeEvent)
        {
            this.table = table;
            @event = changeEvent;
        }
    }

    /// <summary>
    /// A small Supabase Realtime client over one persistent WebSocket (Phoenix channels protocol, JSON v1.0.0).
    ///
    /// Networking concepts it shows:
    ///  - Client-server over a full-duplex TCP connection: an HTTP Upgrade turns into a WebSocket; both sides can
    ///    send at any time, so new messages are PUSHED by the server instead of polled by the app.
    ///  - Application protocol on top of the socket: every frame is {topic, event, payload, ref, join_ref}.
    ///    "phx_join" subscribes a channel; the server answers with "phx_reply" carrying the same ref.
    ///  - Keep-alive: a "heartbeat" every 25 s. A missing reply means the connection is dead (e.g. the phone
    ///    switched networks): the socket is dropped and a new one is opened.
    ///  - Reconnection with exponential backoff (1, 2, 5, 10, 20, 30 s) so a failing server isn't hammered.
    ///    After every re-subscribe <see cref="Subscribed"/> fires so the app can fetch what it missed.
    ///  - Authentication on the channel: the user's JWT is sent in phx_join and refreshed with "access_token",
    ///    and the server only forwards rows that the user's Row Level Security policies allow.
    /// All callbacks run on Unity's main thread (the awaits resume through Unity's synchronization context).
    /// </summary>
    public sealed class RealtimeSocket
    {
        public const string ProtocolVersion = "1.0.0";
        public const int HeartbeatMilliseconds = 25000;
        private const int ConnectTimeoutMilliseconds = 15000;
        private static readonly int[] BackoffSeconds = { 1, 2, 5, 10, 20, 30 };

        public event Action<RealtimeState> StateChanged;

        public event Action<string, string, string> PostgresChange;

        public event Action<bool> Subscribed;

        public event Action<string> Log;

        public RealtimeState State { get; private set; } = RealtimeState.Offline;
        public int ReconnectAttempt { get; private set; }
        public int FramesReceived { get; private set; }
        public int FramesSent { get; private set; }
        public bool IsRunning => lifetime != null && !lifetime.IsCancellationRequested;

        private readonly string socketUrl;
        private readonly Func<Task<string>> tokenProvider;
        private readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);

        private CancellationTokenSource lifetime;
        private ClientWebSocket socket;
        private string channelTopic;
        private List<PostgresChangeFilter> changes;
        private int nextRef;
        private string joinRef;
        private string pendingHeartbeatRef;
        private string currentToken;
        private bool everSubscribed;
        private bool skipNextDelay;

        public RealtimeSocket(string projectUrl, string apiKey, Func<Task<string>> tokenProvider)
        {
            socketUrl = BuildSocketUrl(projectUrl, apiKey);
            this.tokenProvider = tokenProvider ?? throw new ArgumentNullException(nameof(tokenProvider));
        }

        public static string BuildSocketUrl(string projectUrl, string apiKey)
        {
            string url = (projectUrl ?? string.Empty).Trim().TrimEnd('/');
            if (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) url = "wss://" + url.Substring(8);
            else if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) url = "ws://" + url.Substring(7);
            return url + "/realtime/v1/websocket?apikey=" + Uri.EscapeDataString(apiKey ?? string.Empty) + "&vsn=" + ProtocolVersion;
        }

        public void Start(string topic, IEnumerable<PostgresChangeFilter> subscriptions)
        {
            if (IsRunning) return;
            channelTopic = "realtime:" + topic;
            changes = new List<PostgresChangeFilter>(subscriptions);
            everSubscribed = false;
            ReconnectAttempt = 0;
            lifetime = new CancellationTokenSource();
            _ = RunAsync(lifetime.Token);
        }

        public void Stop()
        {
            if (lifetime == null) return;
            lifetime.Cancel();
            lifetime = null;
            AbortSocket();
            SetState(RealtimeState.Offline);
        }

        public void ReconnectNow()
        {
            if (!IsRunning) return;
            skipNextDelay = true;
            AbortSocket();
        }

        private async Task RunAsync(CancellationToken cancel)
        {
            while (!cancel.IsCancellationRequested)
            {
                SetState(everSubscribed || ReconnectAttempt > 0 ? RealtimeState.Reconnecting : RealtimeState.Connecting);
                try
                {
                    await RunSessionAsync(cancel);
                }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception e)
                {
                    Log?.Invoke("Realtime connection lost: " + e.GetType().Name + " " + e.Message);
                }

                if (cancel.IsCancellationRequested) break;
                SetState(RealtimeState.Reconnecting);
                int seconds = skipNextDelay ? 0 : BackoffSeconds[Math.Min(ReconnectAttempt, BackoffSeconds.Length - 1)];
                skipNextDelay = false;
                ReconnectAttempt++;
                int jitter = seconds == 0 ? 0 : UnityEngine.Random.Range(0, 400);
                Log?.Invoke($"Reconnecting in {seconds} s (attempt {ReconnectAttempt}).");
                try
                {
                    await Task.Delay(seconds * 1000 + jitter, cancel);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
            if (lifetime == null || cancel.IsCancellationRequested) SetState(RealtimeState.Offline);
        }

        private async Task RunSessionAsync(CancellationToken cancel)
        {
            currentToken = await tokenProvider();
            if (string.IsNullOrEmpty(currentToken)) throw new InvalidOperationException("Not signed in.");
            if (Application.internetReachability == NetworkReachability.NotReachable)
                throw new IOException("No internet connection.");

            var ws = new ClientWebSocket();
            socket = ws;
            try
            {
                await RunConnectedAsync(ws, cancel);
            }
            finally
            {
                if (socket == ws) socket = null;
                try { ws.Dispose(); } catch (Exception) { }
            }
        }

        private async Task RunConnectedAsync(ClientWebSocket ws, CancellationToken cancel)
        {
            using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                connectTimeout.CancelAfter(ConnectTimeoutMilliseconds);
                await ws.ConnectAsync(new Uri(socketUrl), connectTimeout.Token);
            }

            SetState(RealtimeState.Subscribing);
            pendingHeartbeatRef = null;
            joinRef = NextRef();
            await SendAsync(ws, BuildJoin(joinRef), cancel);

            using (var sessionEnd = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                var heartbeat = HeartbeatLoopAsync(ws, sessionEnd.Token);
                try
                {
                    await ReceiveLoopAsync(ws, cancel);
                }
                finally
                {
                    sessionEnd.Cancel();
                    try { await heartbeat; } catch (OperationCanceledException) { }
                }
            }
        }

        private async Task HeartbeatLoopAsync(ClientWebSocket ws, CancellationToken cancel)
        {
            while (!cancel.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                await Task.Delay(HeartbeatMilliseconds, cancel);
                if (pendingHeartbeatRef != null)
                {
                    Log?.Invoke("Heartbeat not answered: the connection is dead. Reconnecting.");
                    ws.Abort();
                    return;
                }

                pendingHeartbeatRef = NextRef();
                await SendAsync(ws, "{\"topic\":\"phoenix\",\"event\":\"heartbeat\",\"payload\":{},\"ref\":" + Quote(pendingHeartbeatRef) + "}", cancel);

                string token = await tokenProvider();
                if (!string.IsNullOrEmpty(token) && token != currentToken && State == RealtimeState.Live)
                {
                    currentToken = token;
                    await SendAsync(ws, "{\"topic\":" + Quote(channelTopic) + ",\"event\":\"access_token\",\"payload\":{\"access_token\":"
                                        + Quote(token) + "},\"ref\":" + Quote(NextRef()) + ",\"join_ref\":" + Quote(joinRef) + "}", cancel);
                }
            }
        }

        private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken cancel)
        {
            var buffer = new byte[8192];
            using (var frame = new MemoryStream())
            {
                while (ws.State == WebSocketState.Open && !cancel.IsCancellationRequested)
                {
                    var result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), cancel);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        Log?.Invoke("Server closed the connection: " + result.CloseStatus + " " + result.CloseStatusDescription);
                        return;
                    }
                    frame.Write(buffer, 0, result.Count);
                    if (!result.EndOfMessage) continue;

                    string text = Encoding.UTF8.GetString(frame.GetBuffer(), 0, (int)frame.Length);
                    frame.SetLength(0);
                    FramesReceived++;
                    Handle(ws, text);
                }
            }
        }

        [Serializable] private class Envelope { public string topic; public string @event; public string @ref; }
        [Serializable] private class ReplyEnvelope { public ReplyPayload payload; }
        [Serializable] private class ReplyPayload { public string status; public ReplyResponse response; }
        [Serializable] private class ReplyResponse { public string reason; }
        [Serializable] private class SystemEnvelope { public SystemPayload payload; }
        [Serializable] private class SystemPayload { public string status; public string message; public string extension; }
        [Serializable] private class ChangeEnvelope { public ChangePayload payload; }
        [Serializable] private class ChangePayload { public ChangeData data; }
        [Serializable] private class ChangeData { public string type; public string table; public string schema; }

        private void Handle(ClientWebSocket ws, string text)
        {
            Envelope envelope;
            try { envelope = JsonUtility.FromJson<Envelope>(text); }
            catch (Exception) { Log?.Invoke("Ignored a frame that isn't JSON."); return; }
            if (envelope == null) return;

            switch (envelope.@event)
            {
                case "phx_reply":
                {
                    var reply = JsonUtility.FromJson<ReplyEnvelope>(text)?.payload;
                    if (envelope.@ref != null && envelope.@ref == pendingHeartbeatRef)
                    {
                        pendingHeartbeatRef = null;
                    }
                    else if (envelope.@ref != null && envelope.@ref == joinRef)
                    {
                        if (reply != null && reply.status == "ok")
                        {
                            bool again = everSubscribed;
                            everSubscribed = true;
                            ReconnectAttempt = 0;
                            SetState(RealtimeState.Live);
                            Subscribed?.Invoke(again);
                        }
                        else
                        {
                            Log?.Invoke("Channel join refused: " + (reply?.response?.reason ?? reply?.status ?? "unknown"));
                            ws.Abort();
                        }
                    }
                    break;
                }
                case "system":
                {
                    var system = JsonUtility.FromJson<SystemEnvelope>(text)?.payload;
                    if (system != null && system.status == "error")
                    {
                        Log?.Invoke("Realtime reported an error: " + system.message);
                        ws.Abort();
                    }
                    break;
                }
                case "postgres_changes":
                {
                    var data = JsonUtility.FromJson<ChangeEnvelope>(text)?.payload?.data;
                    if (data != null) PostgresChange?.Invoke(data.table, data.type, text);
                    break;
                }
                case "phx_error":
                case "phx_close":
                    if (envelope.topic == channelTopic)
                    {
                        Log?.Invoke("Channel " + envelope.@event + ": rejoining.");
                        ws.Abort();
                    }
                    break;
            }
        }

        private string BuildJoin(string reference)
        {
            var sb = new StringBuilder();
            sb.Append("{\"topic\":").Append(Quote(channelTopic));
            sb.Append(",\"event\":\"phx_join\",\"payload\":{\"config\":{\"broadcast\":{\"ack\":false,\"self\":false},");
            sb.Append("\"presence\":{\"key\":\"\"},\"postgres_changes\":[");
            for (int i = 0; i < changes.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"event\":").Append(Quote(changes[i].@event))
                  .Append(",\"schema\":").Append(Quote(changes[i].schema))
                  .Append(",\"table\":").Append(Quote(changes[i].table)).Append('}');
            }
            sb.Append("],\"private\":false},\"access_token\":").Append(Quote(currentToken)).Append('}');
            sb.Append(",\"ref\":").Append(Quote(reference)).Append(",\"join_ref\":").Append(Quote(reference)).Append('}');
            return sb.ToString();
        }

        private async Task SendAsync(ClientWebSocket ws, string json, CancellationToken cancel)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            await sendLock.WaitAsync(cancel);
            try
            {
                if (ws.State != WebSocketState.Open) return;
                await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancel);
                FramesSent++;
            }
            finally
            {
                sendLock.Release();
            }
        }

        private string NextRef() => (++nextRef).ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static string Quote(string value) => SupabaseDatabase.JsonString(value ?? string.Empty);

        private void SetState(RealtimeState state)
        {
            if (State == state) return;
            State = state;
            StateChanged?.Invoke(state);
        }

        private void AbortSocket()
        {
            try { socket?.Abort(); } catch (Exception) { }
        }
    }
}
