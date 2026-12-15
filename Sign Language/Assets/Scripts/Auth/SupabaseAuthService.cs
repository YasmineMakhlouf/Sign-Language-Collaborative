using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;
using SawtakBeidak.Localization;

namespace SawtakBeidak.Auth
{
    public sealed class SupabaseAuthService : IAuthService
    {
        private readonly SupabaseClient client;
        private readonly UserProfileRepository profiles;

        public SupabaseAuthService(SupabaseClient client, UserProfileRepository profiles)
        {
            this.client = client;
            this.profiles = profiles;
        }

        public bool IsSignedIn => client.Auth.IsSignedIn;
        public string CurrentUserEmail => client.Auth.CurrentSession?.email;

        public UserProfile CurrentProfile { get; private set; }

        public async Task<AuthResult> SignInAsync(string email, string password)
        {
            var result = await client.Auth.SignInWithPasswordAsync(email, password);
            if (!result.Success && result.Error.Kind == SupabaseErrorKind.EmailNotConfirmed)
                return AuthResult.PendingEmailConfirmation("Please confirm your email first. Enter the code we sent you.");
            if (!result.Success) return Fail(result.Error);

            await SyncProfileAsync(null);
            return AuthResult.Ok();
        }

        public async Task<AuthResult> SignUpAsync(string name, string email, string password)
        {
            var result = await client.Auth.SignUpAsync(email, password, name);
            if (!result.Success) return Fail(result.Error);

            if (result.Value.NeedsEmailConfirmation)
                return AuthResult.PendingEmailConfirmation(
                    Loc.T("Almost there! We sent a confirmation code to {0}. Enter it to finish signing up.", email));

            await SyncProfileAsync(name);
            return AuthResult.Ok();
        }

        private PasswordRecovery recovery;

        public bool HasVerifiedPasswordReset => recovery != null && recovery.IsUsable;

        public async Task<AuthResult> SendPasswordResetAsync(string email)
        {
            var result = await client.Auth.SendPasswordResetAsync(email);
            if (result.Success) return AuthResult.Ok();

            var error = result.Error;
            if (error.Code == "user_not_found" || error.Code == "email_not_confirmed" || error.Kind == SupabaseErrorKind.EmailNotConfirmed)
                return AuthResult.Ok();
            if (error.Kind == SupabaseErrorKind.RateLimited)
            {
                int wait = ParseRetryAfterSeconds(error.Message);
                return wait > 0
                    ? AuthResult.RateLimited(Loc.T("Please wait {0} seconds before requesting another code.", wait), wait)
                    : AuthResult.RateLimited("Too many code requests. Please wait a few minutes and try again.", PasswordResetRules.ResendCooldownSeconds);
            }
            return Fail(error);
        }

        public async Task<AuthResult> VerifyPasswordResetCodeAsync(string email, string code)
        {
            code = PasswordResetRules.NormalizeCode(code);
            if (!PasswordResetRules.IsCompleteCode(code))
                return AuthResult.FieldError(Loc.T("Enter the {0}-digit code from the email.", PasswordResetRules.CodeLength));

            await CancelPasswordResetAsync();
            var result = await client.Auth.VerifyRecoveryCodeAsync(email, code);
            code = null;
            if (result.Success)
            {
                recovery = result.Value;
                return AuthResult.Ok();
            }

            switch (result.Error.Kind)
            {
                case SupabaseErrorKind.Network:
                case SupabaseErrorKind.Server:
                    return AuthResult.Fail(AuthErrorMessages.For(result.Error));
                case SupabaseErrorKind.RateLimited:
                    return AuthResult.Fail("Too many attempts. Please wait a minute and try again.");
                default:
                    Debug.LogWarning($"[SupabaseAuthService] Reset code refused: {result.Error.Kind} (HTTP {result.Error.Status}, code '{result.Error.Code}').");
                    return AuthResult.FieldError("That code is wrong or has expired. Check the newest email, or send a new code.");
            }
        }

        public async Task<AuthResult> SetNewPasswordAsync(string newPassword)
        {
            if (!HasVerifiedPasswordReset)
                return AuthResult.Restart("Your reset session has ended. Please request a new code.");

            var result = await client.Auth.UpdatePasswordWithRecoveryAsync(recovery, newPassword);
            newPassword = null;
            if (result.Success)
            {
                recovery = null;
                if (!client.Auth.IsSignedIn) CurrentProfile = null;
                return AuthResult.Ok();
            }

            switch (result.Error.Kind)
            {
                case SupabaseErrorKind.SamePassword:
                    return AuthResult.FieldError("Your new password must be different from your old one.");
                case SupabaseErrorKind.WeakPassword:
                    return AuthResult.FieldError(AuthErrorMessages.For(result.Error));
                case SupabaseErrorKind.Network:
                case SupabaseErrorKind.Server:
                case SupabaseErrorKind.RateLimited:
                    return AuthResult.Fail(AuthErrorMessages.For(result.Error));
                case SupabaseErrorKind.SessionExpired:
                    recovery = null;
                    return AuthResult.Restart("Your reset session has expired. Please request a new code.");
                default:
                    Debug.LogWarning($"[SupabaseAuthService] Password update refused: {result.Error.Kind} (HTTP {result.Error.Status}, code '{result.Error.Code}').");
                    if (recovery == null || !recovery.IsUsable)
                    {
                        recovery = null;
                        return AuthResult.Restart("Your reset session has expired. Please request a new code.");
                    }
                    return AuthResult.Fail("Couldn't change your password. Please try again.");
            }
        }

        public async Task CancelPasswordResetAsync()
        {
            var pending = recovery;
            recovery = null;
            if (pending != null) await client.Auth.DiscardRecoveryAsync(pending);
        }

        public async Task<bool> RestoreSessionAsync()
        {
            bool signedIn = await client.Auth.RestoreSessionAsync();
            if (signedIn) await SyncProfileAsync(null);
            return signedIn;
        }

        public string PendingConfirmationEmail => client.Auth.PendingSignupEmail;

        public async Task<AuthResult> ResendConfirmationAsync(string email)
        {
            var result = await client.Auth.ResendSignupConfirmationAsync(email);
            if (result.Success) return AuthResult.Ok();

            // Supabase allows one email per address per minute by default and answers e.g.
            // "For security purposes, you can only request this after 37 seconds." Pass the wait on to the screen.
            int wait = result.Error.Kind == SupabaseErrorKind.RateLimited ? ParseRetryAfterSeconds(result.Error.Message) : 0;
            return wait > 0
                ? AuthResult.RateLimited(Loc.T("Please wait {0} seconds before requesting another code.", wait), wait)
                : Fail(result.Error);
        }

        private static int ParseRetryAfterSeconds(string message)
        {
            if (string.IsNullOrEmpty(message)) return 0;
            var match = Regex.Match(message, @"after (\d+) seconds?");
            return match.Success && int.TryParse(match.Groups[1].Value, out int seconds) ? seconds : 0;
        }

        public async Task<ConfirmationOutcome> CompleteEmailConfirmationAsync(AuthCallbackLink link)
        {
            if (link == null) return new ConfirmationOutcome(ConfirmationOutcomeKind.LinkInvalid, InvalidLinkMessage);

            if (link.HasError)
            {
                Debug.LogWarning($"[SupabaseAuthService] Confirmation link returned an error ({link.ErrorCode ?? link.Error}).");
                return new ConfirmationOutcome(ConfirmationOutcomeKind.LinkInvalid, InvalidLinkMessage);
            }

            SupabaseResult<SupabaseSession> result;
            if (link.HasCode) result = await client.Auth.ExchangeCodeForSessionAsync(link.Code);
            else if (link.HasTokens) result = await client.Auth.SetSessionFromConfirmationTokensAsync(link.AccessToken, link.RefreshToken, link.ExpiresAt, link.ExpiresIn);
            else return new ConfirmationOutcome(ConfirmationOutcomeKind.LinkInvalid, InvalidLinkMessage);

            if (result.Success)
            {
                await SyncProfileAsync(null);
                return new ConfirmationOutcome(ConfirmationOutcomeKind.SignedIn, "Email verified! Your account is ready.");
            }

            switch (result.Error.Kind)
            {
                case SupabaseErrorKind.Network:
                case SupabaseErrorKind.Server:
                case SupabaseErrorKind.RateLimited:
                    return new ConfirmationOutcome(ConfirmationOutcomeKind.Retryable, AuthErrorMessages.For(result.Error));
                case SupabaseErrorKind.NotSignedIn:
                    return new ConfirmationOutcome(ConfirmationOutcomeKind.LogInManually,
                        "This phone can't finish signing you in automatically. If you've confirmed your email, log in with your email and password.");
                default:
                    Debug.LogWarning($"[SupabaseAuthService] Couldn't complete email confirmation: {result.Error.Kind} (HTTP {result.Error.Status}, code '{result.Error.Code}').");
                    return new ConfirmationOutcome(ConfirmationOutcomeKind.LinkInvalid, InvalidLinkMessage);
            }
        }

        public async Task<ConfirmationOutcome> VerifyEmailCodeAsync(string email, string code)
        {
            code = code?.Trim().Replace(" ", "");
            if (string.IsNullOrEmpty(code) || code.Length < 6 || code.Length > 10 || !IsDigits(code))
                return new ConfirmationOutcome(ConfirmationOutcomeKind.LinkInvalid, "Enter the code from the email (digits only).");

            var result = await client.Auth.VerifySignupCodeAsync(email, code);
            if (result.Success)
            {
                await SyncProfileAsync(null);
                return new ConfirmationOutcome(ConfirmationOutcomeKind.SignedIn, "Email verified! Your account is ready.");
            }

            switch (result.Error.Kind)
            {
                case SupabaseErrorKind.Network:
                case SupabaseErrorKind.Server:
                case SupabaseErrorKind.RateLimited:
                    return new ConfirmationOutcome(ConfirmationOutcomeKind.Retryable, AuthErrorMessages.For(result.Error));
                default:
                    Debug.LogWarning($"[SupabaseAuthService] Code verification refused: {result.Error.Kind} (HTTP {result.Error.Status}, code '{result.Error.Code}').");
                    return new ConfirmationOutcome(ConfirmationOutcomeKind.LinkInvalid,
                        "That code is wrong or has expired. Check the newest email, or send a new code.");
            }
        }

        private static bool IsDigits(string text)
        {
            foreach (char c in text) if (c < '0' || c > '9') return false;
            return true;
        }

        private const string InvalidLinkMessage =
            "This verification link has expired or was already used. Send a new one, or log in if you've already confirmed your email.";

        public async Task SignOutAsync()
        {
            CurrentProfile = null;
            await client.Auth.SignOutAsync();
        }

        private async Task SyncProfileAsync(string nameHint)
        {
            var session = client.Auth.CurrentSession;
            if (session == null) return;

            var result = await profiles.EnsureAsync(session.userId, nameHint ?? session.name);
            if (result.Success && result.Value != null)
            {
                CurrentProfile = new UserProfile(session.email, result.Value);
                return;
            }
            if (result.Success)
            {
                CurrentProfile = null;
                Debug.LogWarning("[SupabaseAuthService] The profile isn't visible to this user. " +
                                 "Check the profiles RLS policies (Supabase/00_inspect_profiles.sql).");
                return;
            }

            CurrentProfile = null;
            string hint = result.Error.Kind == SupabaseErrorKind.PermissionDenied
                ? " Profiles are created by the database trigger public.handle_new_user(); the app can't insert them. " +
                  "Check the trigger and policies with Supabase/00_inspect_profiles.sql."
                : " Compare the live profiles table with Supabase/00_inspect_profiles.sql output.";
            Debug.LogWarning($"[SupabaseAuthService] Couldn't load or create the user's profile: {result.Error}.{hint}");
        }

        private static AuthResult Fail(SupabaseError error)
        {
            if (error.Kind == SupabaseErrorKind.Unknown || error.Kind == SupabaseErrorKind.Server)
                Debug.LogWarning($"[SupabaseAuthService] {error}");
            return AuthResult.Fail(AuthErrorMessages.For(error));
        }
    }
}
