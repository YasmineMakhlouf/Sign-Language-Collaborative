using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Supabase.Storage;
using UnityEngine;

namespace SawtakBeidak.Supabase
{
    /// <summary>The signed-in user's session. Persisted only through ISecureStorage (never PlayerPrefs).</summary>
    [Serializable]
    public class SupabaseSession
    {
        public string accessToken;
        public string refreshToken;
        public long expiresAt;
        public string userId;
        public string email;
        public string name;

        public bool ExpiresWithin(int seconds) =>
            DateTimeOffset.UtcNow.ToUnixTimeSeconds() + seconds >= expiresAt;
    }

    public sealed class SignUpOutcome
    {
        public SupabaseSession Session { get; }
        public string Email { get; }
        public bool NeedsEmailConfirmation => Session == null;

        public SignUpOutcome(SupabaseSession session, string email)
        {
            Session = session;
            Email = email;
        }
    }

    public sealed class PasswordRecovery
    {
        internal SupabaseSession Session { get; private set; }

        internal PasswordRecovery(SupabaseSession session) => Session = session;

        public bool IsUsable => Session != null;
        public string Email => Session?.email;

        internal void Replace(SupabaseSession session) => Session = session;
        internal void Consume() => Session = null;
    }

    /// <summary>
    /// Supabase Auth (email + password) with session persistence, restoration, refresh and sign-out.
    ///
    /// Email confirmation uses PKCE: sign-up sends a code_challenge and the redirect deep link
    /// (<see cref="SupabaseSettings.AuthRedirectUrl"/>). The matching code_verifier is kept only in secure storage
    /// on this device. The confirmation link returns to the app with a one-time code that is useless without the
    /// verifier, so a link (or another app claiming the same URL scheme) can't sign anyone in by itself.
    /// </summary>
    public sealed class SupabaseAuth
    {
        private const string SessionStorageKey = "supabase.session";
        private const string PendingSignupKey = "supabase.pending_signup";
        private const int RefreshMarginSeconds = 60;

        private readonly SupabaseClient client;
        private readonly ISecureStorage storage;
        private Task<SupabaseResult<SupabaseSession>> refreshInFlight;

        public SupabaseSession CurrentSession { get; private set; }
        public bool IsSignedIn => CurrentSession != null;

        public event Action<SupabaseSession> SessionChanged;

        public event Func<string, Task> BeforeSignOut;

        private const int BeforeSignOutBudgetSeconds = 5;

        internal SupabaseAuth(SupabaseClient client, ISecureStorage storage)
        {
            this.client = client;
            this.storage = storage;
        }

        [Serializable] private class PasswordRequest { public string email; public string password; }
        [Serializable]
        private class SignUpRequest
        {
            public string email;
            public string password;
            public SignUpData data;
            public string code_challenge;
            public string code_challenge_method;
        }

        [Serializable] private class ResendRequest { public string type; public string email; public string code_challenge; public string code_challenge_method; }
        [Serializable] private class PkceRequest { public string auth_code; public string code_verifier; }
        [Serializable] private class VerifyOtpRequest { public string type; public string email; public string token; }

        /// <summary>A sign-up waiting for email confirmation on this device. Stored only in secure storage.</summary>
        [Serializable] private class PendingSignup { public string email; public string codeVerifier; public long createdAt; }
        [Serializable] private class SignUpData { public string display_name; public string language; }
        [Serializable] private class LanguageData { public string language; }
        [Serializable] private class UpdateUserDataRequest { public LanguageData data; }

        private static string PreferredLanguage => Localization.Loc.IsArabic ? "ar" : "en";

        public async Task<bool> UpdatePreferredLanguageAsync(string language)
        {
            if (language != "ar" && language != "en") return false;
            try
            {
                string token = await GetAccessTokenAsync();
                if (string.IsNullOrEmpty(token)) return false;
                string body = JsonUtility.ToJson(new UpdateUserDataRequest { data = new LanguageData { language = language } });
                var response = await client.SendAsync("PUT", "/auth/v1/user", body, token);
                if (!response.IsSuccess) Debug.LogWarning("[Auth] Couldn't save the preferred language for emails.");
                return response.IsSuccess;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Auth] Couldn't save the preferred language for emails: " + e.GetType().Name);
                return false;
            }
        }
        [Serializable] private class RefreshRequest { public string refresh_token; }
        [Serializable] private class EmailRequest { public string email; }
        [Serializable] private class UpdatePasswordRequest { public string password; }
        [Serializable] private class UserMetadata { public string name; public string display_name; }
        [Serializable] private class UserDto { public string id; public string email; public UserMetadata user_metadata; }

        [Serializable]
        private class AuthResponse
        {
            public string access_token;
            public string refresh_token;
            public long expires_in;
            public long expires_at;
            public UserDto user;
            public string id;
            public string email;
        }

        public async Task<SupabaseResult<SupabaseSession>> SignInWithPasswordAsync(string email, string password)
        {
            string body = JsonUtility.ToJson(new PasswordRequest { email = email, password = password });
            var response = await client.SendAsync("POST", "/auth/v1/token?grant_type=password", body);
            if (!response.IsSuccess)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseError.FromAuthResponse(response));

            var session = ParseSession(response.Body);
            if (session == null)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.Unknown, "Unexpected sign-in response.");

            if (SameEmail(PendingSignupEmail, email)) RemovePending();
            SetSession(session);
            return SupabaseResult<SupabaseSession>.Ok(session);
        }

        public async Task<SupabaseResult<SignUpOutcome>> SignUpAsync(string email, string password, string name)
        {
            var pending = NewPendingSignup(email);
            string body = JsonUtility.ToJson(new SignUpRequest
            {
                email = email,
                password = password,
                data = new SignUpData { display_name = name, language = PreferredLanguage },
                code_challenge = pending != null ? Pkce.Challenge(pending.codeVerifier) : null,
                code_challenge_method = pending != null ? "s256" : null,
            });
            var response = await client.SendAsync("POST", "/auth/v1/signup" + RedirectQuery(), body);
            if (!response.IsSuccess)
            {
                RemovePending();
                return SupabaseResult<SignUpOutcome>.Fail(SupabaseError.FromAuthResponse(response));
            }

            if (response.Body != null && response.Body.Replace(" ", "").Contains("\"identities\":[]"))
                return SupabaseResult<SignUpOutcome>.Fail(SupabaseErrorKind.UserAlreadyExists, "Empty identities.");

            var session = ParseSession(response.Body);
            if (session != null)
            {
                RemovePending();
                SetSession(session);
            }
            return SupabaseResult<SignUpOutcome>.Ok(new SignUpOutcome(session, email));
        }

        /// <summary>
        /// Checks the current user's password with Supabase Auth (password grant) and returns the resulting FRESH
        /// session WITHOUT storing it or replacing the current one. Its access token carries an "amr" claim with
        /// method "password" and the time it happened, which a server can verify to require recent
        /// re-authentication. Fails with InvalidCredentials for a wrong password, and refuses (revoking the new
        /// session) if Supabase returns a different user than the one signed in.
        /// The password is sent only to Supabase Auth and is never stored or logged.
        /// </summary>
        public async Task<SupabaseResult<SupabaseSession>> ReauthenticateWithPasswordAsync(string password)
        {
            var current = CurrentSession;
            if (current == null) return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.NotSignedIn);
            if (string.IsNullOrEmpty(current.email))
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.InvalidInput, "This account has no email/password sign-in.");
            if (string.IsNullOrEmpty(password)) return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.InvalidCredentials);

            string body = JsonUtility.ToJson(new PasswordRequest { email = current.email, password = password });
            var response = await client.SendAsync("POST", "/auth/v1/token?grant_type=password", body);
            body = null;
            if (!response.IsSuccess)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseError.FromAuthResponse(response));

            var fresh = ParseSession(response.Body);
            if (fresh == null)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.Unknown, "Unexpected re-authentication response.");

            if (fresh.userId != current.userId || CurrentSession == null || CurrentSession.userId != current.userId)
            {
                await RevokeSessionTokenAsync(fresh.accessToken);
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.PermissionDenied, "Re-authenticated user doesn't match the signed-in user.");
            }
            return SupabaseResult<SupabaseSession>.Ok(fresh);
        }

        public async Task RevokeSessionTokenAsync(string accessToken)
        {
            if (string.IsNullOrEmpty(accessToken)) return;
            try { await client.SendAsync("POST", "/auth/v1/logout?scope=local", "{}", accessToken); }
            catch (Exception) {  }
        }

        public void ForgetLocalAccount()
        {
            RemovePending();
            ClearSession();
        }

        public string PendingSignupEmail => LoadPending()?.email;

        public async Task<SupabaseResult<bool>> ResendSignupConfirmationAsync(string email)
        {
            var pending = LoadPending();
            if (pending == null || !SameEmail(pending.email, email)) pending = NewPendingSignup(email);

            string body = JsonUtility.ToJson(new ResendRequest
            {
                type = "signup",
                email = email,
                code_challenge = pending != null ? Pkce.Challenge(pending.codeVerifier) : null,
                code_challenge_method = pending != null ? "s256" : null,
            });
            var response = await client.SendAsync("POST", "/auth/v1/resend" + RedirectQuery(), body);
            return response.IsSuccess
                ? SupabaseResult<bool>.Ok(true)
                : SupabaseResult<bool>.Fail(SupabaseError.FromAuthResponse(response));
        }

        public async Task<SupabaseResult<SupabaseSession>> ExchangeCodeForSessionAsync(string authCode)
        {
            var pending = LoadPending();
            if (pending == null || string.IsNullOrEmpty(pending.codeVerifier))
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.NotSignedIn, "No sign-up is waiting for confirmation on this device.");
            if (string.IsNullOrEmpty(authCode))
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.InvalidInput, "Missing code.");

            string body = JsonUtility.ToJson(new PkceRequest { auth_code = authCode, code_verifier = pending.codeVerifier });
            var response = await client.SendAsync("POST", "/auth/v1/token?grant_type=pkce", body);
            if (!response.IsSuccess)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseError.FromAuthResponse(response));

            var session = ParseSession(response.Body);
            if (session == null)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.Unknown, "Unexpected code exchange response.");

            RemovePending();
            SetSession(session);
            return SupabaseResult<SupabaseSession>.Ok(session);
        }

        /// <summary>
        /// Confirms a sign-up with the code from the confirmation email (template variable {{ .Token }}), so the
        /// email can be read on ANY device. Supabase checks the code against that email (expiry, single use,
        /// rate limits) and only then returns a session, which is stored. A wrong or expired code signs nobody in.
        /// </summary>
        public async Task<SupabaseResult<SupabaseSession>> VerifySignupCodeAsync(string email, string code)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code))
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.InvalidInput, "Missing email or code.");

            string body = JsonUtility.ToJson(new VerifyOtpRequest { type = "signup", email = email.Trim(), token = code.Trim() });
            var response = await client.SendAsync("POST", "/auth/v1/verify", body);
            body = null;
            if (!response.IsSuccess)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseError.FromAuthResponse(response));

            var session = ParseSession(response.Body);
            if (session == null)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.Unknown, "Unexpected verification response.");
            if (!SameEmail(session.email, email))
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.PermissionDenied, "The code belongs to a different account.");

            if (SameEmail(PendingSignupEmail, email)) RemovePending();
            SetSession(session);
            return SupabaseResult<SupabaseSession>.Ok(session);
        }

        /// <summary>
        /// Fallback for links that return tokens directly (implicit flow, e.g. a link sent before this version).
        /// The tokens are only accepted when the server confirms them (GET /auth/v1/user) AND they belong to the
        /// email that signed up on this device, so a crafted link can't silently sign the user into another account.
        /// </summary>
        public async Task<SupabaseResult<SupabaseSession>> SetSessionFromConfirmationTokensAsync(string accessToken, string refreshToken,
            long expiresAt, long expiresIn)
        {
            var pending = LoadPending();
            if (pending == null)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.NotSignedIn, "No sign-up is waiting for confirmation on this device.");
            if (string.IsNullOrEmpty(accessToken) || string.IsNullOrEmpty(refreshToken))
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.InvalidInput, "Missing tokens.");

            var response = await client.SendAsync("GET", "/auth/v1/user", null, accessToken);
            if (!response.IsSuccess)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseError.FromAuthResponse(response));

            UserDto user;
            try { user = JsonUtility.FromJson<UserDto>(response.Body); }
            catch (ArgumentException) { user = null; }
            if (user == null || string.IsNullOrEmpty(user.id))
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.Unknown, "Unexpected user response.");
            if (!SameEmail(user.email, pending.email))
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.PermissionDenied, "The link belongs to a different account.");

            var session = new SupabaseSession
            {
                accessToken = accessToken,
                refreshToken = refreshToken,
                expiresAt = expiresAt > 0 ? expiresAt : DateTimeOffset.UtcNow.ToUnixTimeSeconds() + Math.Max(expiresIn, 60),
                userId = user.id,
                email = user.email,
                name = FirstNonEmpty(user.user_metadata?.display_name, user.user_metadata?.name),
            };
            RemovePending();
            SetSession(session);
            return SupabaseResult<SupabaseSession>.Ok(session);
        }

        public async Task<SupabaseResult<bool>> SendPasswordResetAsync(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return SupabaseResult<bool>.Fail(SupabaseErrorKind.InvalidInput, "Missing email.");
            string body = JsonUtility.ToJson(new EmailRequest { email = email.Trim() });
            var response = await client.SendAsync("POST", "/auth/v1/recover", body);
            return response.IsSuccess
                ? SupabaseResult<bool>.Ok(true)
                : SupabaseResult<bool>.Fail(SupabaseError.FromAuthResponse(response));
        }

        public async Task<SupabaseResult<PasswordRecovery>> VerifyRecoveryCodeAsync(string email, string code)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code))
                return SupabaseResult<PasswordRecovery>.Fail(SupabaseErrorKind.InvalidInput, "Missing email or code.");

            string body = JsonUtility.ToJson(new VerifyOtpRequest { type = "recovery", email = email.Trim(), token = code.Trim() });
            var response = await client.SendAsync("POST", "/auth/v1/verify", body);
            body = null;
            if (!response.IsSuccess)
                return SupabaseResult<PasswordRecovery>.Fail(SupabaseError.FromAuthResponse(response));

            var session = ParseSession(response.Body);
            if (session == null)
                return SupabaseResult<PasswordRecovery>.Fail(SupabaseErrorKind.Unknown, "Unexpected verification response.");
            if (!SameEmail(session.email, email))
            {
                await RevokeSessionTokenAsync(session.accessToken);
                return SupabaseResult<PasswordRecovery>.Fail(SupabaseErrorKind.PermissionDenied, "The code belongs to a different account.");
            }
            return SupabaseResult<PasswordRecovery>.Ok(new PasswordRecovery(session));
        }

        public async Task<SupabaseResult<bool>> UpdatePasswordWithRecoveryAsync(PasswordRecovery recovery, string newPassword)
        {
            if (recovery == null || !recovery.IsUsable)
                return SupabaseResult<bool>.Fail(SupabaseErrorKind.SessionExpired, "No verified password reset.");
            if (string.IsNullOrEmpty(newPassword))
                return SupabaseResult<bool>.Fail(SupabaseErrorKind.InvalidInput, "Missing password.");

            if (recovery.Session.ExpiresWithin(RefreshMarginSeconds))
            {
                var refreshed = await RefreshRecoveryAsync(recovery);
                if (!refreshed.Success) return SupabaseResult<bool>.Fail(refreshed.Error);
            }

            string body = JsonUtility.ToJson(new UpdatePasswordRequest { password = newPassword });
            var response = await client.SendAsync("PUT", "/auth/v1/user", body, recovery.Session.accessToken);
            body = null;
            if (!response.IsSuccess)
                return SupabaseResult<bool>.Fail(SupabaseError.FromAuthResponse(response));

            string token = recovery.Session.accessToken;
            string userId = recovery.Session.userId;
            recovery.Consume();
            try { await client.SendAsync("POST", "/auth/v1/logout?scope=global", "{}", token); }
            catch (Exception) { }
            if (CurrentSession != null && CurrentSession.userId == userId) ClearSession();
            return SupabaseResult<bool>.Ok(true);
        }

        public async Task DiscardRecoveryAsync(PasswordRecovery recovery)
        {
            if (recovery == null || !recovery.IsUsable) return;
            string token = recovery.Session.accessToken;
            recovery.Consume();
            await RevokeSessionTokenAsync(token);
        }

        private async Task<SupabaseResult<bool>> RefreshRecoveryAsync(PasswordRecovery recovery)
        {
            string body = JsonUtility.ToJson(new RefreshRequest { refresh_token = recovery.Session.refreshToken });
            var response = await client.SendAsync("POST", "/auth/v1/token?grant_type=refresh_token", body);
            if (!response.IsSuccess)
            {
                var error = SupabaseError.FromAuthResponse(response);
                if (error.Kind != SupabaseErrorKind.Network && error.Kind != SupabaseErrorKind.Server && error.Kind != SupabaseErrorKind.RateLimited)
                    recovery.Consume();
                return SupabaseResult<bool>.Fail(error);
            }
            var session = ParseSession(response.Body);
            if (session == null || session.userId != recovery.Session.userId)
                return SupabaseResult<bool>.Fail(SupabaseErrorKind.Unknown, "Unexpected refresh response.");
            recovery.Replace(session);
            return SupabaseResult<bool>.Ok(true);
        }

        public async Task<bool> RestoreSessionAsync()
        {
            var saved = LoadSavedSession();
            if (saved == null) return false;

            CurrentSession = saved;
            if (!saved.ExpiresWithin(RefreshMarginSeconds))
            {
                SessionChanged?.Invoke(saved);
                return true;
            }

            var refreshed = await RefreshSessionAsync();
            if (refreshed.Success) return true;

            if (refreshed.Error.Kind == SupabaseErrorKind.Network || refreshed.Error.Kind == SupabaseErrorKind.Server)
                return true;

            ClearSession();
            return false;
        }

        public async Task<string> GetAccessTokenAsync()
        {
            var session = CurrentSession;
            if (session == null) return null;
            if (!session.ExpiresWithin(RefreshMarginSeconds)) return session.accessToken;

            var refreshed = await RefreshSessionAsync();
            return refreshed.Success ? refreshed.Value.accessToken : CurrentSession?.accessToken;
        }

        /// <summary>Exchanges the refresh token for a new session. Concurrent callers share one request.</summary>
        public Task<SupabaseResult<SupabaseSession>> RefreshSessionAsync()
        {
            if (refreshInFlight != null && !refreshInFlight.IsCompleted) return refreshInFlight;
            refreshInFlight = RefreshCoreAsync();
            return refreshInFlight;
        }

        public async Task SignOutAsync()
        {
            if (CurrentSession != null && BeforeSignOut != null) await RunBeforeSignOutAsync();
            string token = CurrentSession?.accessToken;
            ClearSession();
            if (string.IsNullOrEmpty(token)) return;

            var response = await client.SendAsync("POST", "/auth/v1/logout?scope=local", "{}", token);
            if (!response.IsSuccess && response.Status != 401 && response.Status != 403 && response.Status != 404)
                Debug.LogWarning($"[SupabaseAuth] Server sign-out failed (HTTP {response.Status}); local session was cleared.");
        }

        private async Task RunBeforeSignOutAsync()
        {
            var budget = Task.Delay(TimeSpan.FromSeconds(BeforeSignOutBudgetSeconds));
            try
            {
                var tokenTask = GetAccessTokenAsync();
                if (await Task.WhenAny(tokenTask, budget) != tokenTask) return;
                string token = tokenTask.Result ?? CurrentSession?.accessToken;
                if (string.IsNullOrEmpty(token)) return;

                var steps = new System.Collections.Generic.List<Task>();
                foreach (Func<string, Task> step in BeforeSignOut.GetInvocationList())
                {
                    try { steps.Add(step(token)); }
                    catch (Exception e) { Debug.LogWarning("[SupabaseAuth] A sign-out step failed: " + e.GetType().Name); }
                }
                var all = Task.WhenAll(steps);
                if (await Task.WhenAny(all, budget) != all) Debug.LogWarning("[SupabaseAuth] Sign-out steps didn't finish in time; signing out anyway.");
                else if (all.IsFaulted) Debug.LogWarning("[SupabaseAuth] A sign-out step failed: " + all.Exception?.InnerException?.GetType().Name);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SupabaseAuth] Sign-out steps failed: " + e.GetType().Name);
            }
        }

        private async Task<SupabaseResult<SupabaseSession>> RefreshCoreAsync()
        {
            string refreshToken = CurrentSession?.refreshToken;
            if (string.IsNullOrEmpty(refreshToken))
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.NotSignedIn);

            string body = JsonUtility.ToJson(new RefreshRequest { refresh_token = refreshToken });
            var response = await client.SendAsync("POST", "/auth/v1/token?grant_type=refresh_token", body);
            if (!response.IsSuccess)
            {
                var error = SupabaseError.FromAuthResponse(response);
                if (error.Kind != SupabaseErrorKind.Network && error.Kind != SupabaseErrorKind.Server &&
                    error.Kind != SupabaseErrorKind.RateLimited)
                    ClearSession();
                return SupabaseResult<SupabaseSession>.Fail(error);
            }

            var session = ParseSession(response.Body);
            if (session == null)
                return SupabaseResult<SupabaseSession>.Fail(SupabaseErrorKind.Unknown, "Unexpected refresh response.");

            SetSession(session);
            return SupabaseResult<SupabaseSession>.Ok(session);
        }

        private static SupabaseSession ParseSession(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            AuthResponse dto;
            try { dto = JsonUtility.FromJson<AuthResponse>(json); }
            catch (ArgumentException) { return null; }

            if (dto == null || string.IsNullOrEmpty(dto.access_token) || string.IsNullOrEmpty(dto.refresh_token) ||
                dto.user == null || string.IsNullOrEmpty(dto.user.id))
                return null;

            long expiresAt = dto.expires_at > 0
                ? dto.expires_at
                : DateTimeOffset.UtcNow.ToUnixTimeSeconds() + Math.Max(dto.expires_in, 60);

            return new SupabaseSession
            {
                accessToken = dto.access_token,
                refreshToken = dto.refresh_token,
                expiresAt = expiresAt,
                userId = dto.user.id,
                email = dto.user.email,
                name = FirstNonEmpty(dto.user.user_metadata?.display_name, dto.user.user_metadata?.name),
            };
        }

        private static string FirstNonEmpty(string a, string b) => string.IsNullOrWhiteSpace(a) ? b : a;

        private void SetSession(SupabaseSession session)
        {
            CurrentSession = session;
            try
            {
                storage.Set(SessionStorageKey, JsonUtility.ToJson(session));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SupabaseAuth] Couldn't save the session securely: {e.Message}");
            }
            SessionChanged?.Invoke(session);
        }

        private SupabaseSession LoadSavedSession()
        {
            try
            {
                string json = storage.Get(SessionStorageKey);
                if (string.IsNullOrEmpty(json)) return null;
                var session = JsonUtility.FromJson<SupabaseSession>(json);
                return string.IsNullOrEmpty(session?.refreshToken) || string.IsNullOrEmpty(session.userId) ? null : session;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SupabaseAuth] Couldn't read the saved session: {e.Message}");
                return null;
            }
        }

        private string RedirectQuery() => "?redirect_to=" + Uri.EscapeDataString(client.Settings.AuthRedirectUrl);

        private static bool SameEmail(string a, string b) =>
            !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

        private PendingSignup NewPendingSignup(string email)
        {
            var pending = new PendingSignup { email = email, codeVerifier = Pkce.CreateVerifier(), createdAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
            try
            {
                storage.Set(PendingSignupKey, JsonUtility.ToJson(pending));
                return pending;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SupabaseAuth] Couldn't store the pending sign-up securely: {e.Message}");
                return null;
            }
        }

        private PendingSignup LoadPending()
        {
            try
            {
                string json = storage.Get(PendingSignupKey);
                return string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<PendingSignup>(json);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void RemovePending()
        {
            try { storage.Remove(PendingSignupKey); }
            catch (Exception e) { Debug.LogWarning($"[SupabaseAuth] Couldn't delete the pending sign-up: {e.Message}"); }
        }

        private static class Pkce
        {
            public static string CreateVerifier()
            {
                var bytes = new byte[32];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
                return Base64Url(bytes);
            }

            public static string Challenge(string verifier)
            {
                using (var sha = SHA256.Create())
                    return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
            }

            private static string Base64Url(byte[] bytes) =>
                Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private void ClearSession()
        {
            bool hadSession = CurrentSession != null;
            CurrentSession = null;
            try { storage.Remove(SessionStorageKey); }
            catch (Exception e) { Debug.LogWarning($"[SupabaseAuth] Couldn't delete the saved session: {e.Message}"); }
            if (hadSession) SessionChanged?.Invoke(null);
        }
    }
}
