using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SawtakBeidak.Notifications
{
    public class NotificationSettingsScreenController : MonoBehaviour
    {
        [SerializeField] private Button backButton;
        [SerializeField] private ToggleSwitch enabledSwitch;
        [SerializeField] private ToggleSwitch pushSwitch;
        [SerializeField] private ToggleSwitch achievementsSwitch;
        [SerializeField] private ToggleSwitch friendsSwitch;
        [SerializeField] private ToggleSwitch messagesSwitch;
        [SerializeField] private ToggleSwitch reactionsSwitch;
        [SerializeField] private ToggleSwitch leaderboardSwitch;
        [SerializeField] private ToggleSwitch remindersSwitch;
        [SerializeField] private GameObject loadingState;
        [SerializeField] private ToastView toast;

        private NotificationRepository repository;
        private bool loaded;

        public static void Open()
        {
            if (SceneTransition.IsLoading) return;
            if (Application.CanStreamedLevelBeLoaded(SceneNames.NotificationSettings)) SceneTransition.Push(SceneNames.NotificationSettings);
            else Debug.LogWarning("[Notifications] NotificationSettings.unity isn't in Build Settings. Run Idak Sawtak > Fixes > Apply App Fixes.");
        }

        private void Awake()
        {
            backButton.onClick.AddListener(GoBack);
            Hook(enabledSwitch, "enabled");
            Hook(pushSwitch, "push");
            Hook(achievementsSwitch, "achievements");
            Hook(friendsSwitch, "friends");
            Hook(messagesSwitch, "messages");
            Hook(reactionsSwitch, "reactions");
            Hook(leaderboardSwitch, "leaderboard");
            Hook(remindersSwitch, "reminders");
        }

        private async void Start()
        {
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;
            repository = NotificationRepository.CreateDefault();
            if (repository == null || SupabaseClient.Shared?.Auth.CurrentSession == null)
            {
                SetSwitchesInteractable(false);
                Toast("Please log in to change notification settings.", ToastView.Kind.Info);
                return;
            }
            await LoadAsync();
        }

        private async Task LoadAsync()
        {
            if (loadingState != null) loadingState.SetActive(true);
            SetSwitchesInteractable(false);
            var result = await repository.GetPreferencesAsync();
            if (this == null) return;
            if (loadingState != null) loadingState.SetActive(false);
            SetSwitchesInteractable(true);
            if (!result.Success)
            {
                Toast("Couldn't load your notification settings. Check your connection.", ToastView.Kind.Error);
                return;
            }
            loaded = true;
            var p = result.Value;
            Set(enabledSwitch, p.enabled);
            Set(pushSwitch, p.push);
            Set(achievementsSwitch, p.achievements);
            Set(friendsSwitch, p.friends);
            Set(messagesSwitch, p.messages);
            Set(reactionsSwitch, p.reactions);
            Set(leaderboardSwitch, p.leaderboard);
            Set(remindersSwitch, p.reminders);
            UpdateCategoryAvailability(p.enabled);
            if (p.enabled && p.push && pushSwitch != null && !Push.AndroidNotificationSupport.PermissionGranted)
                Toast("Phone notifications are blocked in Android settings.", ToastView.Kind.Info);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame || SceneTransition.BackHandledThisFrame) return;
            SceneTransition.MarkBackHandled();
            GoBack();
        }

        private void GoBack()
        {
            if (SceneTransition.IsLoading) return;
            if (SceneTransition.CanPop) SceneTransition.Pop();
            else SceneTransition.LoadScene(SceneNames.Settings);
        }

        private void Hook(ToggleSwitch toggle, string key)
        {
            if (toggle == null) return;
            toggle.Toggle.onValueChanged.AddListener(value => _ = SaveAsync(toggle, key, value));
        }

        private async Task SaveAsync(ToggleSwitch toggle, string key, bool value)
        {
            if (repository == null || !loaded) return;
            toggle.Toggle.interactable = false;
            var result = await repository.SetPreferenceAsync(key, value);
            if (this == null) return;
            toggle.Toggle.interactable = true;
            if (!result.Success)
            {
                toggle.SetIsOnWithoutNotify(!value);
                Toast("Couldn't save. Check your connection and try again.", ToastView.Kind.Error);
                return;
            }
            if (key == "enabled") UpdateCategoryAvailability(value);
            if (key == "push" && value) EnsurePhonePermission();
        }

        private void EnsurePhonePermission()
        {
            Push.PushNotifications.Current?.RegisterNow();
            if (Push.AndroidNotificationSupport.PermissionGranted) return;
            var push = Push.PushNotifications.Current;
            if (push == null || !Push.AndroidNotificationSupport.NeedsRuntimePermission)
            {
                Push.AndroidNotificationSupport.OpenSettings();
                return;
            }
            push.RequestPermission(granted =>
            {
                if (this == null || granted) return;
                Toast("Allow notifications for Idak Sawtak in Android settings.", ToastView.Kind.Info);
                Push.AndroidNotificationSupport.OpenSettings();
            });
        }

        private void UpdateCategoryAvailability(bool enabled)
        {
            foreach (var toggle in new[] { pushSwitch, achievementsSwitch, friendsSwitch, messagesSwitch, reactionsSwitch, leaderboardSwitch, remindersSwitch })
                if (toggle != null)
                {
                    toggle.Toggle.interactable = enabled;
                    var group = toggle.GetComponentInParent<CanvasGroup>();
                    if (group != null) group.alpha = enabled ? 1f : 0.5f;
                }
        }

        private void SetSwitchesInteractable(bool value)
        {
            foreach (var toggle in new[] { enabledSwitch, pushSwitch, achievementsSwitch, friendsSwitch, messagesSwitch, reactionsSwitch, leaderboardSwitch, remindersSwitch })
                if (toggle != null) toggle.Toggle.interactable = value;
        }

        private static void Set(ToggleSwitch toggle, bool value)
        {
            if (toggle != null) toggle.SetIsOnWithoutNotify(value);
        }

        private void Toast(string text, ToastView.Kind kind)
        {
            if (toast != null) toast.Show(text, kind);
        }
    }
}
