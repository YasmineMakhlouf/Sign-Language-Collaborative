using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    public class AchievementCardView : MonoBehaviour, Theming.IThemeable
    {
        [SerializeField] private Image iconCircle;
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text title;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Color earnedCircle = new Color32(0x6A, 0x43, 0xB5, 0xFF);
        [SerializeField] private Color lockedCircle = new Color32(0x4B, 0x43, 0x63, 0xFF);
        [SerializeField] private Color lockedIcon = new Color32(0xD9, 0xD2, 0xE8, 0xFF);

        private Color iconColor = Color.white;
        private bool earned = true;

        public void Set(string titleText, Sprite iconSprite, Color color, bool isEarned)
        {
            if (title != null) title.text = titleText;
            if (icon != null) icon.sprite = iconSprite;
            iconColor = color;
            earned = isEarned;
            ApplyColors();
        }

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            earnedCircle = palette.Get(Theming.ThemeRole.CompletedShadow);
            lockedCircle = palette.Get(Theming.ThemeRole.LockedShadow);
            lockedIcon = palette.Get(Theming.ThemeRole.LockedIcon);
            ApplyColors();
        }

        private void ApplyColors()
        {
            if (icon != null) icon.color = earned ? iconColor : lockedIcon;
            if (iconCircle != null) iconCircle.color = earned ? earnedCircle : lockedCircle;
            if (canvasGroup != null) canvasGroup.alpha = earned ? 1f : 0.75f;
        }
    }
}
