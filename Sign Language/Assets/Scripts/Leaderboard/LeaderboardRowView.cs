using SawtakBeidak.Profile.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Leaderboard
{
    public class LeaderboardRowView : MonoBehaviour, Theming.IThemeable
    {
        [SerializeField] private Image background;
        [SerializeField] private Image border;
        [SerializeField] private Image medal;
        [SerializeField] private TMP_Text rankLabel;
        [SerializeField] private AvatarView avatar;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private TMP_Text detailLabel;
        [SerializeField] private TMP_Text xpLabel;

        [SerializeField] private Color gold = new Color32(0xFF, 0xC9, 0x4A, 0xFF);
        [SerializeField] private Color silver = new Color32(0xD5, 0xD9, 0xE6, 0xFF);
        [SerializeField] private Color bronze = new Color32(0xE0, 0x9A, 0x63, 0xFF);
        [SerializeField] private Color card = new Color32(0x2A, 0x1F, 0x45, 0xFF);
        [SerializeField] private Color meCard = new Color32(0x45, 0x2F, 0x7A, 0xFF);
        [SerializeField] private Color meBorder = new Color32(0xC9, 0xB2, 0xFF, 0xFF);
        [SerializeField] private Color normalBorder = new Color32(0x4B, 0x3A, 0x73, 0xFF);

        private Color rankText = new Color32(0xD7, 0xCC, 0xF0, 0xFF);
        private LeaderboardEntry entry;

        public void Bind(LeaderboardEntry item)
        {
            entry = item;
            if (rankLabel != null) rankLabel.text = item.rank.ToString();
            if (nameLabel != null) nameLabel.text = item.is_me ? item.Name + " (You)" : item.Name;
            if (detailLabel != null) detailLabel.text = "@" + item.username + (item.is_friend ? " · Friend" : string.Empty);
            if (xpLabel != null) xpLabel.text = item.weekly_xp + " XP";
            if (avatar != null) Community.UI.CommunityAvatars.Show(avatar, item.avatar_path);
            Paint();
        }

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            card = palette.Get(Theming.ThemeRole.Surface);
            normalBorder = palette.Get(Theming.ThemeRole.Border);
            meBorder = palette.Get(Theming.ThemeRole.Accent);
            meCard = Color.Lerp(card, palette.Get(Theming.ThemeRole.Completed), 0.3f);
            rankText = palette.Get(Theming.ThemeRole.TextSecondary);
            Paint();
        }

        private void Paint()
        {
            if (entry == null) return;
            bool top = entry.rank >= 1 && entry.rank <= 3;
            if (medal != null)
            {
                medal.gameObject.SetActive(top);
                medal.color = entry.rank == 1 ? gold : entry.rank == 2 ? silver : bronze;
            }
            if (rankLabel != null)
            {
                rankLabel.fontStyle = top ? FontStyles.Bold : FontStyles.Normal;
                rankLabel.color = top ? (Color)new Color32(0x2A, 0x1A, 0x00, 0xFF) : rankText;
            }
            if (background != null) background.color = entry.is_me ? meCard : card;
            if (border != null) border.color = entry.is_me ? meBorder : normalBorder;
        }
    }
}
