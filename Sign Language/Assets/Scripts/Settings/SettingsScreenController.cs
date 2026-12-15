using System.Collections.Generic;
using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using SawtakBeidak.Profile;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.AppSettings
{
    public class SettingsScreenController : MonoBehaviour
    {
        [SerializeField] private Button backButton;

        [Header("Account summary")]
        [SerializeField] private AvatarView avatar;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private TMP_Text emailLabel;

        [Header("Account")]
        [SerializeField] private SettingsRowView editProfileRow;
        [SerializeField] private SettingsRowView privacyRow;
        [SerializeField] private ToggleSwitch privacySwitch;
        [SerializeField] private SettingsRowView logoutRow;

        [Header("Preferences")]
        [SerializeField] private SettingsRowView notificationsRow;
        [SerializeField] private ToggleSwitch soundSwitch;
        [SerializeField, Tooltip("Interface language: العربية / English (added by Idak Sawtak > Localization > Prepare Screens).")]
        private SettingsRowView languageRow;

        [Header("Accessibility (optional)")]
        [SerializeField, Tooltip("Tap to cycle Default / Large / Larger.")] private SettingsRowView textSizeRow;

        [Header("About")]
        [SerializeField] private SettingsRowView aboutRow;
        [SerializeField] private SettingsRowView versionRow;
        [SerializeField] private GameObject aboutPanel;
        [SerializeField] private Button aboutCloseButton;
        [SerializeField] private TMP_Text aboutVersionLabel;

        [Header("Log out confirmation")]
        [SerializeField] private GameObject logoutPanel;
        [SerializeField] private Button confirmLogoutButton;
        [SerializeField] private Button cancelLogoutButton;

        [SerializeField] private ToastView toast;

        private UserProfileRepository profiles;
        private string userId;
        private bool busy;
        private DeleteAccountSection deleteAccount;

        private void Awake()
        {
            backButton.onClick.AddListener(SettingsNavigation.GoBack);

            editProfileRow.Button.onClick.AddListener(() => ProfileNavigation.OpenOwnProfile(openEditor: true));
            privacySwitch.Toggle.onValueChanged.AddListener(OnPrivacyChanged);
            logoutRow.Button.onClick.AddListener(() => logoutPanel.SetActive(true));
            confirmLogoutButton.onClick.AddListener(LogOut);
            cancelLogoutButton.onClick.AddListener(() => logoutPanel.SetActive(false));

            notificationsRow.Button.onClick.AddListener(OpenNotificationPreferences);
            notificationsRow.SetSubtitle("Choose what you're notified about");
            if (textSizeRow != null)
            {
                textSizeRow.SetValue(AppPreferences.TextScaleNames[AppPreferences.TextScaleIndex]);
                textSizeRow.Button.onClick.AddListener(() =>
                {
                    int next = (AppPreferences.TextScaleIndex + 1) % AppPreferences.TextScales.Length;
                    AppPreferences.TextScaleIndex = next;
                    textSizeRow.SetValue(AppPreferences.TextScaleNames[next]);
                    Toast(Loc.T("Text size: {0}", Loc.T(AppPreferences.TextScaleNames[next])), ToastView.Kind.Info);
                });
            }

            soundSwitch.SetIsOnWithoutNotify(AppPreferences.SoundEffectsEnabled);
            soundSwitch.Toggle.onValueChanged.AddListener(on =>
            {
                AppPreferences.SoundEffectsEnabled = on;
                Toast(on ? "Sound effects on." : "Sound effects off.", ToastView.Kind.Info);
            });

            if (languageRow != null)
            {
                languageRow.SetValue(Loc.NativeName(Loc.Current));
                languageRow.Button.onClick.AddListener(ToggleLanguage);
            }

            versionRow.SetValue(Application.version);
            if (aboutVersionLabel != null) LocalizedText.Set(aboutVersionLabel, "Version {0}", Application.version);
            aboutRow.Button.onClick.AddListener(() => aboutPanel.SetActive(true));
            aboutCloseButton.onClick.AddListener(() => aboutPanel.SetActive(false));

            aboutPanel.SetActive(false);
            logoutPanel.SetActive(false);
            deleteAccount = GetComponent<DeleteAccountSection>();
            if (deleteAccount == null)
                Debug.LogError("[Settings] The Delete Account section isn't in Settings.unity. Run Idak Sawtak > Build Editable Screens.");
            else if (!deleteAccount.Wire()) deleteAccount = null;
            SetSignedIn(false, "…", "");
        }

        private async void Start()
        {
            var client = SupabaseClient.Shared;
            var auth = AuthServices.Current;
            if (client == null || auth == null)
            {
                SetSignedIn(false, "Not signed in", "Accounts aren't connected yet.");
                return;
            }

            if (!auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;

            var session = client.Auth.CurrentSession;
            if (session == null)
            {
                SetSignedIn(false, "Not signed in", "Log in to manage your account.");
                return;
            }

            userId = session.userId;
            SetSignedIn(true, "…", session.email);

            profiles = new UserProfileRepository(client.Database, client.Settings.ProfilesTable);
            var profile = await profiles.GetAsync(userId);
            if (this == null) return;
            if (!profile.Success || profile.Value == null)
            {
                LocalizedText.Set(nameLabel, "Learner");
                privacyRow.SetAvailable(false);
                if (!profile.Success) Debug.LogWarning($"[Settings] Couldn't load profile: {profile.Error}");
                return;
            }

            var row = profile.Value;
            LocalizedText.Set(nameLabel, string.IsNullOrWhiteSpace(row.display_name) ? "Learner" : row.display_name);
            privacySwitch.SetIsOnWithoutNotify(!row.is_public);
            UpdatePrivacySubtitle(row.is_public);

            if (!string.IsNullOrEmpty(row.avatar_path))
            {
                var avatarService = new AvatarService(client.Storage, client.Settings.AvatarsBucket);
                var sprite = await avatarService.LoadAsync(row.avatar_path);
                if (this != null && sprite.Success) avatar.SetSprite(sprite.Value);
            }
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;
            if (deleteAccount != null && deleteAccount.HandleBack()) return;
            if (aboutPanel.activeSelf) aboutPanel.SetActive(false);
            else if (logoutPanel.activeSelf) logoutPanel.SetActive(false);
            else SettingsNavigation.GoBack();
        }

        private void OpenNotificationPreferences()
        {
            if (!Application.CanStreamedLevelBeLoaded(SceneNames.NotificationSettings))
            {
                Toast("Notification settings aren't available in this build yet.", ToastView.Kind.Info);
                return;
            }
            Notifications.NotificationSettingsScreenController.Open();
        }

        private void SetSignedIn(bool signedIn, string name, string email)
        {
            LocalizedText.Set(nameLabel, name);
            LocalizedText.Set(emailLabel, email);
            editProfileRow.SetAvailable(signedIn);
            privacyRow.SetAvailable(signedIn);
            logoutRow.SetAvailable(signedIn);
            if (deleteAccount != null) deleteAccount.SetAvailable(signedIn);
            if (!signedIn) avatar.SetSprite(null);
        }

        private async void OnPrivacyChanged(bool isPrivate)
        {
            bool isPublic = !isPrivate;
            if (profiles == null || busy) return;
            busy = true;
            privacySwitch.Toggle.interactable = false;

            var result = await profiles.UpdateAsync(userId, new[] { new KeyValuePair<string, object>("is_public", isPublic) });
            if (this == null) return;
            busy = false;
            privacySwitch.Toggle.interactable = true;

            if (result.Success)
            {
                UpdatePrivacySubtitle(isPublic);
                Toast(isPublic ? "Your account is now public." : "Your account is now private.", ToastView.Kind.Success);
            }
            else
            {
                privacySwitch.SetIsOnWithoutNotify(!isPrivate);
                Toast(result.Error.Kind == SupabaseErrorKind.Network
                    ? "Can't reach the server. Check your connection."
                    : "Couldn't update privacy. Please try again.", ToastView.Kind.Error);
                Debug.LogWarning($"[Settings] Privacy update failed: {result.Error}");
            }
        }

        private void UpdatePrivacySubtitle(bool isPublic) =>
            privacyRow.SetSubtitle(isPublic ? "Private account off: everyone can see your profile" : "Private account on: only friends see your bio and lists");

        private async void LogOut()
        {
            if (busy) return;
            busy = true;
            confirmLogoutButton.interactable = false;
            if (AuthServices.Current != null) await AuthServices.Current.SignOutAsync();
            AvatarService.ClearCache();
            if (this == null) return;
            SceneTransition.LoadScene(SceneNames.Welcome);
        }

        private void ToggleLanguage()
        {
            var next = Loc.IsArabic ? AppLanguage.English : AppLanguage.Arabic;
            Loc.Set(next);
            var auth = SupabaseClient.Shared?.Auth;
            if (auth != null && auth.CurrentSession != null) _ = auth.UpdatePreferredLanguageAsync(Loc.IsArabic ? "ar" : "en");
            languageRow.SetValue(Loc.NativeName(next));
            Toast(Loc.T("Language: {0}", Loc.NativeName(next)), ToastView.Kind.Info);
        }

        private void Toast(string message, ToastView.Kind kind)
        {
            if (toast != null) toast.Show(message, kind);
            else Debug.Log("[Settings] " + message);
        }
    }
}
