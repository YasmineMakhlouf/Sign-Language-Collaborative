using System;
using SawtakBeidak.Profile.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Notifications
{
    public class NotificationRowView : MonoBehaviour, Theming.IThemeable
    {
        [SerializeField] private Button button;
        [SerializeField] private Image background;
        [SerializeField] private Image iconCircle;
        [SerializeField] private Image icon;
        [SerializeField] private AvatarView avatar;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text bodyLabel;
        [SerializeField] private TMP_Text timeLabel;
        [SerializeField] private GameObject unreadDot;

        [Header("Category icons")]
        [SerializeField] private Sprite achievementIcon;
        [SerializeField] private Sprite friendIcon;
        [SerializeField] private Sprite messageIcon;
        [SerializeField] private Sprite reactionIcon;
        [SerializeField] private Sprite leaderboardIcon;
        [SerializeField] private Sprite reminderIcon;
        [SerializeField] private Sprite systemIcon;

        [Header("Colors")]
        [SerializeField] private Color unreadCard = new Color32(0x3B, 0x2A, 0x66, 0xFF);
        [SerializeField] private Color readCard = new Color32(0x2A, 0x1F, 0x45, 0xFF);

        public NotificationItem Item { get; private set; }
        public event Action<NotificationRowView> Clicked;

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
            if (titleLabel != null) titleLabel.richText = false;
            if (bodyLabel != null) bodyLabel.richText = false;
        }

        public void Bind(NotificationItem item, DateTimeOffset now)
        {
            Item = item;
            bool fromPerson = item.category == "messages" || item.category == "friends" || item.category == "reactions";
            if (Application.isPlaying)
            {
                SawtakBeidak.Localization.LocalizedText.Ensure(titleLabel).TranslateText = !fromPerson;
                SawtakBeidak.Localization.LocalizedText.Ensure(bodyLabel).TranslateText = item.category != "messages";
            }
            titleLabel.text = item.title ?? string.Empty;
            bodyLabel.text = item.category == "messages" ? Community.CommunityText.LocalizedServerBody(item.body ?? string.Empty) : item.body ?? string.Empty;
            bodyLabel.gameObject.SetActive(!string.IsNullOrEmpty(item.body));
            if (timeLabel != null) timeLabel.text = NotificationRepository.Ago(item.created_at, now);

            bool person = item.actor != null && !string.IsNullOrEmpty(item.actor.user_id);
            if (avatar != null)
            {
                avatar.gameObject.SetActive(person);
                if (person) Community.UI.CommunityAvatars.Show(avatar, item.actor.avatar_path);
            }
            if (icon != null)
            {
                icon.sprite = IconFor(item.category);
                icon.gameObject.SetActive(!person || avatar == null);
            }
            if (iconCircle != null) iconCircle.gameObject.SetActive(!person || avatar == null);
            SetRead(item.read);
        }

        public void SetRead(bool read)
        {
            if (Item != null) Item.read = read;
            if (unreadDot != null) unreadDot.SetActive(!read);
            if (titleLabel != null) titleLabel.fontStyle = read ? FontStyles.Normal : FontStyles.Bold;
            if (background != null) background.color = read ? readCard : unreadCard;
        }

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            readCard = palette.Get(Theming.ThemeRole.Surface);
            unreadCard = Color.Lerp(palette.Get(Theming.ThemeRole.Surface), palette.Get(Theming.ThemeRole.Completed), 0.22f);
            if (Item != null) SetRead(Item.read);
        }

        private Sprite IconFor(string category)
        {
            switch (category)
            {
                case "achievements": return achievementIcon;
                case "friends": return friendIcon;
                case "messages": return messageIcon;
                case "reactions": return reactionIcon;
                case "leaderboard": return leaderboardIcon;
                case "reminders": return reminderIcon;
                default: return systemIcon;
            }
        }
    }
}
