using SawtakBeidak.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SawtakBeidak.UI.Screens
{
    public abstract class ScreenController : MonoBehaviour
    {
        protected virtual string BackScene => null;

        protected virtual void Update()
        {
            if (VerificationScreen.IsVisible) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) GoBack();
        }

        protected virtual void GoBack()
        {
            if (!string.IsNullOrEmpty(BackScene)) Navigate(BackScene);
        }

        protected static void Navigate(string sceneName) => SceneTransition.LoadScene(sceneName);
    }
}
