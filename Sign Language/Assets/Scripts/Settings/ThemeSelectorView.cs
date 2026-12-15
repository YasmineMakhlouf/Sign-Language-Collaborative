using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.AppSettings
{
    public class ThemeSelectorView : MonoBehaviour, IThemeable
    {
        [SerializeField] private Button darkButton;
        [SerializeField] private Button lightButton;
        [SerializeField] private Image darkBackground;
        [SerializeField] private Image lightBackground;
        [SerializeField] private TMP_Text darkLabel;
        [SerializeField] private TMP_Text lightLabel;
        [SerializeField] private Image darkIcon;
        [SerializeField] private Image lightIcon;

        private Color selectedBackground = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        private Color selectedContent = Color.white;
        private Color normalContent = new Color32(0xD7, 0xCC, 0xF0, 0xFF);

        private void Awake()
        {
            darkButton.onClick.AddListener(() => ThemeManager.SetMode(ThemeMode.Dark));
            lightButton.onClick.AddListener(() => ThemeManager.SetMode(ThemeMode.Light));
            Refresh();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            selectedBackground = palette.Get(ThemeRole.Completed);
            selectedContent = palette.Get(ThemeRole.OnAccent);
            normalContent = palette.Get(ThemeRole.TextSecondary);
            Refresh();
        }

        private void Refresh()
        {
            bool dark = ThemeManager.Mode == ThemeMode.Dark;
            Paint(darkBackground, darkLabel, darkIcon, dark);
            Paint(lightBackground, lightLabel, lightIcon, !dark);
        }

        private void Paint(Image background, TMP_Text label, Image icon, bool selected)
        {
            Color content = selected ? selectedContent : normalContent;
            if (background != null) background.color = selected ? selectedBackground : new Color(0, 0, 0, 0);
            if (label != null) label.color = content;
            if (icon != null) icon.color = content;
        }
    }
}
