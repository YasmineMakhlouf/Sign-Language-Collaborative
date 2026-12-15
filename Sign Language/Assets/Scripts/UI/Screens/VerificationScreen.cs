using System;
using System.Collections;
using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.UI
{
    public class VerificationScreen : MonoBehaviour
    {
        private enum State { Hidden, Pending, Verifying, Success, Problem }

        public const int ResendCooldownSeconds = 90;
        private const float SuccessHoldSeconds = 1.4f;

        private static VerificationScreen instance;

        private static string cooldownEmail;
        private static DateTime cooldownEndsUtc;

        private State state = State.Hidden;
        private string email;
        private Action retry;
        private bool busy;
        private int shownCountdownSeconds = -1;

        [SerializeField] private Canvas canvas;
        [SerializeField] private CanvasGroup root;
        [SerializeField] private CanvasGroup contentGroup;
        [SerializeField] private RectTransform content;
        [SerializeField] private Image badge;
        [SerializeField] private TMP_Text badgeText;
        [SerializeField] private RectTransform spinner;
        [SerializeField] private GameObject checkMark;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text body;
        [SerializeField] private GameObject codeLabel;
        [SerializeField] private GameObject codeField;
        [SerializeField] private TMP_InputField codeInput;
        [SerializeField] private Image codeFrame;
        [SerializeField] private TMP_Text status;
        [SerializeField] private Button primary;
        [SerializeField] private TMP_Text primaryLabel;
        [SerializeField] private Button secondary;
        [SerializeField] private TMP_Text secondaryLabel;
        [SerializeField] private CanvasGroup secondaryGroup;
        [SerializeField] private GameObject hint;
        [SerializeField] private Button tertiary;
        [SerializeField] private TMP_Text tertiaryLabel;
        private Coroutine fade;

        public static bool IsVisible => instance != null && instance.state != State.Hidden;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            cooldownEmail = null;
            cooldownEndsUtc = DateTime.MinValue;
        }

        public static void ShowPending(string email, bool codeJustSent = true)
        {
            var s = Ensure();
            if (s == null) return;
            if (codeJustSent) StartCooldown(email, ResendCooldownSeconds);
            s.email = email;
            s.SetState(State.Pending);
            Text(s.title, "Check your email");
            Text(s.body, codeJustSent ? "We sent a verification code to\n{0}" : "Enter the verification code we sent to\n{0}",
                 "<b><color=#FFFFFF>" + Escape(email) + "</color></b>");
            s.Status(null, UITheme.Info);
            s.codeInput.text = "";
            s.SetPrimary("Verify code", s.VerifyCode);
            s.SetSecondary("Resend code", s.Resend);
            s.SetTertiary("Back to login", s.GoToLogin);
            s.shownCountdownSeconds = -1;
            s.RefreshResendButton();
        }

        public static void ShowVerifying()
        {
            var s = Ensure();
            if (s == null) return;
            s.SetState(State.Verifying);
            Text(s.title, "Verifying your email…");
            Text(s.body, "This only takes a moment.");
            s.Status(null, UITheme.Info);
            s.SetPrimary(null, null);
            s.SetSecondary(null, null);
        }

        public static void ShowSuccess(string message)
        {
            var s = Ensure();
            if (s == null) return;
            s.SetState(State.Success);
            Text(s.title, "Email verified!");
            Text(s.body, string.IsNullOrEmpty(message) ? "Your account is ready." : message.Replace("Email verified! ", ""));
            s.Status(null, UITheme.Info);
            s.SetPrimary(null, null);
            s.SetSecondary(null, null);
            s.StartCoroutine(s.ContinueAfterDelay());
        }

        public static void ShowProblem(string heading, string message, string pendingEmail, Action retryAction)
        {
            var s = Ensure();
            if (s == null) return;
            s.email = pendingEmail;
            s.retry = retryAction;
            s.SetState(State.Problem);
            Text(s.title, heading);
            Text(s.body, message);
            s.Status(null, UITheme.Info);
            bool primaryIsLogin = retryAction == null && string.IsNullOrEmpty(pendingEmail);
            if (retryAction != null) s.SetPrimary("Try again", () => s.retry?.Invoke());
            else if (!primaryIsLogin) s.SetPrimary("Send a new code", s.Resend);
            else s.SetPrimary("Go to login", s.GoToLogin);
            s.SetSecondary(primaryIsLogin ? null : "Go to login", s.GoToLogin);
        }

        public static void Hide()
        {
            if (instance == null || instance.state == State.Hidden) return;
            instance.state = State.Hidden;
            instance.FadeRoot(0f);
        }

        private static void StartCooldown(string forEmail, int seconds)
        {
            cooldownEmail = forEmail;
            cooldownEndsUtc = DateTime.UtcNow.AddSeconds(Mathf.Max(0, seconds));
        }

        private static int CooldownRemaining(string forEmail)
        {
            if (string.IsNullOrEmpty(forEmail) || !string.Equals(forEmail, cooldownEmail, StringComparison.OrdinalIgnoreCase)) return 0;
            double left = (cooldownEndsUtc - DateTime.UtcNow).TotalSeconds;
            return left > 0 ? (int)Math.Ceiling(left) : 0;
        }

        private static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";

        private void RefreshResendButton()
        {
            if (state != State.Pending || secondary == null) return;
            int left = CooldownRemaining(email);
            if (left == shownCountdownSeconds) return;
            shownCountdownSeconds = left;

            bool ready = left <= 0;
            if (ready) Text(secondaryLabel, "Resend code");
            else Text(secondaryLabel, "Resend code in {0}", "<b><color=#FFFFFF>" + Clock(left) + "</color></b>");
            secondaryLabel.color = ready ? UITheme.AccentSoft : UITheme.TextSecondary;
            SetSecondaryInteractable(ready && !busy);
        }

        private async void VerifyCode()
        {
            if (busy || string.IsNullOrEmpty(email) || AuthServices.Current == null) return;
            string code = codeInput.text;
            if (string.IsNullOrWhiteSpace(code))
            {
                Status("Enter the code from the email.", UITheme.Error);
                codeInput.ActivateInputField();
                return;
            }

            SetBusy(true);
            Status("Checking the code…", UITheme.Info);
            ConfirmationOutcome outcome;
            try { outcome = await AuthServices.Current.VerifyEmailCodeAsync(email, code); }
            catch (Exception e)
            {
                Debug.LogException(e);
                outcome = new ConfirmationOutcome(ConfirmationOutcomeKind.Retryable, "Something went wrong. Please try again.");
            }
            if (this == null || state != State.Pending) return;
            SetBusy(false);

            if (outcome.Kind == ConfirmationOutcomeKind.SignedIn)
            {
                codeInput.text = "";
                ShowSuccess(outcome.Message);
                return;
            }
            Status(outcome.Message, UITheme.Error);
        }

        private async void Resend()
        {
            if (busy || string.IsNullOrEmpty(email) || AuthServices.Current == null) return;
            int wait = CooldownRemaining(email);
            if (wait > 0)
            {
                Status(Loc.T("You can request a new code in {0}.", Clock(wait)), UITheme.Info);
                return;
            }

            SetBusy(true);
            Status("Sending a new code…", UITheme.Info);
            AuthResult result;
            try { result = await AuthServices.Current.ResendConfirmationAsync(email); }
            catch (Exception e)
            {
                Debug.LogException(e);
                result = AuthResult.Fail("Something went wrong. Please try again.");
            }
            if (this == null || state == State.Hidden) return;
            SetBusy(false);

            if (result.Success)
            {
                ShowPending(email, codeJustSent: true);
                Status("New code sent. Use the newest email (check spam too).", UITheme.Success);
                return;
            }

            if (result.RetryAfterSeconds > 0)
            {
                StartCooldown(email, result.RetryAfterSeconds);
                shownCountdownSeconds = -1;
                RefreshResendButton();
                Status(Loc.T("Please wait {0} before requesting another code.", Clock(result.RetryAfterSeconds)), UITheme.Info);
                return;
            }
            Status(result.Message, UITheme.Error);
        }

        private void GoToLogin()
        {
            if (SceneTransition.IsLoading) return;
            Hide();
            SceneTransition.LoadScene(SceneNames.Login);
        }

        private IEnumerator ContinueAfterDelay()
        {
            yield return new WaitForSecondsRealtime(SuccessHoldSeconds);
            while (SceneTransition.IsLoading) yield return null;

            var opening = AppEntry.OpenHomeAsync();
            while (!opening.IsCompleted) yield return null;
            if (opening.IsFaulted) Debug.LogException(opening.Exception);

            yield return null;
            while (SceneTransition.IsLoading) yield return null;
            if (state == State.Success) Hide();
        }

        private void Update()
        {
            if (state == State.Hidden) return;

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                SceneTransition.MarkBackHandled();
                if ((state == State.Pending || state == State.Problem) && !busy) GoToLogin();
            }

            if (state == State.Verifying && spinner != null) spinner.Rotate(0f, 0f, -300f * Time.unscaledDeltaTime);
            RefreshResendButton();
        }

        private void SetState(State next)
        {
            bool wasHidden = state == State.Hidden;
            state = next;
            StopAllCoroutines();
            fade = null;

            bool pending = next == State.Pending;
            badge.color = next == State.Success ? UITheme.Success : next == State.Problem ? UITheme.Error : UITheme.Primary;
            badgeText.text = pending ? "@" : next == State.Problem ? "!" : "";
            spinner.gameObject.SetActive(next == State.Verifying);
            checkMark.SetActive(next == State.Success);
            codeLabel.SetActive(pending);
            codeField.SetActive(pending);
            hint.SetActive(pending);
            status.gameObject.SetActive(pending || next == State.Problem);
            if (!pending) SetTertiary(null, null);
            SetFieldHighlight(false);
            SetBusy(false);

            canvas.enabled = true;
            root.blocksRaycasts = true;
            if (wasHidden) FadeRoot(1f);
            else root.alpha = 1f;
            StartCoroutine(ContentIn());
        }

        private IEnumerator ContentIn()
        {
            yield return UIMotion.Tween(0.28f, t =>
            {
                float e = Ease.OutCubic(t);
                contentGroup.alpha = e;
                content.anchoredPosition = new Vector2(0f, -24f * (1f - e));
            });
        }

        private void FadeRoot(float target)
        {
            if (fade != null) StopCoroutine(fade);
            fade = StartCoroutine(FadeRootRoutine(target));
        }

        private IEnumerator FadeRootRoutine(float target)
        {
            float from = root.alpha;
            if (target <= 0f) root.blocksRaycasts = false;
            yield return UIMotion.Tween(target > 0f ? 0.25f : 0.3f, t => root.alpha = Mathf.Lerp(from, target, Ease.OutCubic(t)));
            if (target <= 0f) canvas.enabled = false;
            fade = null;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            primary.interactable = !value;
            tertiary.interactable = !value;
            codeInput.interactable = !value;
            if (state == State.Pending)
            {
                shownCountdownSeconds = -1;
                RefreshResendButton();
            }
            else SetSecondaryInteractable(!value);
        }

        private void Status(string message, Color color)
        {
            Text(status, message ?? string.Empty);
            status.color = color;
        }

        private void SetFieldHighlight(bool focused)
        {
            if (codeFrame != null) codeFrame.color = focused ? UITheme.FocusBorder : UITheme.SurfaceBorder;
        }

        private void SetSecondaryInteractable(bool value)
        {
            secondary.interactable = value;
            if (secondaryGroup != null) secondaryGroup.alpha = value ? 1f : 0.85f;
        }

        private void SetPrimary(string label, Action action)
        {
            primary.gameObject.SetActive(label != null);
            primary.onClick.RemoveAllListeners();
            primary.interactable = true;
            if (label == null) return;
            Text(primaryLabel, label);
            primary.onClick.AddListener(() => action?.Invoke());
        }

        private void SetSecondary(string label, Action action)
        {
            secondary.gameObject.SetActive(label != null);
            secondary.onClick.RemoveAllListeners();
            SetSecondaryInteractable(true);
            if (label == null) return;
            Text(secondaryLabel, label);
            secondaryLabel.color = UITheme.AccentSoft;
            secondary.onClick.AddListener(() => action?.Invoke());
        }

        private void SetTertiary(string label, Action action)
        {
            tertiary.gameObject.SetActive(label != null);
            tertiary.onClick.RemoveAllListeners();
            if (label == null) return;
            Text(tertiaryLabel, "<u>{0}</u>", Loc.T(label));
            tertiary.onClick.AddListener(() => action?.Invoke());
        }

        private static void Text(TMP_Text label, string source, params object[] args) => LocalizedText.Set(label, source, args);

        private static string Escape(string text) => (text ?? "").Replace("<", "&lt;").Replace(">", "&gt;");

        public const string PrefabResource = "UI/VerificationScreen";

        private static VerificationScreen Ensure()
        {
            if (instance != null) return instance;
            var prefab = Resources.Load<VerificationScreen>(PrefabResource);
            if (prefab == null)
            {
                Debug.LogError("[VerificationScreen] Assets/Resources/UI/VerificationScreen.prefab is missing. " +
                               "Run Idak Sawtak > Build Editable Screens.");
                return null;
            }
            instance = Instantiate(prefab);
            instance.name = "[VerificationScreen]";
            DontDestroyOnLoad(instance.gameObject);
            instance.Wire();
            return instance;
        }

        private void Wire()
        {
            codeInput.onSubmit.AddListener(_ => VerifyCode());
            codeInput.onSelect.AddListener(_ => SetFieldHighlight(true));
            codeInput.onDeselect.AddListener(_ => SetFieldHighlight(false));
            codeInput.onValueChanged.AddListener(_ =>
            {
                if (!busy && status.color == UITheme.Error) Status(null, UITheme.Info);
            });
            state = State.Hidden;
            root.alpha = 0f;
            root.blocksRaycasts = false;
            canvas.enabled = false;
        }

#if UNITY_EDITOR

        public void BuildForPrefab()
        {
            var style = AppUiStyle.Load();

            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue - 1;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();
            root = gameObject.AddComponent<CanvasGroup>();

            var background = Img("Background", transform, null, UITheme.Background);
            Stretch(background.rectTransform);
            background.raycastTarget = true;

            var glow = Img("Glow", transform, style.softGlow, UITheme.WithAlpha(UITheme.Primary, 0.22f));
            Place(glow.rectTransform, new Vector2(0.5f, 0.72f), Vector2.zero, new Vector2(1400f, 1400f));

            var safe = new GameObject("SafeArea", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(transform, false);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            content = new GameObject("Content", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            content.SetParent(safe, false);
            Stretch(content);
            content.offsetMin = new Vector2(88f, 64f);
            content.offsetMax = new Vector2(-88f, -64f);
            contentGroup = content.GetComponent<CanvasGroup>();
            var column = content.gameObject.AddComponent<VerticalLayoutGroup>();
            column.childAlignment = TextAnchor.MiddleCenter;
            column.childControlWidth = true;
            column.childControlHeight = true;
            column.childForceExpandWidth = true;
            column.childForceExpandHeight = false;
            column.spacing = 0f;

            var badgeRow = Row("BadgeRow", 200f);
            badge = Img("Badge", badgeRow, style.circle, UITheme.Primary);
            Place(badge.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(180f, 180f));
            var badgeGlow = Img("BadgeGlow", badge.transform, style.softGlow, UITheme.WithAlpha(Color.white, 0.16f));
            Place(badgeGlow.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(360f, 360f));
            badgeGlow.transform.SetAsFirstSibling();
            badgeText = Txt("Symbol", badge.transform, style.headingFont, 100f, Color.white, FontStyles.Bold);
            Stretch(badgeText.rectTransform);
            badgeText.alignment = TextAlignmentOptions.Center;

            spinner = Img("Spinner", badge.transform, style.spinnerArc, Color.white).rectTransform;
            Place(spinner, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(100f, 100f));

            checkMark = new GameObject("Check", typeof(RectTransform));
            checkMark.transform.SetParent(badge.transform, false);
            var shortBar = Img("Short", checkMark.transform, style.roundedRect, Color.white);
            shortBar.type = Image.Type.Sliced;
            shortBar.pixelsPerUnitMultiplier = 6f;
            Place(shortBar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-28f, -5f), new Vector2(54f, 20f));
            shortBar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -45f);
            var longBar = Img("Long", checkMark.transform, style.roundedRect, Color.white);
            longBar.type = Image.Type.Sliced;
            longBar.pixelsPerUnitMultiplier = 6f;
            Place(longBar.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(12f, 7f), new Vector2(100f, 20f));
            longBar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

            Gap(40f);

            title = Txt("Title", content, style.headingFont, 64f, UITheme.TextPrimary, FontStyles.Bold);
            title.alignment = TextAlignmentOptions.Center;
            Size(title.gameObject, minHeight: 84f);

            Gap(20f);

            body = Txt("Body", content, style.bodyFont, 38f, UITheme.TextSecondary, FontStyles.Normal);
            body.alignment = TextAlignmentOptions.Top;
            body.lineSpacing = 12f;
            Size(body.gameObject, minHeight: 60f);

            Gap(56f);

            var labelText = Txt("CodeLabel", content, style.bodyFont, 32f, UITheme.TextSecondary, FontStyles.Bold);
            labelText.text = "VERIFICATION CODE";
            labelText.characterSpacing = 6f;
            labelText.alignment = TextAlignmentOptions.Center;
            Size(labelText.gameObject, minHeight: 48f);
            codeLabel = labelText.gameObject;

            codeInput = MakeCodeField(content, style);
            codeField = codeInput.gameObject;
            Size(codeField, minHeight: 156f, preferredHeight: 156f);

            status = Txt("Status", content, style.bodyFont, 32f, UITheme.Info, FontStyles.Normal);
            status.alignment = TextAlignmentOptions.Center;
            status.margin = new Vector4(0f, 18f, 0f, 18f);
            Size(status.gameObject, minHeight: 108f);

            primary = MakeFilledButton(content, style, out primaryLabel);
            Size(primary.gameObject, minHeight: 140f, preferredHeight: 140f);

            Gap(32f);

            secondary = MakeOutlinedButton(content, style, out secondaryLabel);
            secondaryGroup = secondary.gameObject.AddComponent<CanvasGroup>();
            Size(secondary.gameObject, minHeight: 124f, preferredHeight: 124f);

            Gap(24f);

            var hintText = Txt("Hint", content, style.bodyFont, 30f, UITheme.Placeholder, FontStyles.Normal);
            hintText.text = "Didn't get it? Check your spam folder.\nYou can also open the link in the email on this phone.";
            hintText.alignment = TextAlignmentOptions.Center;
            hintText.lineSpacing = 8f;
            hint = hintText.gameObject;

            Gap(24f);

            tertiary = MakeLinkButton(content, style, out tertiaryLabel);
            Size(tertiary.gameObject, minHeight: 100f, preferredHeight: 100f);

            badgeText.text = "@";
            spinner.gameObject.SetActive(false);
            checkMark.SetActive(false);
            title.text = "Check your email";
            body.text = "We sent a verification code to\n<b><color=#FFFFFF>name@example.com</color></b>";
            status.text = "";
            primaryLabel.text = "Verify code";
            secondaryLabel.text = "Resend code in <b><color=#FFFFFF>01:30</color></b>";
            secondaryLabel.color = UITheme.TextSecondary;
            tertiaryLabel.text = "<u>Back to login</u>";
        }

        private RectTransform Row(string name, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(content, false);
            Size(rect.gameObject, minHeight: height, preferredHeight: height);
            return rect;
        }

        private void Gap(float height) => Row("Gap", height);

        private static void Size(GameObject go, float minHeight, float preferredHeight = -1f)
        {
            var element = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            element.minHeight = minHeight;
            element.preferredHeight = preferredHeight;
        }

        private TMP_InputField MakeCodeField(Transform parent, AppUiStyle style)
        {
            var go = new GameObject("CodeField", typeof(RectTransform));
            go.SetActive(false);
            go.transform.SetParent(parent, false);

            codeFrame = Img("Frame", go.transform, style.roundedRect, UITheme.SurfaceBorder);
            codeFrame.type = Image.Type.Sliced;
            Stretch(codeFrame.rectTransform);
            var face = Img("Face", go.transform, style.roundedRect, UITheme.Surface);
            face.type = Image.Type.Sliced;
            Stretch(face.rectTransform);
            face.rectTransform.offsetMin = new Vector2(5f, 5f);
            face.rectTransform.offsetMax = new Vector2(-5f, -5f);
            face.raycastTarget = true;

            var area = new GameObject("TextArea", typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(go.transform, false);
            Stretch(area);
            area.offsetMin = new Vector2(30f, 10f);
            area.offsetMax = new Vector2(-30f, -10f);
            area.gameObject.AddComponent<RectMask2D>();

            var placeholder = Txt("Placeholder", area, style.bodyFont, 42f, UITheme.Placeholder, FontStyles.Normal);
            Stretch(placeholder.rectTransform);
            placeholder.alignment = TextAlignmentOptions.Center;
            placeholder.text = "Enter code";
            var text = Txt("Text", area, style.headingFont, 64f, UITheme.TextPrimary, FontStyles.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAlignmentOptions.Center;
            text.characterSpacing = 24f;

            var input = go.AddComponent<TMP_InputField>();
            input.targetGraphic = face;
            input.textViewport = area;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.contentType = TMP_InputField.ContentType.IntegerNumber;
            input.characterLimit = 10;
            go.SetActive(true);
            return input;
        }

        private static Button MakeFilledButton(Transform parent, AppUiStyle style, out TMP_Text label)
        {
            var go = new GameObject("PrimaryButton", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var shadow = Img("Shadow", go.transform, style.roundedRect, UITheme.PrimaryShadow);
            shadow.type = Image.Type.Sliced;
            Stretch(shadow.rectTransform);
            shadow.rectTransform.offsetMin = new Vector2(0f, -12f);
            shadow.rectTransform.offsetMax = new Vector2(0f, -12f);
            var face = Img("Face", go.transform, style.roundedRect, UITheme.Primary);
            face.type = Image.Type.Sliced;
            Stretch(face.rectTransform);
            face.raycastTarget = true;

            label = Txt("Label", go.transform, style.headingFont, 44f, UITheme.TextPrimary, FontStyles.Bold);
            Stretch(label.rectTransform);
            label.alignment = TextAlignmentOptions.Center;
            return Finish(go, face);
        }

        private static Button MakeOutlinedButton(Transform parent, AppUiStyle style, out TMP_Text label)
        {
            var go = new GameObject("SecondaryButton", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var border = Img("Border", go.transform, style.roundedRect, UITheme.WithAlpha(UITheme.AccentSoft, 0.7f));
            border.type = Image.Type.Sliced;
            Stretch(border.rectTransform);
            var face = Img("Face", go.transform, style.roundedRect, UITheme.Surface);
            face.type = Image.Type.Sliced;
            Stretch(face.rectTransform);
            face.rectTransform.offsetMin = new Vector2(4f, 4f);
            face.rectTransform.offsetMax = new Vector2(-4f, -4f);
            face.raycastTarget = true;

            label = Txt("Label", go.transform, style.headingFont, 40f, UITheme.AccentSoft, FontStyles.Bold);
            Stretch(label.rectTransform);
            label.alignment = TextAlignmentOptions.Center;
            var button = Finish(go, face);
            var colors = button.colors;
            colors.disabledColor = Color.white;
            button.colors = colors;
            return button;
        }

        private static Button MakeLinkButton(Transform parent, AppUiStyle style, out TMP_Text label)
        {
            var go = new GameObject("LinkButton", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var face = Img("HitArea", go.transform, null, new Color(0f, 0f, 0f, 0f));
            Stretch(face.rectTransform);
            face.raycastTarget = true;

            label = Txt("Label", go.transform, style.bodyFont, 38f, UITheme.AccentSoft, FontStyles.Bold);
            Stretch(label.rectTransform);
            label.alignment = TextAlignmentOptions.Center;
            return Finish(go, face);
        }

        private static Button Finish(GameObject go, Graphic target)
        {
            var button = go.AddComponent<Button>();
            button.targetGraphic = target;
            var colors = button.colors;
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.55f);
            button.colors = colors;
            return button;
        }

        private static Image Img(string name, Transform parent, Sprite sprite, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TMP_Text Txt(string name, Transform parent, TMP_FontAsset font, float size, Color color, FontStyles fontStyle)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.color = color;
            text.fontStyle = fontStyle;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
#endif
    }
}
