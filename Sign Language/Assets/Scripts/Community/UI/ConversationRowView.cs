using System;
using SawtakBeidak.Profile.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class ConversationRowView : MonoBehaviour
    {
        [SerializeField] private AvatarView avatar;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private TMP_Text previewLabel;
        [SerializeField] private TMP_Text timeLabel;
        [SerializeField] private GameObject unreadBadge;
        [SerializeField] private TMP_Text unreadLabel;
        [SerializeField] private Button button;

        public ConversationSummary Summary { get; private set; }
        public event Action<ConversationRowView> Clicked;

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
            if (previewLabel != null) previewLabel.richText = false;
        }

        public void Bind(ConversationSummary summary, string myUserId, DateTimeOffset now)
        {
            Summary = summary;
            var other = summary.other ?? new CommunityUser();
            nameLabel.text = other.NameOrHandle;

            var last = summary.last_message;
            string removed = last != null ? CommunityText.RemovedPlaceholder(last.IsDeleted, last.IsHidden) : null;
            string preview = removed ?? (last == null || string.IsNullOrEmpty(last.body)
                ? Localization.Loc.T("Say hi!") : last.body.Replace('\n', ' '));
            if (last != null && last.sender_id == myUserId) preview = Localization.Loc.T("You: {0}", preview);
            previewLabel.text = preview;

            string time = last != null && !string.IsNullOrEmpty(last.created_at) ? last.created_at : summary.last_activity;
            timeLabel.text = ServerTime.TryParse(time, out var t) ? ServerTime.Short(t, now) : string.Empty;

            bool unread = summary.unread > 0;
            unreadBadge.SetActive(unread);
            if (unread) unreadLabel.text = summary.unread > 99 ? "99+" : summary.unread.ToString();
            nameLabel.fontStyle = unread ? FontStyles.Bold : FontStyles.Normal;

            CommunityAvatars.Show(avatar, other.avatar_path);
        }
    }
}
