using System.Globalization;
using SawtakBeidak.Profile;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.ProgressPage
{
    public class BadgeRowView : MonoBehaviour, IThemeable
    {
        [SerializeField] private Image iconCircle;
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text descriptionLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private CanvasGroup group;
        [SerializeField, Tooltip("Optional progress bar toward the target (added by Gamification > Apply Patches).")]
        private Profile.UI.ProgressBarView progressBar;

        private Color earnedCircle = new Color32(0x6A, 0x43, 0xB5, 0xFF);
        private Color lockedCircle = new Color32(0x4B, 0x43, 0x63, 0xFF);
        private Color lockedIcon = new Color32(0xD9, 0xD2, 0xE8, 0xFF);
        private Color accent = new Color32(0xC9, 0xB2, 0xFF, 0xFF);
        private Color secondary = new Color32(0xD7, 0xCC, 0xF0, 0xFF);

        private AchievementInfo data;
        private Sprite earnedSprite;
        private Color earnedIconColor = Color.white;
        private Sprite lockedSprite;

        public void Bind(AchievementInfo badge, Sprite badgeIcon, Color badgeIconColor, Sprite lockIcon)
        {
            data = badge;
            earnedSprite = badgeIcon;
            earnedIconColor = badgeIconColor;
            lockedSprite = lockIcon;

            if (titleLabel != null) titleLabel.text = string.IsNullOrWhiteSpace(badge.Title) ? badge.Code : badge.Title;
            if (descriptionLabel != null)
            {
                string description = badge.Description;
                descriptionLabel.text = !string.IsNullOrWhiteSpace(description) ? description
                    : badge.Earned ? "" : "Keep learning to unlock this badge.";
                descriptionLabel.gameObject.SetActive(!string.IsNullOrEmpty(descriptionLabel.text));
            }
            string xp = badge.XpReward > 0 ? " · " + Localization.Loc.T("+{0} XP", badge.XpReward) : string.Empty;
            if (statusLabel != null)
                statusLabel.text = badge.Earned
                    ? (badge.EarnedAt.HasValue
                        ? Localization.Loc.T("Earned {0}", Localization.Loc.LongDate(badge.EarnedAt.Value.ToLocalTime(), "MMM d, yyyy"))
                        : Localization.Loc.T("Earned")) + xp
                    : (badge.Target > 1 ? Localization.Loc.T("Locked · {0}/{1}", badge.Progress, badge.Target) : Localization.Loc.T("Locked")) + xp;
            if (progressBar != null)
            {
                progressBar.gameObject.SetActive(!badge.Earned && badge.Target > 1);
                progressBar.SetProgress(badge.Fraction);
            }
            Paint();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            earnedCircle = palette.Get(ThemeRole.CompletedShadow);
            lockedCircle = palette.Get(ThemeRole.LockedShadow);
            lockedIcon = palette.Get(ThemeRole.LockedIcon);
            accent = palette.Get(ThemeRole.Accent);
            secondary = palette.Get(ThemeRole.TextSecondary);
            Paint();
        }

        private void Paint()
        {
            if (data == null) return;
            bool earned = data.Earned;
            if (iconCircle != null) iconCircle.color = earned ? earnedCircle : lockedCircle;
            if (icon != null)
            {
                icon.sprite = earned ? earnedSprite : lockedSprite;
                icon.color = earned ? earnedIconColor : lockedIcon;
            }
            if (statusLabel != null) statusLabel.color = earned ? accent : secondary;
            if (group != null) group.alpha = earned ? 1f : 0.7f;
        }
    }
}
