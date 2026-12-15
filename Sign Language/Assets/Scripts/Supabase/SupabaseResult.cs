using System;
using UnityEngine;

namespace SawtakBeidak.Supabase
{
    public enum SupabaseErrorKind
    {
        Unknown,
        NotConfigured,
        NotSignedIn,
        Network,
        Server,
        RateLimited,
        InvalidCredentials,
        EmailNotConfirmed,
        UserAlreadyExists,
        WeakPassword,
        InvalidEmail,
        SignupDisabled,
        SessionExpired,
        PermissionDenied, // Usually a missing Row Level Security policy.
        Conflict,
        FileTooLarge,
        InvalidInput,
        SamePassword,
        InvalidCode,
    }

    public sealed class SupabaseError
    {
        public SupabaseErrorKind Kind { get; }
        public long Status { get; }
        public string Code { get; }
        public string Message { get; }

        public SupabaseError(SupabaseErrorKind kind, long status = 0, string code = null, string message = null)
        {
            Kind = kind;
            Status = status;
            Code = code;
            Message = message;
        }

        public override string ToString() => $"{Kind} (HTTP {Status}, code '{Code}'): {Message}";

        [Serializable]
        private class AuthErrorBody
        {
            public string error_code;
            public string msg;
            public string message;
            public string error;
            public string error_description;
        }

        [Serializable]
        private class RestErrorBody
        {
            public string code;
            public string message;
            public string details;
            public string hint;
        }

        internal static SupabaseError FromTransport(HttpResult result)
        {
            if (result.IsNetworkError)
                return new SupabaseError(SupabaseErrorKind.Network, 0, null, result.TransportError);
            if (result.Status == 429)
                return new SupabaseError(SupabaseErrorKind.RateLimited, 429, null, result.Body);
            if (result.Status >= 500)
                return new SupabaseError(SupabaseErrorKind.Server, result.Status, null, result.Body);
            return null;
        }

        internal static SupabaseError FromAuthResponse(HttpResult result)
        {
            var transport = FromTransport(result);
            if (transport != null && transport.Kind != SupabaseErrorKind.RateLimited) return transport;

            var body = TryParse<AuthErrorBody>(result.Body);
            string code = FirstNonEmpty(body?.error_code, body?.error);
            string message = FirstNonEmpty(body?.msg, body?.message, body?.error_description, result.Body);
            string m = (message ?? string.Empty).ToLowerInvariant();

            SupabaseErrorKind kind;
            if (code == "same_password" || m.Contains("different from the old password"))
                kind = SupabaseErrorKind.SamePassword;
            else if (code == "otp_expired" || code == "otp_disabled" || m.Contains("token has expired or is invalid"))
                kind = SupabaseErrorKind.InvalidCode;
            else if (code == "invalid_credentials" || m.Contains("invalid login credentials"))
                kind = SupabaseErrorKind.InvalidCredentials;
            else if (code == "email_not_confirmed" || m.Contains("email not confirmed"))
                kind = SupabaseErrorKind.EmailNotConfirmed;
            else if (code == "user_already_exists" || code == "email_exists" || m.Contains("already registered"))
                kind = SupabaseErrorKind.UserAlreadyExists;
            else if (code == "weak_password" || m.Contains("password should"))
                kind = SupabaseErrorKind.WeakPassword;
            else if (code == "email_address_invalid" || (m.Contains("email") && m.Contains("invalid")))
                kind = SupabaseErrorKind.InvalidEmail;
            else if (code == "signup_disabled" || m.Contains("signups not allowed"))
                kind = SupabaseErrorKind.SignupDisabled;
            else if (result.Status == 429 || code == "over_request_rate_limit" || code == "over_email_send_rate_limit")
                kind = SupabaseErrorKind.RateLimited;
            else if (code == "refresh_token_not_found" || code == "refresh_token_already_used" ||
                     code == "session_not_found" || code == "session_expired" || code == "bad_jwt" ||
                     m.Contains("invalid refresh token") || result.Status == 401)
                kind = SupabaseErrorKind.SessionExpired;
            else
                kind = SupabaseErrorKind.Unknown;

            return new SupabaseError(kind, result.Status, code, message);
        }

        internal static SupabaseError FromRestResponse(HttpResult result)
        {
            var transport = FromTransport(result);
            if (transport != null) return transport;

            var body = TryParse<RestErrorBody>(result.Body);
            string code = body?.code;
            string message = FirstNonEmpty(body?.message, result.Body);
            if (!string.IsNullOrEmpty(body?.hint)) message += " Hint: " + body.hint;

            SupabaseErrorKind kind;
            if (code == "42501" || result.Status == 403) kind = SupabaseErrorKind.PermissionDenied;
            else if (code == "23505" || result.Status == 409) kind = SupabaseErrorKind.Conflict;
            else if (code == "23514") kind = SupabaseErrorKind.InvalidInput;
            else if (code == "PGRST301" || code == "PGRST303" || result.Status == 401) kind = SupabaseErrorKind.SessionExpired;
            else if (code == "PGRST202" || code == "PGRST205" || code == "42P01" || code == "42883" || code == "42703")
                kind = SupabaseErrorKind.NotConfigured;
            else kind = SupabaseErrorKind.Unknown;

            return new SupabaseError(kind, result.Status, code, message);
        }

        [Serializable]
        private class StorageErrorBody
        {
            public string statusCode;
            public string error;
            public string message;
        }

        internal static SupabaseError FromStorageResponse(HttpResult result)
        {
            var transport = FromTransport(result);
            if (transport != null) return transport;

            var body = TryParse<StorageErrorBody>(result.Body);
            string code = FirstNonEmpty(body?.statusCode, body?.error);
            string message = FirstNonEmpty(body?.message, body?.error, result.Body);
            string m = (message ?? string.Empty).ToLowerInvariant();

            SupabaseErrorKind kind;
            if (m.Contains("row-level security") || result.Status == 403 || code == "403") kind = SupabaseErrorKind.PermissionDenied;
            else if (m.Contains("jwt") || result.Status == 401) kind = SupabaseErrorKind.SessionExpired;
            else if (result.Status == 409 || m.Contains("already exists")) kind = SupabaseErrorKind.Conflict;
            else if (result.Status == 413 || m.Contains("too large") || m.Contains("maximum allowed size")) kind = SupabaseErrorKind.FileTooLarge;
            else kind = SupabaseErrorKind.Unknown;

            return new SupabaseError(kind, result.Status, code, message);
        }

        private static T TryParse<T>(string json) where T : class
        {
            if (string.IsNullOrEmpty(json) || json[0] != '{') return null;
            try { return JsonUtility.FromJson<T>(json); }
            catch (ArgumentException) { return null; }
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (var v in values)
                if (!string.IsNullOrEmpty(v)) return v;
            return null;
        }
    }

    public readonly struct SupabaseResult<T>
    {
        public bool Success { get; }
        public T Value { get; }
        public SupabaseError Error { get; }

        private SupabaseResult(bool success, T value, SupabaseError error)
        {
            Success = success;
            Value = value;
            Error = error;
        }

        public static SupabaseResult<T> Ok(T value) => new SupabaseResult<T>(true, value, null);
        public static SupabaseResult<T> Fail(SupabaseError error) => new SupabaseResult<T>(false, default, error);
        public static SupabaseResult<T> Fail(SupabaseErrorKind kind, string message = null) =>
            new SupabaseResult<T>(false, default, new SupabaseError(kind, 0, null, message));
    }
}
