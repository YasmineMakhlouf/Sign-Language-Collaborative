using System.Threading.Tasks;

namespace SawtakBeidak.Auth
{
    public interface IAuthService
    {
        bool IsSignedIn { get; }
        string CurrentUserEmail { get; }

        Task<AuthResult> SignInAsync(string email, string password);
        Task<AuthResult> SignUpAsync(string name, string email, string password);
        Task<AuthResult> SendPasswordResetAsync(string email);

        Task<AuthResult> VerifyPasswordResetCodeAsync(string email, string code);

        bool HasVerifiedPasswordReset { get; }

        Task<AuthResult> SetNewPasswordAsync(string newPassword);

        Task CancelPasswordResetAsync();

        Task<bool> RestoreSessionAsync();

        Task SignOutAsync();

        string PendingConfirmationEmail { get; }

        Task<AuthResult> ResendConfirmationAsync(string email);

        /// <summary>
        /// Finishes an email confirmation deep link: establishes and stores the session only when Supabase
        /// accepts the code (or confirms the tokens). The link alone never signs anyone in.
        /// </summary>
        Task<ConfirmationOutcome> CompleteEmailConfirmationAsync(AuthCallbackLink link);

        Task<ConfirmationOutcome> VerifyEmailCodeAsync(string email, string code);
    }

    public readonly struct AuthResult
    {
        public bool Success { get; }
        public string Message { get; }

        public bool NeedsEmailConfirmation { get; }

        public int RetryAfterSeconds { get; }

        public bool MustRestart { get; }

        public bool IsFieldError { get; }

        private AuthResult(bool success, string message, bool needsEmailConfirmation, int retryAfterSeconds = 0, bool mustRestart = false, bool fieldError = false)
        {
            Success = success;
            Message = message;
            NeedsEmailConfirmation = needsEmailConfirmation;
            RetryAfterSeconds = retryAfterSeconds;
            MustRestart = mustRestart;
            IsFieldError = fieldError;
        }

        public static AuthResult Ok(string message = null) => new AuthResult(true, message, false);
        public static AuthResult Fail(string message) => new AuthResult(false, message, false);
        public static AuthResult RateLimited(string message, int retryAfterSeconds) => new AuthResult(false, message, false, retryAfterSeconds);
        public static AuthResult FieldError(string message) => new AuthResult(false, message, false, 0, false, true);
        public static AuthResult Restart(string message) => new AuthResult(false, message, false, 0, true);
        public static AuthResult PendingEmailConfirmation(string message) => new AuthResult(true, message, true);
    }

    public static class AuthServices
    {
        public static IAuthService Current { get; set; }
        public static bool IsConfigured => Current != null;
    }
}
