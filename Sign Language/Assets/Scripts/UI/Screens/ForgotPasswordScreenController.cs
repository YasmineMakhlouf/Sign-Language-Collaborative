using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.UI.Screens
{
    public class ForgotPasswordScreenController : AuthScreenController
    {
        private enum Step { Email, Code, NewPassword, Done }

        [Header("Steps")]
        [SerializeField] private GameObject emailStep;
        [SerializeField] private GameObject codeStep;
        [SerializeField] private GameObject passwordStep;
        [SerializeField] private GameObject doneStep;
        [SerializeField] private RectTransform busySpinner;
        [SerializeField] private ScrollRect scroll;

        [Header("1. Email")]
        [SerializeField] private FormField emailField;
        [SerializeField] private Button sendCodeButton;
        [SerializeField] private Button backToLoginButton;

        [Header("2. Code")]
        [SerializeField] private TMP_Text codeSentLabel;
        [SerializeField] private FormField codeField;
        [SerializeField] private Button verifyButton;
        [SerializeField] private Button resendButton;
        [SerializeField] private TMP_Text resendLabel;
        [SerializeField] private Button changeEmailButton;

        [Header("3. New password")]
        [SerializeField] private FormField newPasswordField;
        [SerializeField] private FormField confirmPasswordField;
        [SerializeField] private Button showNewPasswordButton;
        [SerializeField] private Button showConfirmPasswordButton;
        [SerializeField] private Button savePasswordButton;

        [Header("4. Done")]
        [SerializeField] private Button goToLoginButton;

        public static string PrefillEmail;

        private Step step = Step.Email;
        private string email;
        private string lastAutoCode;
        private int shownCooldown = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            PrefillEmail = null;
            LoginScreenController.PrefillEmail = null;
            PasswordResetRules.ResetCooldowns();
        }

        protected override string BackScene => SceneNames.Login;

        protected override void Awake()
        {
            base.Awake();
            sendCodeButton.onClick.AddListener(SendCode);
            if (backToLoginButton != null) backToLoginButton.onClick.AddListener(() => LeaveToLogin(null));
            verifyButton.onClick.AddListener(VerifyCode);
            resendButton.onClick.AddListener(ResendCode);
            if (changeEmailButton != null) changeEmailButton.onClick.AddListener(() => { ClearStatus(); ShowStep(Step.Email); });
            savePasswordButton.onClick.AddListener(SavePassword);
            goToLoginButton.onClick.AddListener(() => LeaveToLogin(email));

            emailField.Input.onSubmit.AddListener(_ => SendCode());
            codeField.Input.onValueChanged.AddListener(OnCodeChanged);
            codeField.Input.onSubmit.AddListener(_ => VerifyCode());
            newPasswordField.Input.onSubmit.AddListener(_ => confirmPasswordField.Focus());
            confirmPasswordField.Input.onSubmit.AddListener(_ => SavePassword());

            if (!string.IsNullOrEmpty(PrefillEmail)) emailField.Input.text = PrefillEmail;
            PrefillEmail = null;
            ShowStep(Step.Email);
        }

        protected override void Update()
        {
            base.Update();
            if (busySpinner != null)
            {
                bool busy = IsBusy;
                if (busySpinner.gameObject.activeSelf != busy) busySpinner.gameObject.SetActive(busy);
                if (busy) busySpinner.Rotate(0f, 0f, -300f * Time.unscaledDeltaTime);
            }
            if (step == Step.Code) RefreshResend();
        }

        protected override void GoBack()
        {
            if (IsBusy) return;
            switch (step)
            {
                case Step.Code:
                    ClearStatus();
                    ShowStep(Step.Email);
                    break;
                case Step.NewPassword:
                    CancelVerifiedReset();
                    ShowStep(Step.Email);
                    ShowStatus("Password reset cancelled. Request a new code to try again.", UITheme.Info);
                    break;
                case Step.Done:
                    LeaveToLogin(email);
                    break;
                default:
                    LeaveToLogin(null);
                    break;
            }
        }

        private void SendCode()
        {
            if (IsBusy) return;
            ClearStatus();
            if (!emailField.Apply(AuthValidator.ValidateEmail(emailField.Value))) return;

            string target = emailField.TrimmedValue;
            int wait = PasswordResetRules.CooldownRemaining(target);
            if (wait > 0 && SameEmail(target, email))
            {
                ShowStep(Step.Code);
                ShowStatus(Loc.T("You can request a new code in {0}.", PasswordResetRules.Clock(wait)), UITheme.Info);
                return;
            }

            RunAuthRequest(auth => auth.SendPasswordResetAsync(target), _ =>
            {
                email = target;
                PasswordResetRules.StartCooldown(target, PasswordResetRules.ResendCooldownSeconds);
                ShowStep(Step.Code);
                ShowStatus("If an account uses this email, a 6-digit code is on its way. Check your inbox and spam folder.", UITheme.Success);
            }, result =>
            {
                if (result.RetryAfterSeconds > 0)
                {
                    PasswordResetRules.StartCooldown(target, result.RetryAfterSeconds);
                    if (SameEmail(target, email))
                    {
                        ShowStep(Step.Code);
                        ShowStatus(result.Message, UITheme.Info);
                        return;
                    }
                }
                ShowStatus(result.Message, UITheme.Error);
            }, "Sending the code…");
        }

        private void ResendCode()
        {
            if (IsBusy || string.IsNullOrEmpty(email)) return;
            int wait = PasswordResetRules.CooldownRemaining(email);
            if (wait > 0)
            {
                ShowStatus(Loc.T("You can request a new code in {0}.", PasswordResetRules.Clock(wait)), UITheme.Info);
                return;
            }

            string target = email;
            codeField.ClearError();
            RunAuthRequest(auth => auth.SendPasswordResetAsync(target), _ =>
            {
                PasswordResetRules.StartCooldown(target, PasswordResetRules.ResendCooldownSeconds);
                SetCode(string.Empty);
                shownCooldown = -1;
                ShowStatus("New code sent. Use the code from the newest email.", UITheme.Success);
                codeField.Focus();
            }, result =>
            {
                if (result.RetryAfterSeconds > 0) PasswordResetRules.StartCooldown(target, result.RetryAfterSeconds);
                shownCooldown = -1;
                ShowStatus(result.Message, result.RetryAfterSeconds > 0 ? UITheme.Info : UITheme.Error);
            }, "Sending a new code…");
        }

        private void OnCodeChanged(string raw)
        {
            string code = PasswordResetRules.NormalizeCode(raw);
            if (code != raw) SetCode(code);
            if (!PasswordResetRules.IsCompleteCode(code)) lastAutoCode = null;
            else if (code != lastAutoCode && !IsBusy)
            {
                lastAutoCode = code;
                VerifyCode();
            }
        }

        private void SetCode(string code)
        {
            codeField.Input.SetTextWithoutNotify(code);
            codeField.Input.caretPosition = code.Length;
            codeField.Input.stringPosition = code.Length;
        }

        private void VerifyCode()
        {
            if (IsBusy || string.IsNullOrEmpty(email)) return;
            ClearStatus();
            string code = PasswordResetRules.NormalizeCode(codeField.Value);
            if (!PasswordResetRules.IsCompleteCode(code))
            {
                codeField.SetError(Loc.T("Enter the {0}-digit code from the email.", PasswordResetRules.CodeLength));
                return;
            }

            string target = email;
            RunAuthRequest(auth => auth.VerifyPasswordResetCodeAsync(target, code), _ =>
            {
                SetCode(string.Empty);
                lastAutoCode = null;
                newPasswordField.Input.text = string.Empty;
                confirmPasswordField.Input.text = string.Empty;
                ShowStep(Step.NewPassword);
                ShowStatus("Code verified. Choose your new password.", UITheme.Success);
            }, result =>
            {
                if (result.IsFieldError) codeField.SetError(result.Message);
                else ShowStatus(result.Message, UITheme.Error);
            }, "Checking the code…");
        }

        private void SavePassword()
        {
            if (IsBusy) return;
            ClearStatus();
            if (AuthServices.Current == null || !AuthServices.Current.HasVerifiedPasswordReset)
            {
                ShowStep(Step.Email);
                ShowStatus("Your reset session has ended. Please request a new code.", UITheme.Error);
                return;
            }

            bool passwordOk = newPasswordField.Apply(AuthValidator.ValidateNewPassword(newPasswordField.Value));
            bool confirmOk = confirmPasswordField.Apply(
                AuthValidator.ValidatePasswordConfirmation(newPasswordField.Value, confirmPasswordField.Value));
            if (!passwordOk || !confirmOk) return;

            string password = newPasswordField.Value;
            RunAuthRequest(auth => auth.SetNewPasswordAsync(password), _ =>
            {
                ClearPasswords();
                ShowStep(Step.Done);
            }, result =>
            {
                if (result.MustRestart)
                {
                    ClearPasswords();
                    ShowStep(Step.Email);
                    ShowStatus(result.Message, UITheme.Error);
                    return;
                }
                if (result.IsFieldError) newPasswordField.SetError(result.Message);
                else ShowStatus(result.Message, UITheme.Error);
            }, "Saving your new password…");
        }

        private void ClearPasswords()
        {
            newPasswordField.Input.text = string.Empty;
            confirmPasswordField.Input.text = string.Empty;
        }

        private void RefreshResend()
        {
            int left = PasswordResetRules.CooldownRemaining(email);
            if (left == shownCooldown) return;
            shownCooldown = left;
            bool ready = left <= 0;
            if (resendLabel != null)
            {
                if (ready) LocalizedText.Set(resendLabel, "Resend code");
                else LocalizedText.Set(resendLabel, "Resend code in {0}", PasswordResetRules.Clock(left));
                resendLabel.color = ready ? UITheme.AccentSoft : UITheme.TextSecondary;
            }
            resendButton.interactable = ready && !IsBusy;
        }

        private void ShowStep(Step next)
        {
            step = next;
            emailStep.SetActive(next == Step.Email);
            codeStep.SetActive(next == Step.Code);
            passwordStep.SetActive(next == Step.NewPassword);
            doneStep.SetActive(next == Step.Done);
            emailField.ClearError();
            codeField.ClearError();
            newPasswordField.ClearError();
            confirmPasswordField.ClearError();
            if (next == Step.Code && codeSentLabel != null)
                LocalizedText.Set(codeSentLabel, "Enter the 6-digit code we sent to\n{0}", "<b><color=#FFFFFF>" + Escape(email) + "</color></b>");
            if (next == Step.Code)
            {
                SetCode(string.Empty);
                lastAutoCode = null;
            }
            shownCooldown = -1;
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
        }

        private void CancelVerifiedReset()
        {
            var auth = AuthServices.Current;
            if (auth != null && auth.HasVerifiedPasswordReset) _ = auth.CancelPasswordResetAsync();
        }

        private void LeaveToLogin(string loginEmail)
        {
            if (IsBusy || SceneTransition.IsLoading) return;
            CancelVerifiedReset();
            LoginScreenController.PrefillEmail = loginEmail;
            Navigate(SceneNames.Login);
        }

        private void OnDestroy() => CancelVerifiedReset();

        protected override void SetFormInteractable(bool interactable)
        {
            emailField.SetInteractable(interactable);
            codeField.SetInteractable(interactable);
            newPasswordField.SetInteractable(interactable);
            confirmPasswordField.SetInteractable(interactable);
            sendCodeButton.interactable = interactable;
            verifyButton.interactable = interactable;
            savePasswordButton.interactable = interactable;
            goToLoginButton.interactable = interactable;
            if (backToLoginButton != null) backToLoginButton.interactable = interactable;
            if (changeEmailButton != null) changeEmailButton.interactable = interactable;
            if (showNewPasswordButton != null) showNewPasswordButton.interactable = interactable;
            if (showConfirmPasswordButton != null) showConfirmPasswordButton.interactable = interactable;
            shownCooldown = -1;
            if (interactable) RefreshResend();
            else resendButton.interactable = false;
        }

        private static bool SameEmail(string a, string b) =>
            !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(a.Trim(), b.Trim(), System.StringComparison.OrdinalIgnoreCase);

        private static string Escape(string text) => (text ?? "").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
