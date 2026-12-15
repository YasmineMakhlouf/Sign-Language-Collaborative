using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using SawtakBeidak.Supabase.Realtime;
using UnityEngine;

namespace SawtakBeidak.Community
{
    public sealed class CommunityLive : MonoBehaviour
    {
        private const int MaxRememberedIds = 2000;

        private static CommunityLive instance;

        public event Action<ChatMessageDto> MessageReceived;
        public event Action<ChatMessageDto> MessageUpdated;
        public event Action<string, string, string> ReadMarkerChanged;
        public event Action<RealtimeState> StateChanged;
        public event Action Resynced;

        public RealtimeState State => socket?.State ?? RealtimeState.Offline;
        public string UserId { get; private set; }

        private RealtimeSocket socket;
        private CommunityRepository repository;
        private DateTimeOffset? lastSeen;
        private readonly HashSet<string> seenIds = new HashSet<string>();
        private readonly Queue<string> seenOrder = new Queue<string>();
        private bool catchingUp;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        public static CommunityLive Current => instance;

        public static CommunityLive EnsureStarted()
        {
            var client = SupabaseClient.Shared;
            string userId = client?.Auth.CurrentSession?.userId;
            if (client == null || string.IsNullOrEmpty(userId)) return null;

            if (instance == null)
            {
                var go = new GameObject("[CommunityLive]");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<CommunityLive>();
                client.Auth.SessionChanged += instance.OnSessionChanged;
            }
            instance.StartFor(client, userId);
            return instance;
        }

        private void StartFor(SupabaseClient client, string userId)
        {
            if (socket != null && UserId == userId && socket.IsRunning) return;
            StopSocket();

            UserId = userId;
            repository = new CommunityRepository(client.Database);
            lastSeen = null;
            seenIds.Clear();
            seenOrder.Clear();

            socket = new RealtimeSocket(client.Settings.ProjectUrl, client.Settings.PublishableKey, client.Auth.GetAccessTokenAsync);
            socket.StateChanged += s => StateChanged?.Invoke(s);
            socket.PostgresChange += OnPostgresChange;
            socket.Subscribed += OnSubscribed;
            socket.Log += message => Debug.Log("[Realtime] " + message);
            socket.Start("community:" + userId, new[]
            {
                new PostgresChangeFilter("messages", "INSERT"),
                new PostgresChangeFilter("messages", "UPDATE"),
                new PostgresChangeFilter("conversation_participants", "UPDATE"),
            });
        }

        public void NoteSeen(string createdAt)
        {
            if (ServerTime.TryParse(createdAt, out var t) && (!lastSeen.HasValue || t > lastSeen.Value)) lastSeen = t;
        }

        private void OnSessionChanged(SupabaseSession session)
        {
            if (session == null || session.userId != UserId) StopSocket();
        }

        private void StopSocket()
        {
            if (socket == null) return;
            socket.Stop();
            socket = null;
            UserId = null;
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused && socket != null && socket.IsRunning && socket.State != RealtimeState.Live) socket.ReconnectNow();
        }

        private void OnDestroy()
        {
            var client = SupabaseClient.Shared;
            if (client != null) client.Auth.SessionChanged -= OnSessionChanged;
            StopSocket();
            if (instance == this) instance = null;
        }

        [Serializable] private class MessageFrame { public MessagePayload payload; }
        [Serializable] private class MessagePayload { public MessageData data; }
        [Serializable] private class MessageData { public ChatMessageDto record; }
        [Serializable] private class ParticipantFrame { public ParticipantPayload payload; }
        [Serializable] private class ParticipantPayload { public ParticipantData data; }
        [Serializable] private class ParticipantData { public ParticipantDto record; }

        private void OnPostgresChange(string table, string type, string json)
        {
            try
            {
                if (table == "messages" && (type == "INSERT" || type == "UPDATE"))
                {
                    var record = JsonUtility.FromJson<MessageFrame>(json)?.payload?.data?.record;
                    Deliver(record);
                }
                else if (table == "conversation_participants")
                {
                    var record = JsonUtility.FromJson<ParticipantFrame>(json)?.payload?.data?.record;
                    if (record != null && !string.IsNullOrEmpty(record.conversation_id))
                        ReadMarkerChanged?.Invoke(record.conversation_id, record.user_id, record.last_read_at);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Realtime] Couldn't read a change: " + e.Message);
            }
        }

        private void Deliver(ChatMessageDto message)
        {
            if (message == null || string.IsNullOrEmpty(message.id)) return;
            if (Remember(message.id))
            {
                NoteSeen(message.created_at);
                MessageReceived?.Invoke(message);
                return;
            }
            bool changed = (message.IsDeleted && Remember(message.id + "#deleted")) | (message.IsHidden && Remember(message.id + "#hidden"));
            if (!string.IsNullOrEmpty(message.updated_at) && Remember(message.id + "#u" + message.updated_at)) changed = true;
            if (changed) MessageUpdated?.Invoke(message);
        }

        private bool Remember(string id)
        {
            if (!seenIds.Add(id)) return false;
            seenOrder.Enqueue(id);
            if (seenOrder.Count > MaxRememberedIds) seenIds.Remove(seenOrder.Dequeue());
            return true;
        }

        private async void OnSubscribed(bool resubscribed)
        {
            if (!resubscribed)
            {
                Resynced?.Invoke();
                return;
            }
            if (catchingUp || repository == null) return;
            catchingUp = true;
            try
            {
                await CatchUpAsync();
            }
            finally
            {
                catchingUp = false;
            }
            if (this != null) Resynced?.Invoke();
        }

        private async Task CatchUpAsync()
        {
            var since = (lastSeen ?? DateTimeOffset.UtcNow.AddMinutes(-10)).AddSeconds(-5);
            for (int page = 0; page < 10; page++)
            {
                var result = await repository.GetMessagesSinceAsync(ServerTime.Format(since));
                if (this == null || !result.Success || result.Value.messages == null) return;
                foreach (var message in result.Value.messages)
                {
                    Deliver(message);
                    string changed = string.IsNullOrEmpty(message.changed_at) ? message.created_at : message.changed_at;
                    if (ServerTime.TryParse(changed, out var t) && t > since) since = t;
                }
                if (!result.Value.has_more) return;
            }
        }
    }
}
