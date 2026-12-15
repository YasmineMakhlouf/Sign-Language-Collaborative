using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.AppSettings
{
    public class SettingsRowView : MonoBehaviour
    {
        [SerializeField] private string title = "Setting";
        [SerializeField] private string subtitle = "";
        [SerializeField] private Sprite icon;

        [Header("Parts")]
        [SerializeField] private Button button;
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text subtitleLabel;
        [SerializeField] private TMP_Text valueLabel;
        [SerializeField] private CanvasGroup canvasGroup;

        public Button Button => button;

        private void Awake() => Apply();

        public void SetContent(string newTitle, string newSubtitle, Sprite newIcon = null)
        {
            title = newTitle;
            subtitle = newSubtitle;
            if (newIcon != null) icon = newIcon;
            Apply();
        }

        public void SetSubtitle(string text)
        {
            subtitle = text;
            Apply();
        }

        public void SetValue(string text)
        {
            if (valueLabel != null) LocalizedText.Set(valueLabel, text);
        }

        public void SetAvailable(bool available)
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = available ? 1f : 0.45f;
                canvasGroup.interactable = available;
                canvasGroup.blocksRaycasts = available;
            }
        }

        public void Apply()
        {
            bool hasSubtitle = !string.IsNullOrEmpty(subtitle);
            if (titleLabel != null)
            {
                var rt = titleLabel.rectTransform;
                rt.anchorMin = new Vector2(rt.anchorMin.x, hasSubtitle ? 0.5f : 0f);
                rt.offsetMin = new Vector2(rt.offsetMin.x, 0f);
                rt.offsetMax = new Vector2(rt.offsetMax.x, hasSubtitle ? -14f : 0f);
                titleLabel.alignment = hasSubtitle ? TextAlignmentOptions.BottomLeft : TextAlignmentOptions.MidlineLeft;
                LocalizedText.Set(titleLabel, title);
            }
            if (subtitleLabel != null)
            {
                LocalizedText.Set(subtitleLabel, subtitle);
                subtitleLabel.gameObject.SetActive(hasSubtitle);
            }
            if (iconImage != null && icon != null) iconImage.sprite = icon;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) Apply(); };
        }
#endif
    }
}
