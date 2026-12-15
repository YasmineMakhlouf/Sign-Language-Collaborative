using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.UI
{
    [RequireComponent(typeof(Button))]
    public class LogoutButton : MonoBehaviour
    {
        private Button button;

        private void Awake()
        {
            button = GetComponent<Button>();
            button.onClick.AddListener(LogOut);
        }

        private async void LogOut()
        {
            button.interactable = false;
            if (AuthServices.IsConfigured) await AuthServices.Current.SignOutAsync();
            Profile.AvatarService.ClearCache();
            if (this == null) return;
            SceneTransition.LoadScene(SceneNames.Welcome);
        }
    }
}
