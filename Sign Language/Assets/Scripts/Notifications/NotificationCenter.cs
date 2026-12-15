using System;
using System.Collections;
using SawtakBeidak.Supabase;
using SawtakBeidak.Supabase.Realtime;
using UnityEngine;

namespace SawtakBeidak.Notifications
{
    public sealed class NotificationCenter : MonoBehaviour
    {
        private static NotificationCenter instance;

        public event Action<int> UnreadChanged;
        public event Action<RealtimeNotification> Received;

        public int Unread { get; private set; }
        public string UserId { get; private set; }
        public RealtimeState State => socket?.State ?? RealtimeState.Offline;

        private RealtimeSocket socket;
        private NotificationRepository repository;
        private bool refreshQueued;
        private bool refreshImmediate;
        private float lastRefresh = -999f;
        private int localVersion;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        public static NotificationCenter Current => instance;

        public static NotificationCenter EnsureStarted()
        {
            var client = SupabaseClient.Shared;
            string userId = client?.Auth.CurrentSession?.userId;
            if (client == null || string.IsNullOrEmpty(userId)) return null;
            if (instance == null)
            {
                var go = new GameObject("[NotificationCenter]");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<NotificationCenter>();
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
            repository = new NotificationRepository(client.Database);
            localVersion++;
            SetUnread(0);
            socket = new RealtimeSocket(client.Settings.ProjectUrl, client.Settings.PublishableKey, client.Auth.GetAccessTokenAsync);
            socket.PostgresChange += OnPostgresChange;
            socket.Subscribed += _ => QueueRefresh();
            socket.Log += message => Debug.Log("[Notifications] " + message);
            socket.Start("notifications:" + userId, new[]
            {
                new PostgresChangeFilter("notifications", "INSERT"),
                new PostgresChangeFilter("notifications", "UPDATE"),
            });
            QueueRefresh();
        }

        public void QueueRefresh(bool immediate = false)
        {
            if (immediate) refreshImmediate = true;
            if (refreshQueued || !isActiveAndEnabled) return;
            refreshQueued = true;
            StartCoroutine(RefreshSoon());
        }

        public void SetUnreadLocally(int unread)
        {
            localVersion++;
            SetUnread(Mathf.Max(0, unread));
        }

        public void ApplyServerUnread(int unread)
        {
            if (unread < 0) { QueueRefresh(true); return; }
            localVersion++;
            SetUnread(unread);
        }

        private IEnumerator RefreshSoon()
        {
            if (!refreshImmediate)
            {
                float wait = Mathf.Max(0.3f, 2f - (Time.unscaledTime - lastRefresh));
                yield return new WaitForSecondsRealtime(wait);
            }
            refreshImmediate = false;
            refreshQueued = false;
            lastRefresh = Time.unscaledTime;
            if (repository == null) yield break;
            int version = localVersion;
            var task = repository.GetSummaryAsync();
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) { Debug.LogException(task.Exception); yield break; }
            if (task.Result.Success && version == localVersion && task.Result.Value.unread >= 0) SetUnread(task.Result.Value.unread);
        }

        private void SetUnread(int value)
        {
            if (Unread == value) return;
            Unread = value;
            UnreadChanged?.Invoke(value);
        }

        [Serializable] private class Frame { public Payload payload; }
        [Serializable] private class Payload { public Data data; }
        [Serializable] private class Data { public RealtimeNotification record; }

        private readonly System.Collections.Generic.HashSet<string> chimed = new System.Collections.Generic.HashSet<string>();

        private static bool IsFresh(string change, RealtimeNotification record)
        {
            if (string.Equals(change, "INSERT", StringComparison.OrdinalIgnoreCase)) return true;
            return Community.ServerTime.TryParse(record.created_at, out var at) && (DateTimeOffset.UtcNow - at).TotalMinutes < 2;
        }

        private void OnPostgresChange(string table, string type, string json)
        {
            if (table != "notifications") return;
            RealtimeNotification record = null;
            try { record = JsonUtility.FromJson<Frame>(json)?.payload?.data?.record; }
            catch (Exception e) { Debug.LogWarning("[Notifications] Couldn't read a change: " + e.Message); }
            QueueRefresh();
            if (record == null || string.IsNullOrEmpty(record.id) || record.user_id != UserId) return;
            if (string.IsNullOrEmpty(record.read_at))
            {
                Received?.Invoke(record);
                if (record.type != "achievement_unlocked" && IsFresh(type, record) && chimed.Add(record.id + "|" + record.created_at))
                    SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.Notification);
            }
            if (record.type == "achievement_unlocked" && string.IsNullOrEmpty(record.read_at))
                Gamification.AchievementCelebration.CheckSoon();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) return;
            if (socket != null && socket.IsRunning && socket.State != RealtimeState.Live) socket.ReconnectNow();
            QueueRefresh();
        }

        private void OnSessionChanged(SupabaseSession session)
        {
            if (session == null || session.userId != UserId)
            {
                StopSocket();
                SetUnread(0);
            }
        }

        private void StopSocket()
        {
            if (socket == null) return;
            socket.Stop();
            socket = null;
            UserId = null;
        }

        private void OnDestroy()
        {
            var client = SupabaseClient.Shared;
            if (client != null) client.Auth.SessionChanged -= OnSessionChanged;
            StopSocket();
            if (instance == this) instance = null;
        }
    }

    [Serializable]
    public class RealtimeNotification
    {
        public string id;
        public string user_id;
        public string type;
        public string category;
        public string title;
        public string body;
        public string read_at;
        public string created_at;
    }
}
