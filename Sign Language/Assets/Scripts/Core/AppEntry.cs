using System;
using System.Threading.Tasks;
using UnityEngine;

namespace SawtakBeidak.Core
{
    public static class AppEntry
    {
        private const float CheckTimeoutSeconds = 6f;

        private static bool opening;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => opening = false;

        public static async Task OpenHomeAsync()
        {
            if (opening) return;
            opening = true;
            try
            {
                if (Supabase.SupabaseClient.Shared?.Auth.CurrentSession != null && await NeedsUsernameSetupAsync()) return;
                SceneTransition.LoadScene(SceneNames.Roadmap);
            }
            finally
            {
                opening = false;
            }
        }

        private static async Task<bool> NeedsUsernameSetupAsync()
        {
            var check = Auth.UsernameSetupService.CheckAsync();
            var first = await Task.WhenAny(check, Task.Delay(TimeSpan.FromSeconds(CheckTimeoutSeconds)));
            if (first != check || check.Result != Auth.UsernameSetupService.Status.Required) return false;
            if (!Application.CanStreamedLevelBeLoaded(SceneNames.UsernameSetup))
            {
                Debug.LogWarning("[Username] UsernameSetup.unity isn't in Build Settings (Idak Sawtak > Auth > Build Username Setup Scene).");
                return false;
            }
            if (SceneTransition.CurrentScene != SceneNames.UsernameSetup) SceneTransition.LoadScene(SceneNames.UsernameSetup);
            return true;
        }
    }
}
