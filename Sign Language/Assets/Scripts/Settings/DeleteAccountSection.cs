using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using SawtakBeidak.Theming;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.AppSettings
{
    public class DeleteAccountSection : MonoBehaviour
    {
        private const string Description =
            "This will permanently delete your account and associated data, including your learning progress, XP, " +
            "streaks, and achievements. This action cannot be undone.";

        [SerializeField] private SettingsRowView row;
        [SerializeField] private GameObject panel;
        [SerializeField] private TMP_InputField passwordInput;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private Button deleteButton;
        [SerializeField] private TMP_Text deleteLabel;
        [SerializeField] private Button cancelButton;
        [SerializeField] private RectTransform spinner;
        [SerializeField] private Button eyeButton;
        [SerializeField] private GameObject eyeSlash;
        private bool passwordVisible;
        private bool busy;

        public bool IsOpen => panel != null && panel.activeSelf;

        public bool Wire()
        {
            if (row == null || panel == null || passwordInput == null || errorLabel == null || deleteButton == null ||
                deleteLabel == null || cancelButton == null || spinner == null || eyeButton == null || eyeSlash == null)
            {
                Debug.LogError("[Settings] The Delete Account section in Settings.unity is missing a reference. " +
                               "Run Idak Sawtak > Build Editable Screens.");
                return false;
            }
            row.Button.onClick.AddListener(Open);
            deleteButton.onClick.AddListener(Submit);
            cancelButton.onClick.AddListener(Close);
            eyeButton.onClick.AddListener(TogglePasswordVisibility);
            passwordInput.onSubmit.AddListener(_ => Submit());
            passwordInput.onValueChanged.AddListener(_ => { if (!busy) errorLabel.text = ""; });
            spinner.gameObject.SetActive(false);
            panel.SetActive(false);
            return true;
        }

        public void SetAvailable(bool available)
        {
            if (row != null) row.SetAvailable(available);
        }

        public bool HandleBack()
        {
            if (!IsOpen) return false;
            if (!busy) Close();
            return true;
        }

#if UNITY_EDITOR

        public static DeleteAccountSection BuildInScene(GameObject host, SettingsRowView logoutRow, GameObject logoutPanel)
        {
            var section = host.GetComponent<DeleteAccountSection>();
            if (section == null) section = host.AddComponent<DeleteAccountSection>();
            section.Build(logoutRow, logoutPanel);
            return section;
        }

        private void Build(SettingsRowView logoutRow, GameObject logoutPanel)
        {
            var style = AppUiStyle.Load();
            var list = logoutRow.transform.parent;
            int index = logoutRow.transform.GetSiblingIndex();

            var accountHeader = list.Find("AccountHeader");
            if (accountHeader != null)
            {
                var header = Instantiate(accountHeader.gameObject, list);
                header.name = "AccountManagementHeader";
                header.transform.SetSiblingIndex(index + 1);
                var label = header.transform.Find("Label")?.GetComponent<TMP_Text>();
                if (label != null) label.text = "Account Management";
                index++;
            }

            var rowGo = Instantiate(logoutRow.gameObject, list);
            rowGo.name = "DeleteAccountRow";
            rowGo.transform.SetSiblingIndex(index + 1);
            row = rowGo.GetComponent<SettingsRowView>();
            row.SetContent("Delete Account", "Permanently removes your account and all its data", style.deleteIcon);

            panel = Instantiate(logoutPanel, logoutPanel.transform.parent);
            panel.name = "DeleteAccountPanel";
            panel.SetActive(false);
            var card = (RectTransform)panel.transform.Find("Card");
            card.sizeDelta = new Vector2(card.sizeDelta.x, 1120f);

            var title = card.Find("Title").GetComponent<TMP_Text>();
            title.text = "Delete your account?";
            Top(title.rectTransform, 60f, 80f);

            var message = card.Find("Message").GetComponent<TMP_Text>();
            message.text = Description;
            message.enableAutoSizing = true;
            message.fontSizeMin = 26f;
            message.fontSizeMax = message.fontSize;
            Top(message.rectTransform, 165f, 240f);

            var passwordLabel = Instantiate(message.gameObject, card).GetComponent<TMP_Text>();
            passwordLabel.name = "PasswordLabel";
            passwordLabel.text = "Current Password";
            passwordLabel.enableAutoSizing = false;
            passwordLabel.fontSize = 32f;
            passwordLabel.fontStyle = FontStyles.Bold;
            passwordLabel.alignment = TextAlignmentOptions.BottomLeft;
            Top(passwordLabel.rectTransform, 430f, 50f);
            SetRole(passwordLabel, ThemeRole.TextPrimary);

            passwordInput = BuildPasswordField(card, style);
            Top((RectTransform)passwordInput.transform, 495f, 130f);

            errorLabel = Instantiate(message.gameObject, card).GetComponent<TMP_Text>();
            errorLabel.name = "Error";
            errorLabel.text = "";
            errorLabel.enableAutoSizing = false;
            errorLabel.fontSize = 30f;
            errorLabel.alignment = TextAlignmentOptions.TopLeft;
            Top(errorLabel.rectTransform, 640f, 90f);
            SetRole(errorLabel, ThemeRole.Error);

            var footer = (RectTransform)card.Find("Footer");
            footer.offsetMin = new Vector2(footer.offsetMin.x, 50f);
            footer.offsetMax = new Vector2(footer.offsetMax.x, 340f);

            deleteButton = footer.Find("LogOutButton").GetComponent<Button>();
            deleteButton.name = "DeleteButton";
            var deleteRect = (RectTransform)deleteButton.transform;
            deleteRect.anchorMin = new Vector2(0f, 0.5f);
            deleteRect.anchorMax = new Vector2(1f, 1f);
            deleteRect.offsetMin = new Vector2(0f, 10f);
            deleteRect.offsetMax = Vector2.zero;
            deleteLabel = deleteButton.transform.Find("Face/Label").GetComponent<TMP_Text>();
            deleteLabel.text = "Permanently Delete Account";
            deleteLabel.enableAutoSizing = true;
            deleteLabel.fontSizeMin = 28f;
            deleteLabel.fontSizeMax = deleteLabel.fontSize;

            spinner = NewImage("Spinner", deleteButton.transform.Find("Face"), style.spinnerArc, ThemeRole.OnAccent).rectTransform;
            spinner.anchorMin = spinner.anchorMax = new Vector2(0f, 0.5f);
            spinner.anchoredPosition = new Vector2(60f, 0f);
            spinner.sizeDelta = new Vector2(52f, 52f);
            spinner.gameObject.SetActive(false);

            cancelButton = footer.Find("CancelButton").GetComponent<Button>();
            var cancelRect = (RectTransform)cancelButton.transform;
            cancelRect.anchorMin = new Vector2(0f, 0f);
            cancelRect.anchorMax = new Vector2(1f, 0.5f);
            cancelRect.offsetMin = Vector2.zero;
            cancelRect.offsetMax = new Vector2(0f, -10f);

            ThemeApplier.Apply(panel, ThemeManager.Dark);
            ThemeApplier.Apply(rowGo, ThemeManager.Dark);
            panel.SetActive(false);
        }

        private TMP_InputField BuildPasswordField(Transform parent, AppUiStyle style)
        {
            var root = new GameObject("PasswordField", typeof(RectTransform));
            root.transform.SetParent(parent, false);

            var border = NewImage("Border", root.transform, style.roundedRect, ThemeRole.Border);
            border.type = Image.Type.Sliced;
            border.pixelsPerUnitMultiplier = 1.6f;
            Stretch(border.rectTransform, 0f);
            var fill = NewImage("Fill", root.transform, style.roundedRect, ThemeRole.InputFill);
            fill.type = Image.Type.Sliced;
            fill.pixelsPerUnitMultiplier = 1.6f;
            Stretch(fill.rectTransform, 3f);
            fill.raycastTarget = true;

            var viewport = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            viewport.SetParent(root.transform, false);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(34f, 10f);
            viewport.offsetMax = new Vector2(-120f, -10f);

            var placeholder = NewText("Placeholder", viewport, style.bodyFont, 34f, ThemeRole.Placeholder);
            placeholder.text = "Enter your password";
            placeholder.fontStyle = FontStyles.Italic;
            var text = NewText("Text", viewport, style.bodyFont, 36f, ThemeRole.TextPrimary);

            var input = root.AddComponent<TMP_InputField>();
            input.targetGraphic = fill;
            input.textViewport = viewport;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.fontAsset = style.bodyFont != null ? style.bodyFont : text.font;
            input.pointSize = 36f;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.contentType = TMP_InputField.ContentType.Password;
            input.characterLimit = 128;

            var eye = new GameObject("ShowPasswordButton", typeof(RectTransform));
            eye.transform.SetParent(root.transform, false);
            var eyeRect = (RectTransform)eye.transform;
            eyeRect.anchorMin = eyeRect.anchorMax = new Vector2(1f, 0.5f);
            eyeRect.anchoredPosition = new Vector2(-64f, 0f);
            eyeRect.sizeDelta = new Vector2(100f, 100f);
            var hit = NewImage("Hit", eye.transform, null, ThemeRole.None);
            hit.color = new Color(0f, 0f, 0f, 0f);
            hit.raycastTarget = true;
            Stretch(hit.rectTransform, 0f);
            var outer = NewImage("Eye", eye.transform, style.circle, ThemeRole.TextSecondary);
            Center(outer.rectTransform, new Vector2(58f, 34f));
            var inner = NewImage("Iris", eye.transform, style.circle, ThemeRole.InputFill);
            Center(inner.rectTransform, new Vector2(24f, 24f));
            var pupil = NewImage("Pupil", eye.transform, style.circle, ThemeRole.TextSecondary);
            Center(pupil.rectTransform, new Vector2(12f, 12f));
            var slash = NewImage("Slash", eye.transform, null, ThemeRole.TextSecondary);
            Center(slash.rectTransform, new Vector2(70f, 6f));
            slash.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 35f);
            eyeSlash = slash.gameObject;
            eyeButton = eye.AddComponent<Button>();
            eyeButton.targetGraphic = hit;
            return input;
        }
#endif

        private void Open()
        {
            if (busy) return;
            ResetForm();
            panel.SetActive(true);
            panel.transform.SetAsLastSibling();
            ThemeManager.ApplyTo(panel);
        }

        private void Close()
        {
            if (busy) return;
            ResetForm();
            panel.SetActive(false);
        }

        private void ResetForm()
        {
            passwordInput.text = "";
            errorLabel.text = "";
            passwordVisible = false;
            passwordInput.contentType = TMP_InputField.ContentType.Password;
            eyeSlash.SetActive(true);
            SetBusy(false);
        }

        private void TogglePasswordVisibility()
        {
            passwordVisible = !passwordVisible;
            passwordInput.contentType = passwordVisible ? TMP_InputField.ContentType.Standard : TMP_InputField.ContentType.Password;
            passwordInput.ForceLabelUpdate();
            eyeSlash.SetActive(!passwordVisible);
        }

        private async void Submit()
        {
            if (busy || !IsOpen) return;
            string password = passwordInput.text;
            if (string.IsNullOrEmpty(password))
            {
                LocalizedText.Set(errorLabel, "Enter your current password.");
                return;
            }

            SetBusy(true);
            passwordInput.text = ""; // Don't keep the password on screen or in the field.
            errorLabel.text = "";

            var outcome = await AccountDeletionService.DeleteAccountAsync(password);
            password = null;
            if (this == null) return;

            if (outcome.Result == AccountDeletionResult.Deleted)
            {
                busy = false;
                panel.SetActive(false);
                SceneTransition.LoadScene(SceneNames.Welcome);
                AppToast.ShowAfterNavigation(outcome.Message);
                return;
            }

            SetBusy(false);
            LocalizedText.Set(errorLabel, outcome.Message);
            if (outcome.Result == AccountDeletionResult.WrongPassword || outcome.Result == AccountDeletionResult.ReauthenticationRequired)
                passwordInput.ActivateInputField();
        }

        private void SetBusy(bool value)
        {
            busy = value;
            deleteButton.interactable = !value;
            cancelButton.interactable = !value;
            passwordInput.interactable = !value;
            LocalizedText.Set(deleteLabel, value ? "Deleting…" : "Permanently Delete Account");
            spinner.gameObject.SetActive(value);
        }

        private void Update()
        {
            if (busy && spinner != null) spinner.Rotate(0f, 0f, -300f * Time.unscaledDeltaTime);
        }

        private static void Top(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = new Vector2(60f, -top - height);
            rect.offsetMax = new Vector2(-60f, -top);
        }

        private static void Stretch(RectTransform rect, float inset)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        private static void Center(RectTransform rect, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }

        private static void SetRole(Graphic graphic, ThemeRole role)
        {
            var themed = graphic.GetComponent<ThemedGraphic>();
            if (themed == null) themed = graphic.gameObject.AddComponent<ThemedGraphic>();
            themed.Configure(role, false);
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite, ThemeRole role)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            if (role != ThemeRole.None) SetRole(image, role);
            else ThemedGraphic.Exclude(go);
            return image;
        }

        private static TMP_Text NewText(string name, RectTransform parent, TMP_FontAsset font, float size, ThemeRole role)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            var rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            SetRole(text, role);
            return text;
        }
    }
}
