using System.Collections;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using UnityEngine;

namespace SawtakBeidak.UI.Screens
{
    public class SplashScreenController : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float displaySeconds = 2f;
        [SerializeField, Min(0f), Tooltip("Max extra wait for session restore on slow networks.")]
        private float maxRestoreWaitSeconds = 6f;

        private IEnumerator Start()
        {
            Task<bool> restore = AuthServices.IsConfigured
                ? AuthServices.Current.RestoreSessionAsync()
                : Task.FromResult(false);

            yield return new WaitForSecondsRealtime(displaySeconds);

            float waited = 0f;
            while (!restore.IsCompleted && waited < maxRestoreWaitSeconds)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            while (AuthDeepLinkHandler.IsBusy) yield return null;
            if (AuthDeepLinkHandler.OwnsNavigation) yield break;

            bool signedIn = false;
            if (restore.IsFaulted) Debug.LogException(restore.Exception);
            else if (restore.IsCompleted) signedIn = restore.Result;

            bool hasRoadmap = AppFlow.AuthOpensRoadmap && Application.CanStreamedLevelBeLoaded(SceneNames.Roadmap);
            if (signedIn && hasRoadmap) _ = AppEntry.OpenHomeAsync();
            else SceneTransition.LoadScene(SceneNames.Welcome);
        }
    }
}
