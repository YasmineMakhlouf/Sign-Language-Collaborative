using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.UI.Screens
{
    public class LoginScreenController : AuthScreenController
    {
        [Header("Fields")]
        [SerializeField] private FormField emailField;
        [SerializeField] private FormField passwordField;

        [Header("Buttons")]
        [SerializeField] private Button loginButton;
        [SerializeField] private Button forgotPasswordButton;
        [SerializeField] private Button goToSignUpButton;
        [SerializeField] private Button showPasswordButton;

        protected override void Awake()
        {
            base.Awake();
            loginButton.onClick.AddListener(SubmitLogin);
            forgotPasswordButton.onClick.AddListener(RequestPasswordReset);
            goToSignUpButton.onClick.AddListener(() => Navigate(SceneNames.SignUp));

            emailField.Input.onSubmit.AddListener(_ => passwordField.Focus());
            passwordField.Input.onSubmit.AddListener(_ => SubmitLogin());

            if (!string.IsNullOrEmpty(PrefillEmail))
            {
                emailField.Input.text = PrefillEmail;
                PrefillEmail = null;
            }
        }

        public static string PrefillEmail;

        private void SubmitLogin()
        {
            ClearStatus();
            bool emailOk = emailField.Apply(AuthValidator.ValidateEmail(emailField.Value));
            bool passwordOk = passwordField.Apply(AuthValidator.ValidateLoginPassword(passwordField.Value));
            if (!emailOk || !passwordOk) return;

            string email = emailField.TrimmedValue;
            string password = passwordField.Value;
            RunAuthRequest(auth => auth.SignInAsync(email, password), result =>
            {
                if (result.NeedsEmailConfirmation) VerificationScreen.ShowPending(email, codeJustSent: false);
                else OnAuthenticated(Loc.T("You're logged in as {0}! Your roadmap is coming soon.", email));
            });
        }

        private void RequestPasswordReset()
        {
            if (IsBusy || SceneTransition.IsLoading) return;
            ForgotPasswordScreenController.PrefillEmail = AuthValidator.ValidateEmail(emailField.Value) == null ? emailField.TrimmedValue : null;
            Navigate(SceneNames.ForgotPassword);
        }

        protected override void SetFormInteractable(bool interactable)
        {
            emailField.SetInteractable(interactable);
            passwordField.SetInteractable(interactable);
            loginButton.interactable = interactable;
            forgotPasswordButton.interactable = interactable;
            goToSignUpButton.interactable = interactable;
            if (showPasswordButton != null) showPasswordButton.interactable = interactable;
        }
    }
}
