using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.UI.Screens
{
    public class SignUpScreenController : AuthScreenController
    {
        [Header("Fields")]
        [SerializeField] private FormField nameField;
        [SerializeField] private FormField emailField;
        [SerializeField] private FormField passwordField;
        [SerializeField] private FormField confirmPasswordField;

        [Header("Buttons")]
        [SerializeField] private Button createAccountButton;
        [SerializeField] private Button goToLoginButton;
        [SerializeField] private Button showPasswordButton;
        [SerializeField] private Button showConfirmPasswordButton;

        protected override void Awake()
        {
            base.Awake();
            createAccountButton.onClick.AddListener(SubmitSignUp);
            goToLoginButton.onClick.AddListener(() => Navigate(SceneNames.Login));

            nameField.Input.onSubmit.AddListener(_ => emailField.Focus());
            emailField.Input.onSubmit.AddListener(_ => passwordField.Focus());
            passwordField.Input.onSubmit.AddListener(_ => confirmPasswordField.Focus());
            confirmPasswordField.Input.onSubmit.AddListener(_ => SubmitSignUp());
        }

        private void SubmitSignUp()
        {
            ClearStatus();

            bool nameOk = nameField.Apply(AuthValidator.ValidateName(nameField.Value));
            bool emailOk = emailField.Apply(AuthValidator.ValidateEmail(emailField.Value));
            bool passwordOk = passwordField.Apply(AuthValidator.ValidateNewPassword(passwordField.Value));
            bool confirmOk = confirmPasswordField.Apply(
                AuthValidator.ValidatePasswordConfirmation(passwordField.Value, confirmPasswordField.Value));

            if (!nameOk || !emailOk || !passwordOk || !confirmOk) return;

            string name = nameField.TrimmedValue;
            string email = emailField.TrimmedValue;
            string password = passwordField.Value;
            RunAuthRequest(auth => auth.SignUpAsync(name, email, password), OnSignUpSucceeded);
        }

        private void OnSignUpSucceeded(AuthResult result)
        {
            if (result.NeedsEmailConfirmation)
            {
                ShowStatus(result.Message, UITheme.Success);
                VerificationScreen.ShowPending(emailField.TrimmedValue);
            }
            else
                OnAuthenticated("Your account is ready! Your roadmap is coming soon.");
        }

        protected override void SetFormInteractable(bool interactable)
        {
            nameField.SetInteractable(interactable);
            emailField.SetInteractable(interactable);
            passwordField.SetInteractable(interactable);
            confirmPasswordField.SetInteractable(interactable);
            createAccountButton.interactable = interactable;
            goToLoginButton.interactable = interactable;
            if (showPasswordButton != null) showPasswordButton.interactable = interactable;
            if (showConfirmPasswordButton != null) showConfirmPasswordButton.interactable = interactable;
        }
    }
}
