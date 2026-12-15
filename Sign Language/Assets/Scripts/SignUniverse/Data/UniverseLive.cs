using System;
using SawtakBeidak.Supabase;
using SawtakBeidak.Supabase.Realtime;
using UnityEngine;

namespace SawtakBeidak.SignUniverse
{
    public sealed class UniverseLive : IDisposable
    {
        public event Action Changed;
        public event Action<RealtimeState> StateChanged;
        public RealtimeState State => socket?.State ?? RealtimeState.Offline;
        public bool IsRunning => socket != null && socket.IsRunning;

        private RealtimeSocket socket;
        private string userId;

        public void Start(string forUserId)
        {
            var client = SupabaseClient.Shared;
            if (client == null || string.IsNullOrEmpty(forUserId)) return;
            if (socket != null && socket.IsRunning && userId == forUserId) return;
            Stop();
            userId = forUserId;
            socket = new RealtimeSocket(client.Settings.ProjectUrl, client.Settings.PublishableKey, client.Auth.GetAccessTokenAsync);
            socket.StateChanged += OnState;
            socket.PostgresChange += OnChange;
            socket.Subscribed += OnSubscribed;
            socket.Log += message => Debug.Log("[Sign Universe Realtime] " + message);
            socket.Start("sign-universe:" + forUserId, new[] { new PostgresChangeFilter("sign_universe_feed", "INSERT") });
        }

        public void Stop()
        {
            if (socket == null) return;
            socket.StateChanged -= OnState;
            socket.PostgresChange -= OnChange;
            socket.Subscribed -= OnSubscribed;
            socket.Stop();
            socket = null;
            userId = null;
        }

        public void OnResume()
        {
            if (socket != null && socket.IsRunning && socket.State != RealtimeState.Live) socket.ReconnectNow();
        }

        public void Dispose() => Stop();

        private void OnState(RealtimeState state) => StateChanged?.Invoke(state);

        private void OnChange(string table, string type, string json)
        {
            if (table == "sign_universe_feed") Changed?.Invoke();
        }

        private void OnSubscribed(bool resubscribed) => Changed?.Invoke();
    }
}
