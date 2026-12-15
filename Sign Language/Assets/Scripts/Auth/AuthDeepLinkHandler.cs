using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using SawtakBeidak.UI;
using UnityEngine;

namespace SawtakBeidak.Auth
{
    /// <summary>
    /// Receives the email confirmation deep link (SupabaseSettings.AuthRedirectUrl, e.g. sawtakbeidak://auth-callback)
    /// and turns it into a signed-in session:
    ///  - cold start: Application.absoluteURL (read before the Splash decides where to go);
    ///  - app already running / in the background: Application.deepLinkActivated.
    /// Only links with exactly this app's scheme + host are considered. Each link is processed once (a hash of
    /// it is remembered; the URL itself is never logged or stored). Navigation to the Roadmap happens only after
    /// Supabase has accepted the code and the session is saved.
    /// Deep links don't reach the Unity Editor: test this on an installed Android/iOS build.
    /// </summary>
    public static class AuthDeepLinkHandler
    {
        private static readonly HashSet<string> Processed = new HashSet<string>();

        public static bool IsBusy { get; private set; }

        public static bool OwnsNavigation { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Processed.Clear();
            IsBusy = false;
            OwnsNavigation = false;
            Application.deepLinkActivated -= OnDeepLink;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            Application.deepLinkActivated += OnDeepLink;
            if (!string.IsNullOrEmpty(Application.absoluteURL)) OnDeepLink(Application.absoluteURL);
        }

        private static void OnDeepLink(string url)
        {
            var settings = SupabaseClient.Shared?.Settings;
            if (settings == null) return;
            if (!AuthCallbackLink.TryParse(url, settings.AuthRedirectScheme, settings.AuthRedirectHost, out var link)) return;

            string key = Hash(url);
            if (IsBusy || !Processed.Add(key)) return;

            OwnsNavigation = true;
            Debug.Log("[AuthCallback] Email confirmation link received.");
            _ = ProcessAsync(link, key, url);
        }

        private static async Task ProcessAsync(AuthCallbackLink link, string key, string url)
        {
            IsBusy = true;
            try
            {
                var auth = AuthServices.Current;
                if (auth == null)
                {
                    VerificationScreen.ShowProblem("Can't connect", "Accounts aren't connected in this build.", null, null);
                    return;
                }

                VerificationScreen.ShowVerifying();
                var outcome = await auth.CompleteEmailConfirmationAsync(link);

                switch (outcome.Kind)
                {
                    case ConfirmationOutcomeKind.SignedIn:
                        Debug.Log("[AuthCallback] Email confirmed; session established.");
                        VerificationScreen.ShowSuccess(outcome.Message);
                        break;

                    case ConfirmationOutcomeKind.Retryable:
                        Processed.Remove(key);
                        VerificationScreen.ShowProblem("Couldn't verify yet", outcome.Message, null, () => OnDeepLink(url));
                        break;

                    case ConfirmationOutcomeKind.LogInManually:
                        VerificationScreen.ShowProblem("Almost there", outcome.Message, null, null);
                        break;

                    default:
                        if (auth.IsSignedIn)
                        {
                            VerificationScreen.ShowSuccess("Your account is ready.");
                            break;
                        }
                        VerificationScreen.ShowProblem("Link expired", outcome.Message, auth.PendingConfirmationEmail, null);
                        break;
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Processed.Remove(key);
                VerificationScreen.ShowProblem("Something went wrong", "Please try again.", null, () => OnDeepLink(url));
            }
            finally
            {
                IsBusy = false;
            }
        }

        private static string Hash(string value)
        {
            using (var sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }
    }
}
