using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Firebase;
using Firebase.Messaging;
using UnityEngine;

namespace SawtakBeidak.Push.Fcm
{
    public sealed class FirebasePushMessagingProvider : IPushMessagingProvider
    {
        public event Action<string> TokenReceived;
        public event Action<PushMessage> MessageReceived;

        private bool subscribed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            if (Application.platform == RuntimePlatform.Android)
                PushMessagingProviders.Register(() => new FirebasePushMessagingProvider());
        }

        public async Task<bool> InitializeAsync()
        {
            var status = await FirebaseApp.CheckAndFixDependenciesAsync();
            if (status != DependencyStatus.Available)
            {
                Debug.LogWarning("[Push] Firebase isn't available on this device: " + status);
                return false;
            }

            try
            {
                if (FirebaseApp.DefaultInstance == null) return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Push] Firebase isn't configured (google-services.json missing from the build?): " + e.GetType().Name);
                return false;
            }

            if (!subscribed)
            {
                FirebaseMessaging.TokenReceived += OnTokenReceived;
                FirebaseMessaging.MessageReceived += OnMessageReceived;
                subscribed = true;
            }
            return true;
        }

        public Task<string> GetTokenAsync() => FirebaseMessaging.GetTokenAsync();

        public Task DeleteTokenAsync() => FirebaseMessaging.DeleteTokenAsync();

        private void OnTokenReceived(object sender, TokenReceivedEventArgs e)
        {
            if (!string.IsNullOrEmpty(e?.Token)) TokenReceived?.Invoke(e.Token);
        }

        private void OnMessageReceived(object sender, MessageReceivedEventArgs e)
        {
            var message = e?.Message;
            if (message == null) return;
            var data = new Dictionary<string, string>(StringComparer.Ordinal);
            if (message.Data != null)
                foreach (var pair in message.Data)
                    data[pair.Key] = pair.Value;
            MessageReceived?.Invoke(new PushMessage(data, message.NotificationOpened));
        }
    }
}
