using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Profile;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class CommunitySettingsPanel : MonoBehaviour
    {
        [SerializeField] private Button closeButton;
        [SerializeField] private FormField usernameField;
        [SerializeField] private TMP_Text usernameStatus;
        [SerializeField, Tooltip("Private Account switch. ON = private (profiles.is_public = false), OFF = public. The stored value is never inverted.")]
        private ToggleSwitch publicSwitch;
        [SerializeField, Tooltip("Show Followers and Following Lists (profiles.show_follow_lists). Added by Apply App Update.")]
        private ToggleSwitch followListsSwitch;
        [SerializeField, Tooltip("Searchable profile (profiles.searchable): part of the username finds you in search.")]
        private ToggleSwitch searchableSwitch;
        [SerializeField] private ToggleSwitch suggestionsSwitch;
        [SerializeField] private ToggleSwitch messagesSwitch;
        [SerializeField] private RectTransform blockedRoot;
        [SerializeField] private TMP_Text blockedEmptyLabel;
        [SerializeField] private Button saveButton;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private GameObject loadingIndicator;
        [SerializeField] private Color okColor = new Color32(0x7E, 0xE2, 0xA8, 0xFF);
        [SerializeField] private Color errorColor = new Color32(0xFF, 0x7A, 0x8A, 0xFF);
        [SerializeField] private Color infoColor = new Color32(0xD7, 0xCC, 0xF0, 0xFF);

        public bool IsOpen => gameObject.activeSelf;
        public event Action<ProfileRow> Saved;
        public event Action<UserCardView> UnblockRequested;

        private UserProfileRepository profiles;
        private CommunityRepository repository;
        private string userId;
        private ProfileRow row;
        private Coroutine checkRoutine;
        private int checkVersion;
        private UserCardView cardPrefab;

        private void Awake()
        {
            closeButton.onClick.AddListener(Close);
            saveButton.onClick.AddListener(() => _ = SaveAsync());
            usernameField.Input.onValidateInput = (text, index, c) => char.IsLetterOrDigit(c) || c == '_' ? c : '\0';
            usernameField.Input.onValueChanged.AddListener(_ => QueueUsernameCheck());
        }

        public void Initialize(UserProfileRepository profileRepository, CommunityRepository communityRepository, string myUserId, UserCardView userCardPrefab)
        {
            profiles = profileRepository;
            repository = communityRepository;
            userId = myUserId;
            cardPrefab = userCardPrefab;
        }

        public void Show(IReadOnlyList<CommunityUser> blocked, bool focusUsername = false)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            SetStatus(string.Empty, infoColor);
            usernameStatus.text = string.Empty;
            usernameField.ClearError();
            ShowBlocked(blocked);
            _ = LoadAsync(focusUsername);
        }

        public void Close()
        {
            checkVersion++;
            gameObject.SetActive(false);
        }

        public void ShowBlocked(IReadOnlyList<CommunityUser> blocked)
        {
            for (int i = blockedRoot.childCount - 1; i >= 0; i--) Destroy(blockedRoot.GetChild(i).gameObject);
            int count = blocked?.Count ?? 0;
            blockedEmptyLabel.gameObject.SetActive(count == 0);
            if (count == 0 || cardPrefab == null) return;
            foreach (var user in blocked)
            {
                var card = Instantiate(cardPrefab, blockedRoot);
                card.name = "BlockedUser";
                card.Bind(user, "Blocked · they can't find or message you");
                card.PrimaryClicked += c => UnblockRequested?.Invoke(c);
                Theming.ThemeManager.ApplyTo(card.gameObject);
            }
        }

        private async Task LoadAsync(bool focusUsername)
        {
            SetBusy(true);
            var result = await profiles.GetAsync(userId);
            if (this == null || !gameObject.activeSelf) return;
            SetBusy(false);
            if (!result.Success || result.Value == null)
            {
                SetStatus(result.Success ? "Profile not found." : CommunityText.Error(result.Error), errorColor);
                return;
            }

            row = result.Value;
            usernameField.Input.SetTextWithoutNotify(row.username ?? string.Empty);
            publicSwitch.SetIsOnWithoutNotify(!row.is_public);
            if (followListsSwitch != null)
            {
                followListsSwitch.SetIsOnWithoutNotify(row.show_follow_lists);
                followListsSwitch.Toggle.interactable = row.HasShowFollowLists;
            }
            if (searchableSwitch != null)
            {
                searchableSwitch.SetIsOnWithoutNotify(row.HasSearchable ? row.searchable : row.is_public);
                searchableSwitch.Toggle.interactable = row.HasSearchable;
            }
            suggestionsSwitch.SetIsOnWithoutNotify(row.show_in_suggestions);
            messagesSwitch.SetIsOnWithoutNotify(row.allow_messages_from != "nobody");
            if (string.IsNullOrEmpty(row.username))
                usernameStatus.text = "Pick a username so friends can find you.";
            if (focusUsername) usernameField.Focus();
        }

        private void QueueUsernameCheck()
        {
            usernameField.ClearError();
            if (checkRoutine != null) StopCoroutine(checkRoutine);
            checkRoutine = StartCoroutine(CheckSoon(++checkVersion));
        }

        private IEnumerator CheckSoon(int version)
        {
            yield return new WaitForSecondsRealtime(0.45f);
            string name = ProfileValidator.NormalizeUsername(usernameField.Value);
            if (name == null)
            {
                usernameStatus.text = string.Empty;
                yield break;
            }
            string local = ProfileValidator.ValidateUsername(name);
            if (local != null)
            {
                usernameStatus.color = errorColor;
                usernameStatus.text = local;
                yield break;
            }
            usernameStatus.color = infoColor;
            usernameStatus.text = "Checking…";
            var task = repository.CheckUsernameAsync(name);
            while (!task.IsCompleted) yield return null;
            if (version != checkVersion) yield break;
            var result = task.Result;
            if (!result.Success)
            {
                usernameStatus.text = string.Empty;
                yield break;
            }
            bool ok = result.Value == "available" || result.Value == "yours";
            usernameStatus.color = ok ? okColor : errorColor;
            usernameStatus.text = CommunityText.UsernameStatus(result.Value);
        }

        private async Task SaveAsync()
        {
            if (row == null) return;
            string username = ProfileValidator.NormalizeUsername(usernameField.Value);
            if (!usernameField.Apply(ProfileValidator.ValidateUsername(username))) return;
            if (username == null && !string.IsNullOrEmpty(row.username))
            {
                usernameField.SetError("Your username can be changed but not removed.");
                return;
            }

            var changes = new List<KeyValuePair<string, object>>
            {
                new KeyValuePair<string, object>("is_public", !publicSwitch.IsOn),
                new KeyValuePair<string, object>("show_in_suggestions", suggestionsSwitch.IsOn),
                new KeyValuePair<string, object>("allow_messages_from", messagesSwitch.IsOn ? "friends" : "nobody"),
            };
            if (searchableSwitch != null && row.HasSearchable) changes.Add(new KeyValuePair<string, object>("searchable", searchableSwitch.IsOn));
            if (followListsSwitch != null && row.HasShowFollowLists) changes.Add(new KeyValuePair<string, object>("show_follow_lists", followListsSwitch.IsOn));
            if (username != row.username) changes.Add(new KeyValuePair<string, object>("username", username));

            SetBusy(true);
            SetStatus("Saving…", infoColor);
            var result = await profiles.UpdateAsync(userId, changes);
            if (this == null) return;
            SetBusy(false);

            if (result.Success)
            {
                row = result.Value;
                SetStatus(row.show_in_suggestions && !row.is_public
                    ? "Saved. You'll appear in suggestions only while your account is public." : "Saved.", okColor);
                Saved?.Invoke(row);
                return;
            }

            var error = result.Error;
            if (error.Kind == SupabaseErrorKind.Conflict)
                usernameField.SetError("That username is already taken (usernames ignore upper/lower case).");
            else if ((error.Message ?? string.Empty).Contains("username_reserved"))
                usernameField.SetError("That username is reserved. Try another one.");
            SetStatus(error.Kind == SupabaseErrorKind.Conflict || (error.Message ?? "").Contains("username_reserved")
                ? "Please choose another username." : CommunityText.Error(error), errorColor);
        }

        private void SetBusy(bool busy)
        {
            if (loadingIndicator != null) loadingIndicator.SetActive(busy);
            saveButton.interactable = !busy;
            usernameField.SetInteractable(!busy);
        }

        private void SetStatus(string text, Color color)
        {
            statusLabel.text = text;
            statusLabel.color = color;
        }
    }
}
