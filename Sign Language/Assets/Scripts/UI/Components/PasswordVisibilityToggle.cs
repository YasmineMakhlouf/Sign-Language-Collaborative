using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.UI
{
    [RequireComponent(typeof(Button))]
    public class PasswordVisibilityToggle : MonoBehaviour
    {
        [SerializeField] private TMP_InputField passwordInput;
        [SerializeField] private TMP_Text label;
        [SerializeField] private string showText = "Show";
        [SerializeField] private string hideText = "Hide";

        private bool isVisible;

        private void Awake()
        {
            GetComponent<Button>().onClick.AddListener(Toggle);
            passwordInput.contentType = TMP_InputField.ContentType.Password;
            UpdateButtonLabel();
        }

        public void Toggle()
        {
            isVisible = !isVisible;
            passwordInput.contentType = isVisible
                ? TMP_InputField.ContentType.Standard
                : TMP_InputField.ContentType.Password;
            passwordInput.ForceLabelUpdate();
            UpdateButtonLabel();
        }

        private void UpdateButtonLabel()
        {
            if (label != null) LocalizedText.Set(label, isVisible ? hideText : showText);
        }
    }
}
