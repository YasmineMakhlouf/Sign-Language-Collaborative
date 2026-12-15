using SawtakBeidak.Auth;
using SawtakBeidak.Supabase;
using UnityEditor;
using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    public static class SupabaseEditorMenu
    {
        [MenuItem("Idak Sawtak/Supabase Settings", priority = 40)]
        public static void OpenSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<SupabaseSettings>(SupabaseSettings.AssetPath);
            if (settings == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                    AssetDatabase.CreateFolder("Assets", "Resources");
                settings = ScriptableObject.CreateInstance<SupabaseSettings>();
                AssetDatabase.CreateAsset(settings, SupabaseSettings.AssetPath);
                AssetDatabase.SaveAssets();
            }

            Selection.activeObject = settings;
            EditorGUIUtility.PingObject(settings);

            if (!settings.TryValidate(out string problem))
                Debug.Log("[Supabase] " + problem);
        }

        [MenuItem("Idak Sawtak/Session/Show Current Session (Play Mode)", priority = 60)]
        public static void ShowSession()
        {
            var auth = SupabaseClient.Shared?.Auth;
            var session = auth?.CurrentSession;
            string message = auth == null
                ? "Supabase isn't configured."
                : session == null
                    ? "Signed out."
                    : $"Signed in as {session.email}\nUser id: {session.userId}\n" +
                      $"Access token expires: {System.DateTimeOffset.FromUnixTimeSeconds(session.expiresAt).LocalDateTime}";

            if (AuthServices.Current is SupabaseAuthService service && service.CurrentProfile != null)
            {
                var p = service.CurrentProfile;
                message += $"\n\nEmail (from Auth session): {p.Email}" +
                           $"\nDisplay name (profiles.display_name): {p.DisplayName}" +
                           $"\nRole: {p.Row.role}   Public: {p.Row.is_public}   Username: {p.Row.username}";
            }
            else if (session != null)
            {
                message += "\n\nProfile: not loaded (see Console for the reason).";
            }

            EditorUtility.DisplayDialog("Supabase Session", message, "OK");
        }

        [MenuItem("Idak Sawtak/Session/Show Current Session (Play Mode)", true)]
        [MenuItem("Idak Sawtak/Session/Log Out (Play Mode)", true)]
        private static bool IsPlaying() => EditorApplication.isPlaying;

        [MenuItem("Idak Sawtak/Session/Log Out (Play Mode)", priority = 61)]
        public static async void LogOut()
        {
            if (!AuthServices.IsConfigured) return;
            await AuthServices.Current.SignOutAsync();
            Debug.Log("[Supabase] Signed out. The saved session was deleted.");
        }

        [MenuItem("Idak Sawtak/Session/Clear Saved Editor Session", priority = 62)]
        public static void ClearEditorSession()
        {
            SawtakBeidak.Supabase.Storage.EditorStorageTools.DeleteDevelopmentStorage();
            Debug.Log("[Supabase] Saved Editor session cleared.");
        }

        [MenuItem("Idak Sawtak/Session/Clear Saved Editor Session", true)]
        private static bool IsNotPlaying() => !EditorApplication.isPlaying;

        [MenuItem("Idak Sawtak/Supabase/Run Integration Check (Play Mode, read-only)", priority = 70)]
        public static void RunIntegrationCheck() => RunCheck(false);

        [MenuItem("Idak Sawtak/Supabase/Test Lesson Save (Play Mode, WRITES progress)", priority = 71)]
        public static void RunIntegrationCheckWithWrite()
        {
            bool confirmed = EditorUtility.DisplayDialog("Test Lesson Save",
                "This submits the first available lesson for the SIGNED-IN user through submit_lesson, twice " +
                "(the second time checks that no extra XP is given).\n\nIt really writes lesson_sessions, " +
                "exercise_attempts, user_progress, xp_transactions and streaks for that account. Use a test account.",
                "Submit for real", "Cancel");
            if (confirmed) RunCheck(true);
        }

        /// <summary>
        /// Security test: calls delete-account with the CURRENT session token (no fresh password). The server must
        /// answer 403 reauthentication_required. If it doesn't, the account WILL be deleted: disposable accounts only.
        /// </summary>
        [MenuItem("Idak Sawtak/Supabase/Security Test: Delete With Old Session (Play Mode, test account!)", priority = 72)]
        public static async void TestDeleteWithOldSession()
        {
            var client = SupabaseClient.Shared;
            var session = client?.Auth.CurrentSession;
            if (session == null)
            {
                EditorUtility.DisplayDialog("Security Test", "Sign in with a DISPOSABLE test account first.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Security Test: Delete With Old Session",
                    "Calls delete-account with the existing session token, WITHOUT entering the password.\n\n" +
                    "Expected: refused with 'reauthentication_required'.\nIf the server is misconfigured, THIS ACCOUNT WILL BE DELETED.\n\n" +
                    "Use only a disposable account whose password was last entered more than 5 minutes ago " +
                    "(e.g. log in, wait 6 minutes, then run this).", "Run test", "Cancel"))
                return;

            var (status, refused) = await SawtakBeidak.Auth.AccountDeletionService.ProbeWithoutReauthenticationAsync();
            string verdict = refused ? "PASS: the server refused deletion without recent password re-authentication."
                : status == 404 ? "Not run: the delete-account function isn't deployed."
                : $"FAIL: expected HTTP 403 reauthentication_required, got HTTP {status}. Check whether the account still exists.";
            Debug.Log("[Supabase] " + verdict);
            EditorUtility.DisplayDialog("Security Test", verdict, "OK");
        }

        [MenuItem("Idak Sawtak/Supabase/Security Test: Delete With Old Session (Play Mode, test account!)", true)]
        [MenuItem("Idak Sawtak/Supabase/Run Integration Check (Play Mode, read-only)", true)]
        [MenuItem("Idak Sawtak/Supabase/Test Lesson Save (Play Mode, WRITES progress)", true)]
        private static bool CanRunCheck() => EditorApplication.isPlaying;

        private static async void RunCheck(bool includeWrite)
        {
            Debug.Log("[Supabase] Integration check started…");
            try
            {
                string report = await SawtakBeidak.Learning.Diagnostics.SupabaseIntegrationCheck.RunAsync(includeWrite);
                Debug.Log("[Supabase] Integration check finished:\n" + report);
                string last = report.TrimEnd().Substring(report.TrimEnd().LastIndexOf('\n') + 1);
                EditorUtility.DisplayDialog("Supabase Integration Check", last + "\n\nThe full report is in the Console.", "OK");
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}
