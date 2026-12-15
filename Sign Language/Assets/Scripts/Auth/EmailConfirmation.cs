using System;
using System.Collections.Generic;

namespace SawtakBeidak.Auth
{
    /// <summary>
    /// A parsed email-confirmation deep link (e.g. sawtakbeidak://auth-callback?code=…).
    /// Supabase puts PKCE codes in the query and implicit-flow tokens / errors in the #fragment, so both are read.
    /// Holds secrets: never log it or its fields.
    /// </summary>
    public sealed class AuthCallbackLink
    {
        public string Code { get; private set; }
        public string AccessToken { get; private set; }
        public string RefreshToken { get; private set; }
        public long ExpiresAt { get; private set; }
        public long ExpiresIn { get; private set; }
        public string Error { get; private set; }
        public string ErrorCode { get; private set; }
        public string ErrorDescription { get; private set; }

        public bool HasError => !string.IsNullOrEmpty(Error) || !string.IsNullOrEmpty(ErrorCode);
        public bool HasCode => !string.IsNullOrEmpty(Code);
        public bool HasTokens => !string.IsNullOrEmpty(AccessToken) && !string.IsNullOrEmpty(RefreshToken);

        public static bool TryParse(string url, string expectedScheme, string expectedHost, out AuthCallbackLink link)
        {
            link = null;
            if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(expectedScheme)) return false;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            if (!string.Equals(uri.Scheme, expectedScheme, StringComparison.OrdinalIgnoreCase)) return false;
            if (!string.IsNullOrEmpty(expectedHost) && !string.Equals(uri.Host, expectedHost, StringComparison.OrdinalIgnoreCase)) return false;

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            Read(uri.Query, values);
            Read(uri.Fragment, values);

            link = new AuthCallbackLink
            {
                Code = Get(values, "code"),
                AccessToken = Get(values, "access_token"),
                RefreshToken = Get(values, "refresh_token"),
                ExpiresAt = long.TryParse(Get(values, "expires_at"), out long at) ? at : 0,
                ExpiresIn = long.TryParse(Get(values, "expires_in"), out long @in) ? @in : 0,
                Error = Get(values, "error"),
                ErrorCode = Get(values, "error_code"),
                ErrorDescription = Get(values, "error_description"),
            };
            return true;
        }

        private static void Read(string part, Dictionary<string, string> into)
        {
            if (string.IsNullOrEmpty(part)) return;
            foreach (string pair in part.TrimStart('?', '#').Split('&'))
            {
                if (pair.Length == 0) continue;
                int eq = pair.IndexOf('=');
                string key = Uri.UnescapeDataString((eq < 0 ? pair : pair.Substring(0, eq)).Replace('+', ' '));
                string value = eq < 0 ? "" : Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
                into[key] = value;
            }
        }

        private static string Get(Dictionary<string, string> values, string key) =>
            values.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v : null;
    }

    public enum ConfirmationOutcomeKind
    {
        SignedIn,
        LogInManually,
        LinkInvalid,
        Retryable,
    }

    public readonly struct ConfirmationOutcome
    {
        public ConfirmationOutcomeKind Kind { get; }
        public string Message { get; }

        public ConfirmationOutcome(ConfirmationOutcomeKind kind, string message)
        {
            Kind = kind;
            Message = message;
        }
    }
}
