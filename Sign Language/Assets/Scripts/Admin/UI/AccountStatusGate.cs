using SawtakBeidak.Core;
using UnityEngine;

namespace SawtakBeidak.Admin.UI
{
    public class AccountStatusGate : MonoBehaviour, IScreenShownHandler
    {
        private bool checking;

        private async void Start()
        {
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this != null) Check();
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime) Check();
        }

        private async void Check()
        {
            if (checking || Supabase.SupabaseClient.Shared?.Auth.CurrentSession == null) return;
            var repository = AdminRepository.CreateDefault();
            if (repository == null) return;
            checking = true;
            var result = await repository.GetMyAccountStatusAsync();
            checking = false;
            if (this == null || !result.Success || SceneTransition.CurrentScene != gameObject.scene.name) return;

            if (result.Value.IsRestricted) SceneTransition.LoadScene(SceneNames.AccountNotice);
            else if (result.Value.needs_username && Application.CanStreamedLevelBeLoaded(SceneNames.UsernameSetup))
                SceneTransition.LoadScene(SceneNames.UsernameSetup);
            else if (result.Value.NeedsNotice) SceneTransition.Push(SceneNames.AccountNotice);
        }
    }
}
