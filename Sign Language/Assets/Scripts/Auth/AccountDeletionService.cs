using System;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Auth
{
    public enum AccountDeletionResult
    {
        Deleted,
        WrongPassword,
        SessionExpired,
        ReauthenticationRequired,
        NotAvailable,
        Network,
        Failed,
    }

    public readonly struct AccountDeletionOutcome
    {
        public AccountDeletionResult Result { get; }
        public string Message { get; }

        public AccountDeletionOutcome(AccountDeletionResult result, string message)
        {
            Result = result;
            Message = message;
        }
    }

    /// <summary>
    /// Permanently deletes the signed-in account:
    ///  1. Re-authenticates with the CURRENT password through Supabase Auth (the password goes nowhere else).
    ///     This yields a fresh access token whose signed "amr" claim records a password login made just now.
    ///  2. Calls the delete-account Edge Function with that fresh token only (no user id, no password).
    ///     The function verifies the token with Supabase Auth, requires the password login to be under
    ///     5 minutes old, deletes the avatar files, the user's rows, and finally the Supabase Auth user.
    ///  3. Only when the server confirms: forgets the session and all local account state.
    /// Never reports success unless the server said the account is gone (or a follow-up check proves it).
    /// </summary>
    public static class AccountDeletionService
    {
        public const string FunctionName = "delete-account";

        [Serializable] private class FunctionResponse { public bool deleted; public string error; }

        private static bool running;

        public static async Task<AccountDeletionOutcome> DeleteAccountAsync(string password)
        {
            if (running) return new AccountDeletionOutcome(AccountDeletionResult.Failed, "Your account is already being deleted.");
            var client = SupabaseClient.Shared;
            if (client == null || AuthServices.Current == null)
                return new AccountDeletionOutcome(AccountDeletionResult.NotAvailable, "Accounts aren't connected in this build.");
            if (string.IsNullOrEmpty(password))
                return new AccountDeletionOutcome(AccountDeletionResult.WrongPassword, "Enter your current password.");

            running = true;
            SupabaseSession fresh = null;
            bool deleted = false;
            try
            {
                var reauth = await client.Auth.ReauthenticateWithPasswordAsync(password);
                password = null;
                if (!reauth.Success) return ForReauthError(reauth.Error);
                fresh = reauth.Value;

                var response = await client.InvokeFunctionAsync(FunctionName, "{}", fresh.accessToken);
                FunctionResponse body = Parse(response.Body);

                if (response.IsSuccess && body != null && body.deleted)
                {
                    deleted = true;
                }
                else if (response.IsNetworkError || response.Status == 0)
                {
                    deleted = await IsAccountGoneAsync(client, fresh.accessToken);
                    if (!deleted)
                        return new AccountDeletionOutcome(AccountDeletionResult.Network,
                            "Can't reach the server, so your account was not confirmed as deleted. Check your connection and try again.");
                }
                else
                {
                    return ForServerError(response.Status, body?.error);
                }

                Debug.Log("[AccountDeletion] The server confirmed the account was deleted.");
                await AuthServices.Current.SignOutAsync();
                client.Auth.ForgetLocalAccount();
                Profile.AvatarService.ClearCache();
                Core.ProfileNavigation.Reset();
                return new AccountDeletionOutcome(AccountDeletionResult.Deleted, "Your account has been deleted successfully.");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return new AccountDeletionOutcome(AccountDeletionResult.Failed, "Something went wrong. Your account was not deleted. Please try again.");
            }
            finally
            {
                if (fresh != null && !deleted) await client.Auth.RevokeSessionTokenAsync(fresh.accessToken);
                running = false;
            }
        }

        /// <summary>
        /// SECURITY TEST ONLY (Editor menu, disposable accounts): calls delete-account with the CURRENT session
        /// token and no fresh password. A correct server answers 403 "reauthentication_required".
        /// Returns the HTTP status and whether the server refused for that reason.
        /// </summary>
        public static async Task<(long status, bool refusedForReauth)> ProbeWithoutReauthenticationAsync()
        {
            var client = SupabaseClient.Shared;
            string token = client != null ? await client.Auth.GetAccessTokenAsync() : null;
            if (string.IsNullOrEmpty(token)) return (0, false);
            var response = await client.InvokeFunctionAsync(FunctionName, "{}", token);
            var body = Parse(response.Body);
            return (response.Status, response.Status == 403 && body?.error == "reauthentication_required");
        }

        private static AccountDeletionOutcome ForReauthError(SupabaseError error)
        {
            switch (error.Kind)
            {
                case SupabaseErrorKind.InvalidCredentials:
                    return new AccountDeletionOutcome(AccountDeletionResult.WrongPassword, "Incorrect password. Please try again.");
                case SupabaseErrorKind.NotSignedIn:
                case SupabaseErrorKind.SessionExpired:
                    return new AccountDeletionOutcome(AccountDeletionResult.SessionExpired, "Your session has expired. Please log in again.");
                case SupabaseErrorKind.Network:
                    return new AccountDeletionOutcome(AccountDeletionResult.Network, "Can't reach the server. Check your connection and try again.");
                case SupabaseErrorKind.RateLimited:
                    return new AccountDeletionOutcome(AccountDeletionResult.Failed, "Too many attempts. Please wait a minute and try again.");
                case SupabaseErrorKind.InvalidInput:
                    return new AccountDeletionOutcome(AccountDeletionResult.Failed,
                        "This account can't confirm a password. Contact support to delete it.");
                default:
                    Debug.LogWarning($"[AccountDeletion] Password check failed: {error.Kind} (HTTP {error.Status}).");
                    return new AccountDeletionOutcome(AccountDeletionResult.Failed, "We couldn't verify your password. Please try again.");
            }
        }

        private static AccountDeletionOutcome ForServerError(long status, string code)
        {
            Debug.LogWarning($"[AccountDeletion] Server refused or failed: HTTP {status}, '{code ?? "-"}'.");
            switch (code)
            {
                case "reauthentication_required":
                    return new AccountDeletionOutcome(AccountDeletionResult.ReauthenticationRequired,
                        "Please enter your password again to confirm. Your account was not deleted.");
                case "not_authenticated":
                    return new AccountDeletionOutcome(AccountDeletionResult.SessionExpired, "Your session has expired. Please log in again.");
                case "auth_delete_failed":
                    return new AccountDeletionOutcome(AccountDeletionResult.Failed,
                        "Your learning data was removed, but your sign-in account couldn't be deleted yet. Please try again.");
            }
            if (status == 404 && code == null)
                return new AccountDeletionOutcome(AccountDeletionResult.NotAvailable,
                    "Account deletion isn't available yet. Your account was not deleted.");
            return new AccountDeletionOutcome(AccountDeletionResult.Failed, "We couldn't delete your account, so it still exists. Please try again.");
        }

        /// <summary>
        /// After an interrupted request: the account is gone only if Supabase Auth now says the token's user
        /// doesn't exist. Anything else (still exists, still offline, unclear) counts as NOT deleted.
        /// </summary>
        private static async Task<bool> IsAccountGoneAsync(SupabaseClient client, string accessToken)
        {
            var check = await client.SendAsync("GET", "/auth/v1/user", null, accessToken);
            if (check.IsSuccess || check.IsNetworkError) return false;
            return check.Body != null && check.Body.Contains("user_not_found");
        }

        private static FunctionResponse Parse(string json)
        {
            if (string.IsNullOrEmpty(json) || json[0] != '{') return null;
            try { return JsonUtility.FromJson<FunctionResponse>(json); }
            catch (ArgumentException) { return null; }
        }
    }
}
