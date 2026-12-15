using System;
using System.Text;
using UnityEngine;

namespace SawtakBeidak.Supabase
{
    /// <summary>
    /// Client-side Supabase configuration, loaded from Assets/Resources/SupabaseSettings.asset.
    /// Create / open it from the menu: Idak Sawtak > Supabase Settings.
    /// Only the PUBLISHABLE key belongs here. Never put a secret / service_role key or a database password in the app.
    /// The asset is git-ignored so the key isn't committed.
    /// </summary>
    [CreateAssetMenu(menuName = "Idak Sawtak/Supabase Settings", fileName = "SupabaseSettings")]
    public class SupabaseSettings : ScriptableObject
    {
        public const string ResourcePath = "SupabaseSettings";
        public const string AssetPath = "Assets/Resources/SupabaseSettings.asset";

        [SerializeField, Tooltip("Project URL from Supabase Dashboard > Project Settings > API.")]
        private string projectUrl = "https://bfqojbtbsvxyauqrabej.supabase.co";

        [SerializeField, Tooltip("Publishable key (starts with sb_publishable_). NEVER a secret or service_role key.")]
        private string publishableKey = "";

        [SerializeField, Tooltip("Table with one row per user (id = auth.users.id). Columns are defined in ProfileRow.")]
        private string profilesTable = "profiles";

        public string ProjectUrl => (projectUrl ?? string.Empty).Trim().TrimEnd('/');
        public string PublishableKey => (publishableKey ?? string.Empty).Trim();
        public string ProfilesTable => string.IsNullOrWhiteSpace(profilesTable) ? "profiles" : profilesTable.Trim();

        [SerializeField, Tooltip("Private Storage bucket for avatars. Files live at {user id}/avatar.png.")]
        private string avatarsBucket = "avatars";

        public string AvatarsBucket => string.IsNullOrWhiteSpace(avatarsBucket) ? "avatars" : avatarsBucket.Trim();

        public const string DefaultAuthRedirectUrl = "sawtakbeidak://auth-callback";

        [SerializeField, Tooltip("Where the email confirmation link returns to: this app's deep link. It must ALSO be listed in " +
                                 "Supabase Dashboard > Authentication > URL Configuration > Redirect URLs. The Android intent " +
                                 "filter and iOS URL scheme are generated from it at build time.")]
        private string authRedirectUrl = DefaultAuthRedirectUrl;

        public string AuthRedirectUrl => string.IsNullOrWhiteSpace(authRedirectUrl) ? DefaultAuthRedirectUrl : authRedirectUrl.Trim();

        public string AuthRedirectScheme => Uri.TryCreate(AuthRedirectUrl, UriKind.Absolute, out var uri) ? uri.Scheme : null;

        public string AuthRedirectHost => Uri.TryCreate(AuthRedirectUrl, UriKind.Absolute, out var uri) ? uri.Host : null;

        public static SupabaseSettings Load() => Resources.Load<SupabaseSettings>(ResourcePath);

        /// <summary>Checks the values are usable and that no privileged key was pasted by mistake.</summary>
        public bool TryValidate(out string problem)
        {
            if (!Uri.TryCreate(ProjectUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                problem = "Project URL must be an https:// URL.";
                return false;
            }

            string key = PublishableKey;
            if (key.Length == 0)
            {
                problem = "Publishable key is empty. Open Idak Sawtak > Supabase Settings and paste it.";
                return false;
            }

            if (key.StartsWith("sb_secret_", StringComparison.Ordinal) || IsServiceRoleJwt(key))
            {
                problem = "This is a SECRET / service_role key. It must never be used in the app. " +
                          "Remove it, rotate it in the Supabase Dashboard, and use the publishable key instead.";
                return false;
            }

            problem = null;
            return true;
        }

        /// <summary>Legacy keys are JWTs; reject one whose payload says role = service_role.</summary>
        private static bool IsServiceRoleJwt(string key)
        {
            var parts = key.Split('.');
            if (parts.Length != 3) return false;
            try
            {
                string payload = parts[1].Replace('-', '+').Replace('_', '/');
                payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
                return json.Contains("service_role");
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
