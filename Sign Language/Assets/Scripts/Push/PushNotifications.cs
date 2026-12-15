using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Localization;
using SawtakBeidak.Notifications;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Push
{
    public sealed class PushNotifications : MonoBehaviour
    {
        private const string InstallationKey = "sawt.push.installation";
        private const string FingerprintKey = "sawt.push.fingerprint";
        private const string RegisteredAtKey = "sawt.push.registered_at";
        private const string PermissionAskedKey = "sawt.push.permission_asked";
        private const string TokenResetPendingKey = "sawt.push.token_reset_pending";
        private const float PendingRouteLifetimeSeconds = 600f;
        private const double TokenResetTimeoutSeconds = 15;

        private static PushNotifications instance;

        public static PushNotifications Current => instance;

        public bool IsReady { get; private set; }

        private readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();
        private IPushMessagingProvider provider;
        private SupabaseAuth auth;
        private string token;
        private bool registering;
        private bool registerAgain;
        private bool forceAgain;
        private TaskCompletionSource<bool> registration;
        private bool tokenRequested;
        private bool resettingToken;
        private bool signingOut;
        private int tokenGeneration;
        private int failures;
        private int tokenFailures;
        private int resetFailures;
        private float retryAt = -1f;
        private bool askingPermission;
        private PushRoute pendingRoute;
        private float pendingSince;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (instance != null || !PushMessagingProviders.IsAvailable) return;
            var created = PushMessagingProviders.Create();
            if (created == null) return;
            var go = new GameObject("[PushNotifications]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<PushNotifications>();
            instance.provider = created;
        }

        private static string InstallationId
        {
            get
            {
                string id = PlayerPrefs.GetString(InstallationKey, "");
                if (PushRegistrationState.IsValidInstallationId(id)) return id;
                id = PushRegistrationState.NewInstallationId();
                PlayerPrefs.SetString(InstallationKey, id);
                PlayerPrefs.Save();
                return id;
            }
        }

        private async void Start()
        {
            AndroidNotificationSupport.EnsureChannels();
            provider.TokenReceived += t => mainThread.Enqueue(() => OnToken(t));
            provider.MessageReceived += m => mainThread.Enqueue(() => OnMessage(m));
            Loc.Changed += OnLanguageChanged;
            AttachAuth();

            bool ready;
            try { ready = await provider.InitializeAsync(); }
            catch (Exception e)
            {
                Debug.LogWarning("[Push] Firebase couldn't start: " + e.GetType().Name);
                ready = false;
            }
            if (this == null || !ready) return;
            IsReady = true;
            _ = ResetStaleTokenIfPendingAsync();
            RequestTokenIfNeeded();
        }

        private void AttachAuth()
        {
            var client = SupabaseClient.Shared;
            if (client == null || auth == client.Auth) return;
            auth = client.Auth;
            auth.SessionChanged += OnSessionChanged;
            auth.BeforeSignOut += OnBeforeSignOutAsync;
        }

        private void Update()
        {
            while (mainThread.TryDequeue(out var action))
            {
                try { action(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            if (auth == null) AttachAuth();
            if (retryAt > 0f && Time.realtimeSinceStartup >= retryAt)
            {
                retryAt = -1f;
                _ = ResetStaleTokenIfPendingAsync();
                RequestTokenIfNeeded();
                _ = RegisterAsync(false);
            }
            TryAskPermission();
            TryOpenPendingRoute();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused || !IsReady) return;
            _ = ResetStaleTokenIfPendingAsync();
            RequestTokenIfNeeded();
            _ = RegisterAsync(false);
        }

        public void RegisterNow() => _ = RegisterAsync(true);

        private void ScheduleRetry(int attempt)
        {
            float at = Time.realtimeSinceStartup + (float)PushRegistrationState.RetryDelay(attempt).TotalSeconds;
            if (retryAt < 0f || at < retryAt) retryAt = at;
        }

        private static bool TokenResetPending => PlayerPrefs.GetInt(TokenResetPendingKey, 0) == 1;

        private static void ClearTokenResetPending()
        {
            if (!TokenResetPending) return;
            PlayerPrefs.DeleteKey(TokenResetPendingKey);
            PlayerPrefs.Save();
        }

        private void RequestTokenIfNeeded()
        {
            if (!IsReady || tokenRequested || resettingToken || signingOut || !string.IsNullOrEmpty(token)) return;
            if (SupabaseClient.Shared?.Auth.CurrentSession == null) return;
            tokenRequested = true;
            _ = FetchTokenAsync();
        }

        private async Task FetchTokenAsync()
        {
            int generation = tokenGeneration;
            bool received = false;
            try
            {
                string fetched = await provider.GetTokenAsync();
                if (this == null || generation != tokenGeneration) return;
                received = !string.IsNullOrEmpty(fetched);
                if (received) OnToken(fetched);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Push] No FCM token yet: " + e.GetType().Name);
            }
            finally
            {
                tokenRequested = false;
                if (this != null)
                {
                    if (generation != tokenGeneration) RequestTokenIfNeeded();
                    else if (!received && string.IsNullOrEmpty(token)) ScheduleRetry(++tokenFailures);
                }
            }
        }

        private void OnToken(string newToken)
        {
            if (string.IsNullOrEmpty(newToken) || newToken == token || resettingToken || signingOut) return;
            token = newToken;
            tokenFailures = 0;
            _ = RegisterAsync(false);
        }

        private async Task<bool> ResetTokenAsync()
        {
            tokenGeneration++;
            token = null;
            resettingToken = true;
            Task delete;
            try { delete = provider.DeleteTokenAsync(); }
            catch (Exception e)
            {
                resettingToken = false;
                Debug.LogWarning("[Push] Couldn't reset the FCM token: " + e.GetType().Name);
                return false;
            }

            bool finished = await Task.WhenAny(delete, Task.Delay(TimeSpan.FromSeconds(TokenResetTimeoutSeconds))) == delete;
            resettingToken = false;
            if (this == null) return false;
            if (!finished)
            {
                Debug.LogWarning("[Push] The FCM token reset is taking long; it will finish in the background.");
                _ = FinishLateTokenResetAsync(delete);
                RequestTokenIfNeeded();
                return false;
            }
            if (delete.IsFaulted || delete.IsCanceled)
            {
                Debug.LogWarning("[Push] Couldn't reset the FCM token: " + (delete.Exception?.InnerException?.GetType().Name ?? "canceled"));
                RequestTokenIfNeeded();
                return false;
            }
            tokenGeneration++;
            token = null;
            ClearTokenResetPending();
            resetFailures = 0;
            RequestTokenIfNeeded();
            return true;
        }

        private async Task FinishLateTokenResetAsync(Task delete)
        {
            try { await delete; }
            catch (Exception e)
            {
                Debug.LogWarning("[Push] Couldn't reset the FCM token: " + e.GetType().Name);
                return;
            }
            if (this == null) return;
            tokenGeneration++;
            token = null;
            ClearTokenResetPending();
            resetFailures = 0;
            RequestTokenIfNeeded();
        }

        private async Task ResetStaleTokenIfPendingAsync()
        {
            if (!IsReady || resettingToken || signingOut || !TokenResetPending) return;
            if (SupabaseClient.Shared?.Auth.CurrentSession != null) return;
            bool reset = await ResetTokenAsync();
            if (this != null && !reset && TokenResetPending) ScheduleRetry(++resetFailures);
        }

        private void OnSessionChanged(SupabaseSession session)
        {
            if (session == null)
            {
                mainThread.Enqueue(() => signingOut = false);
                return;
            }
            mainThread.Enqueue(() =>
            {
                signingOut = false;
                RequestTokenIfNeeded();
                _ = RegisterAsync(false);
            });
        }

        private void OnLanguageChanged()
        {
            AndroidNotificationSupport.EnsureChannels();
            _ = RegisterAsync(false);
        }

        private async Task RegisterAsync(bool force)
        {
            if (!IsReady || signingOut || string.IsNullOrEmpty(token)) return;
            if (registering)
            {
                registerAgain = true;
                forceAgain |= force;
                return;
            }
            var client = SupabaseClient.Shared;
            var session = client?.Auth.CurrentSession;
            if (session == null) return;

            string locale = Loc.IsArabic ? "ar" : "en";
            string fingerprint = PushRegistrationState.Fingerprint(session.userId, token, locale, Application.version);
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long.TryParse(PlayerPrefs.GetString(RegisteredAtKey, "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long registeredAt);
            if (!force && !PushRegistrationState.NeedsRegistration(PlayerPrefs.GetString(FingerprintKey, ""), registeredAt, fingerprint, now)) return;

            registering = true;
            var done = new TaskCompletionSource<bool>();
            registration = done;
            try
            {
                var result = await PushDeviceRepository.RegisterAsync(client, InstallationId, token, locale, Application.version);
                if (this == null) return;
                if (signingOut || client.Auth.CurrentSession?.userId != session.userId) return;
                if (result.Success)
                {
                    failures = 0;
                    PlayerPrefs.SetString(FingerprintKey, fingerprint);
                    PlayerPrefs.SetString(RegisteredAtKey, now.ToString(CultureInfo.InvariantCulture));
                    PlayerPrefs.Save();
                    ClearTokenResetPending();
                    Debug.Log("[Push] This phone is registered for notifications.");
                    return;
                }
                var kind = result.Error?.Kind ?? SupabaseErrorKind.Unknown;
                if (kind == SupabaseErrorKind.NotSignedIn || kind == SupabaseErrorKind.SessionExpired || kind == SupabaseErrorKind.InvalidInput)
                {
                    Debug.LogWarning("[Push] Registration refused: " + kind);
                    return;
                }
                ScheduleRetry(++failures);
                Debug.LogWarning($"[Push] Registration failed ({kind}); retrying later.");
            }
            catch (Exception e)
            {
                ScheduleRetry(++failures);
                Debug.LogWarning("[Push] Registration failed: " + e.GetType().Name);
            }
            finally
            {
                registering = false;
                done.TrySetResult(true);
                if (registerAgain && this != null)
                {
                    bool again = forceAgain;
                    registerAgain = false;
                    forceAgain = false;
                    _ = RegisterAsync(again);
                }
            }
        }

        private async Task OnBeforeSignOutAsync(string accessToken)
        {
            signingOut = true;
            PlayerPrefs.DeleteKey(FingerprintKey);
            PlayerPrefs.DeleteKey(RegisteredAtKey);
            PlayerPrefs.Save();
            pendingRoute = null;
            retryAt = -1f;
            failures = 0;
            tokenFailures = 0;
            resetFailures = 0;
            registerAgain = false;
            forceAgain = false;
            var client = SupabaseClient.Shared;
            if (client == null || !PlayerPrefs.HasKey(InstallationKey)) return;

            PlayerPrefs.SetInt(TokenResetPendingKey, 1);
            PlayerPrefs.Save();

            var inFlight = registering ? registration?.Task : null;
            if (inFlight != null)
            {
                try { await inFlight; }
                catch (Exception) { }
            }

            var unregister = PushDeviceRepository.UnregisterAsync(client, InstallationId, accessToken);
            var reset = IsReady && !resettingToken ? ResetTokenAsync() : null;
            try
            {
                if (!await unregister) Debug.LogWarning("[Push] Couldn't unregister this phone from the server.");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Push] Couldn't unregister this phone from the server: " + e.GetType().Name);
            }
            if (reset == null) return;
            bool resetOk = await reset;
            if (this != null && !resetOk && TokenResetPending) ScheduleRetry(++resetFailures);
        }

        private void OnMessage(PushMessage message)
        {
            if (message == null) return;
            if (!message.Opened)
            {
                NotificationCenter.Current?.QueueRefresh(true);
                return;
            }
            if (!PushRoute.TryParse(message.Data, out var route))
            {
                Debug.LogWarning("[Push] Ignored a notification tap with missing or invalid data.");
                return;
            }
            pendingRoute = route;
            pendingSince = Time.realtimeSinceStartup;
        }

        private void TryOpenPendingRoute()
        {
            if (pendingRoute == null) return;
            if (Time.realtimeSinceStartup - pendingSince > PendingRouteLifetimeSeconds)
            {
                pendingRoute = null;
                return;
            }
            var session = SupabaseClient.Shared?.Auth.CurrentSession;
            if (session == null || SceneTransition.IsLoading || !SceneTransition.IsTab(SceneTransition.CurrentScene)) return;

            var route = pendingRoute;
            pendingRoute = null;
            if (!route.BelongsTo(session.userId))
            {
                Debug.LogWarning("[Push] Ignored a notification meant for another account on this phone.");
                return;
            }

            var item = new NotificationItem
            {
                id = route.NotificationId,
                type = route.Type,
                data = new NotificationData
                {
                    screen = route.Screen,
                    tab = route.Tab,
                    conversation_id = route.ConversationId,
                    user_id = route.UserId,
                    week = route.Week,
                },
            };
            _ = MarkReadAsync(route.NotificationId);
            if (route.Screen != null) NotificationRouter.Open(item);
        }

        private static async Task MarkReadAsync(string notificationId)
        {
            var repository = NotificationRepository.CreateDefault();
            if (repository == null) return;
            try
            {
                var result = await repository.MarkReadAsync(new[] { notificationId });
                if (result.Success) NotificationCenter.Current?.ApplyServerUnread(result.Value.unread);
                else NotificationCenter.Current?.QueueRefresh(true);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Push] Couldn't mark the opened notification as read: " + e.GetType().Name);
            }
        }

        private void TryAskPermission()
        {
            if (!IsReady || askingPermission || !AndroidNotificationSupport.NeedsRuntimePermission) return;
            if (PlayerPrefs.GetInt(PermissionAskedKey, 0) == 1) return;
            if (SupabaseClient.Shared?.Auth.CurrentSession == null) return;
            if (SceneTransition.IsLoading || !SceneTransition.IsTab(SceneTransition.CurrentScene)) return;

            askingPermission = true;
            PlayerPrefs.SetInt(PermissionAskedKey, 1);
            PlayerPrefs.Save();
            AndroidNotificationSupport.RequestPermission(granted => mainThread.Enqueue(() =>
            {
                askingPermission = false;
                Debug.Log(granted ? "[Push] Notifications allowed." : "[Push] Notifications not allowed by the user.");
            }));
        }

        public void RequestPermission(Action<bool> done)
        {
            AndroidNotificationSupport.RequestPermission(granted => mainThread.Enqueue(() => done?.Invoke(granted)));
        }

        private void OnDestroy()
        {
            Loc.Changed -= OnLanguageChanged;
            if (auth != null)
            {
                auth.SessionChanged -= OnSessionChanged;
                auth.BeforeSignOut -= OnBeforeSignOutAsync;
            }
            if (instance == this) instance = null;
        }
    }
}
