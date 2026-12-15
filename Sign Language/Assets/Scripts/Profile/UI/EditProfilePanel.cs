using System;
using SawtakBeidak.Auth;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    public class EditProfilePanel : MonoBehaviour, Theming.IThemeable
    {
        [Header("Fields")]
        [SerializeField] private FormField displayNameField;
        [SerializeField] private FormField usernameField;
        [SerializeField] private FormField bioField;
        [SerializeField] private TMP_Text bioCounter;
        [SerializeField] private ChipToggleView ageTeenChip;
        [SerializeField] private ChipToggleView ageAdultChip;
        [SerializeField] private ToggleSwitch publicSwitch;
        [SerializeField] private AvatarView avatarPreview;

        [Header("Buttons")]
        [SerializeField] private Button changeAvatarButton;
        [SerializeField] private Button saveButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button closeButton;

        [Header("Messages")]
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Color errorColor = new Color32(0xFF, 0x7A, 0x8A, 0xFF);
        [SerializeField] private Color infoColor = new Color32(0xC9, 0xB2, 0xFF, 0xFF);

        public event Action<ProfileEdit> SaveRequested;
        public event Action ChangeAvatarRequested;

        public bool IsOpen => gameObject.activeSelf;

        private void Awake()
        {
            saveButton.onClick.AddListener(Submit);
            cancelButton.onClick.AddListener(Close);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            changeAvatarButton.onClick.AddListener(() => ChangeAvatarRequested?.Invoke());
            bioField.Input.onValueChanged.AddListener(_ => UpdateBioCounter());
            usernameField.Input.onValidateInput = (text, index, c) => char.IsWhiteSpace(c) ? '\0' : c;
        }

        public void Open(ProfileRow row, Sprite avatar)
        {
            gameObject.SetActive(true);
            displayNameField.Input.SetTextWithoutNotify(row.display_name ?? string.Empty);
            usernameField.Input.SetTextWithoutNotify(row.username ?? string.Empty);
            bioField.Input.SetTextWithoutNotify(row.bio ?? string.Empty);
            ageTeenChip.SetIsOnWithoutNotify(row.age_group == ProfileValidator.AgeGroupTeen);
            ageAdultChip.SetIsOnWithoutNotify(row.age_group == ProfileValidator.AgeGroupAdult);
            if (publicSwitch != null && publicSwitch.transform.parent != null) publicSwitch.transform.parent.gameObject.SetActive(false);
            avatarPreview.SetSprite(avatar);

            displayNameField.ClearError();
            usernameField.ClearError();
            bioField.ClearError();
            SetStatus(null, infoColor);
            SetBusy(false);
            UpdateBioCounter();
        }

        public void SetAvatar(Sprite sprite) => avatarPreview.SetSprite(sprite);

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            errorColor = palette.Get(Theming.ThemeRole.Error);
            infoColor = palette.Get(Theming.ThemeRole.Accent);
            if (bioField != null) UpdateBioCounter();
        }

        public void Close() => gameObject.SetActive(false);

        public void SetBusy(bool busy)
        {
            displayNameField.SetInteractable(!busy);
            usernameField.SetInteractable(!busy);
            bioField.SetInteractable(!busy);
            ageTeenChip.Toggle.interactable = !busy;
            ageAdultChip.Toggle.interactable = !busy;
            if (publicSwitch != null) publicSwitch.Toggle.interactable = !busy;
            saveButton.interactable = !busy;
            cancelButton.interactable = !busy;
            changeAvatarButton.interactable = !busy;
            if (closeButton != null) closeButton.interactable = !busy;
            if (busy) SetStatus("Saving…", infoColor);
        }

        public void ShowError(string message) => SetStatus(message, errorColor);

        public void ShowUsernameError(string message)
        {
            usernameField.SetError(message);
            SetStatus(null, infoColor);
        }

        private void Submit()
        {
            string displayName = displayNameField.TrimmedValue;
            string username = ProfileValidator.NormalizeUsername(usernameField.Value);
            string bio = ProfileValidator.NormalizeOptionalText(bioField.Value);
            string ageGroup = ageTeenChip.Toggle.isOn ? ProfileValidator.AgeGroupTeen
                : ageAdultChip.Toggle.isOn ? ProfileValidator.AgeGroupAdult
                : null;

            bool nameOk = displayNameField.Apply(ProfileValidator.ValidateDisplayName(displayName));
            bool usernameOk = usernameField.Apply(ProfileValidator.ValidateUsername(username));
            bool bioOk = bioField.Apply(ProfileValidator.ValidateBio(bio));
            string ageError = ProfileValidator.ValidateAgeGroup(ageGroup);

            if (!nameOk || !usernameOk || !bioOk || ageError != null)
            {
                ShowError(ageError ?? "Please fix the highlighted fields.");
                return;
            }

            SaveRequested?.Invoke(new ProfileEdit
            {
                DisplayName = displayName,
                Username = username,
                Bio = bio,
                AgeGroup = ageGroup,
            });
        }

        private void UpdateBioCounter()
        {
            if (bioCounter == null) return;
            int length = ProfileValidator.CodePointLength(bioField.Value);
            bioCounter.text = $"{length}/{ProfileValidator.MaxBioLength}";
            bioCounter.color = length > ProfileValidator.MaxBioLength ? errorColor : infoColor;
        }

        private void SetStatus(string message, Color color)
        {
            if (statusLabel == null) return;
            statusLabel.text = message ?? string.Empty;
            statusLabel.color = color;
            statusLabel.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }
    }
}
