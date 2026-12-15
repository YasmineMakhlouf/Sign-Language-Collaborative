using SawtakBeidak.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.UI.Screens
{
    public class WelcomeScreenController : ScreenController
    {
        [SerializeField] private Button getStartedButton;
        [SerializeField] private Button haveAccountButton;

        private void Awake()
        {
            getStartedButton.onClick.AddListener(() => Navigate(SceneNames.SignUp));
            haveAccountButton.onClick.AddListener(() => Navigate(SceneNames.Login));
        }
    }
}
