using System;
using System.Collections;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class MessageBubbleView : MonoBehaviour, Theming.IThemeable
    {
        [SerializeField] private LayoutElement layout;
        [SerializeField] private RectTransform bubble;
        [SerializeField] private Image background;
        [SerializeField] private TMP_Text bodyLabel;
        [SerializeField] private TMP_Text metaLabel;
        [SerializeField] private Button bubbleButton;
        [SerializeField] private float maxBubbleWidth = 720f;
        [SerializeField] private float sideMargin = 40f;
        [SerializeField] private Vector2 padding = new Vector2(30f, 18f);
        [SerializeField] private float metaHeight = 34f;
        [SerializeField] private float minWidth = 190f;
        [SerializeField] private Color mineColor = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        [SerializeField] private Color theirsColor = new Color32(0x3A, 0x28, 0x60, 0xFF);
        [SerializeField] private Color mineText = Color.white;
        [SerializeField] private Color theirsText = Color.white;
        [SerializeField] private Color mineMeta = new Color32(0xEE, 0xE4, 0xFF, 0xFF);
        [SerializeField] private Color theirsMeta = new Color32(0xD7, 0xCC, 0xF0, 0xFF);
        [SerializeField] private Color failedColor = new Color32(0xFF, 0x7A, 0x8A, 0xFF);

        [Header("Reply quote (optional)")]
        [SerializeField] private RectTransform replyBox;
        [SerializeField] private Image replyBackground;
        [SerializeField] private TMP_Text replySenderLabel;
        [SerializeField] private TMP_Text replyBodyLabel;
        [SerializeField] private Button replyButton;
        [SerializeField] private float replyHeight = 100f;

        [Header("Reactions (optional)")]
        [SerializeField] private RectTransform reactionsPill;
        [SerializeField] private Image[] reactionIcons;
        [SerializeField] private TMP_Text reactionsCountLabel;
        [SerializeField] private Button reactionsButton;
        [SerializeField] private float reactionsHeight = 52f;

        public ChatEntry Entry { get; private set; }
        public event Action<MessageBubbleView> Tapped;
        public event Action<MessageBubbleView> LongPressed;
        public event Action<MessageBubbleView> ReplyTapped;
        public event Action<MessageBubbleView> ReactionsTapped;

        private LongPressDetector longPress;

        private bool mine;
        private bool seen;
        private DateTimeOffset now;
        private string myUserId;
        private string otherName;
        private Coroutine highlight;

        private bool ShowsReply => replyBox != null && Entry != null && Entry.HasReply && !Entry.Deleted && !Entry.Hidden;
        private bool ShowsReactions => reactionsPill != null && Entry != null && Entry.HasReactions;

        private void Awake()
        {
            if (bodyLabel != null) bodyLabel.richText = false;
            if (replyBodyLabel != null) replyBodyLabel.richText = false;
            if (bubbleButton != null)
            {
                longPress = bubbleButton.GetComponent<LongPressDetector>();
                if (longPress == null) longPress = bubbleButton.gameObject.AddComponent<LongPressDetector>();
                longPress.LongPressed += () => LongPressed?.Invoke(this);
                bubbleButton.onClick.AddListener(() =>
                {
                    if (longPress != null && longPress.ConsumedClick) return;
                    Tapped?.Invoke(this);
                });
            }
            if (replyButton != null) replyButton.onClick.AddListener(() => ReplyTapped?.Invoke(this));
            if (reactionsButton != null) reactionsButton.onClick.AddListener(() => ReactionsTapped?.Invoke(this));
        }

        public void Bind(ChatEntry entry, bool isMine, bool isSeen, DateTimeOffset currentTime) =>
            Bind(entry, isMine, isSeen, currentTime, null, null);

        public void Bind(ChatEntry entry, bool isMine, bool isSeen, DateTimeOffset currentTime, string myId, string otherDisplayName)
        {
            Entry = entry;
            mine = isMine;
            seen = isSeen;
            now = currentTime;
            myUserId = myId;
            otherName = otherDisplayName;
            if (bodyLabel != null) bodyLabel.richText = false;
            bodyLabel.text = CommunityText.RemovedPlaceholder(entry.Deleted, entry.Hidden) ?? entry.Body;
            bodyLabel.fontStyle = entry.Hidden || entry.Deleted ? FontStyles.Italic : FontStyles.Normal;
            metaLabel.text = Meta();
            BindReply();
            BindReactions();
            Layout();
            ApplyColors();
        }

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            mineColor = palette.Get(Theming.ThemeRole.Completed);
            theirsColor = palette.Get(Theming.ThemeRole.Surface);
            mineText = palette.Get(Theming.ThemeRole.OnAccent);
            theirsText = palette.Get(Theming.ThemeRole.TextPrimary);
            theirsMeta = palette.Get(Theming.ThemeRole.TextSecondary);
            failedColor = palette.Get(Theming.ThemeRole.Error);
            ApplyColors();
        }

        public void Highlight()
        {
            if (!isActiveAndEnabled || background == null) return;
            if (highlight != null) StopCoroutine(highlight);
            highlight = StartCoroutine(HighlightRoutine());
        }

        private IEnumerator HighlightRoutine()
        {
            Color baseColor = mine ? mineColor : theirsColor;
            Color flash = Color.Lerp(baseColor, Color.white, 0.45f);
            background.color = flash;
            yield return new WaitForSecondsRealtime(0.25f);
            yield return UIMotion.Tween(0.9f, t => background.color = Color.Lerp(flash, baseColor, t));
            background.color = baseColor;
            highlight = null;
        }

        private string Meta()
        {
            string time = Entry.Id != null ? ServerTime.InChat(Entry.CreatedAt, now) : string.Empty;
            if (Entry.Deleted) return time + " · Deleted";
            if (!mine) return time;
            switch (Entry.Status)
            {
                case MessageStatus.Sending: return "Sending…";
                case MessageStatus.Failed: return "Not sent · tap to retry";
                default: return time + (seen ? " · Seen" : " · Sent");
            }
        }

        private void BindReply()
        {
            if (replyBox == null) return;
            bool show = ShowsReply;
            replyBox.gameObject.SetActive(show);
            if (!show) return;
            var preview = Entry.ReplyPreview;
            string senderId = preview?.sender_id;
            if (replySenderLabel != null)
                replySenderLabel.text = senderId == null ? Localization.Loc.T("Reply")
                    : senderId == myUserId ? Localization.Loc.T("You")
                    : string.IsNullOrEmpty(otherName) ? Localization.Loc.T("Them") : otherName;
            if (replyBodyLabel != null)
            {
                bool unavailable = preview == null || preview.unavailable || string.IsNullOrEmpty(preview.body);
                replyBodyLabel.text = unavailable ? Localization.Loc.T("Original message unavailable")
                    : OneLine(CommunityText.LocalizedServerBody(preview.body));
                replyBodyLabel.fontStyle = unavailable ? FontStyles.Italic : FontStyles.Normal;
            }
            if (replyButton != null) replyButton.interactable = preview != null && !preview.unavailable;
        }

        private void BindReactions()
        {
            if (reactionsPill == null) return;
            bool show = ShowsReactions;
            reactionsPill.gameObject.SetActive(show);
            if (!show) return;
            var catalog = ReactionCatalog.Load();
            int total = 0;
            for (int i = 0; i < Entry.Reactions.Length; i++) total += Entry.Reactions[i] != null ? Entry.Reactions[i].n : 0;
            if (reactionIcons != null)
                for (int i = 0; i < reactionIcons.Length; i++)
                {
                    var icon = reactionIcons[i];
                    if (icon == null) continue;
                    var reaction = i < Entry.Reactions.Length && Entry.Reactions[i] != null ? catalog.Find(Entry.Reactions[i].r) : null;
                    icon.gameObject.SetActive(reaction != null && reaction.icon != null);
                    if (reaction == null || reaction.icon == null) continue;
                    icon.sprite = reaction.icon;
                    icon.color = reaction.color;
                }
            if (reactionsCountLabel != null)
            {
                bool anyIcon = false;
                if (reactionIcons != null) foreach (var icon in reactionIcons) anyIcon |= icon != null && icon.gameObject.activeSelf;
                reactionsCountLabel.text = anyIcon ? total.ToString() : catalog.Label(Entry.Reactions[0].r) + " " + total;
            }
        }

        private void Layout()
        {
            float textMax = maxBubbleWidth - padding.x * 2f;
            Vector2 natural = bodyLabel.GetPreferredValues(Entry.Body, textMax, 0f);
            float metaWidth = metaLabel.GetPreferredValues(metaLabel.text).x;
            bool reply = ShowsReply;
            float replyWidth = 0f;
            if (reply)
            {
                float sender = replySenderLabel != null ? replySenderLabel.GetPreferredValues(replySenderLabel.text).x : 0f;
                float quote = replyBodyLabel != null ? replyBodyLabel.GetPreferredValues(replyBodyLabel.text).x : 0f;
                replyWidth = Mathf.Max(sender, quote) + 40f;
            }
            float textWidth = Mathf.Clamp(Mathf.Max(natural.x, metaWidth, replyWidth), minWidth - padding.x * 2f, textMax);
            float textHeight = bodyLabel.GetPreferredValues(Entry.Body, textWidth, 0f).y;
            float quoteHeight = reply ? replyHeight : 0f;

            var size = new Vector2(textWidth + padding.x * 2f, textHeight + metaHeight + padding.y * 2f + quoteHeight);
            bool reactions = ShowsReactions;
            float below = reactions ? reactionsHeight - 14f : 0f;
            float x = mine ? 1f : 0f;
            bubble.anchorMin = bubble.anchorMax = bubble.pivot = new Vector2(x, 0.5f);
            bubble.anchoredPosition = new Vector2(mine ? -sideMargin : sideMargin, below * 0.5f);
            bubble.sizeDelta = size;

            if (reply)
            {
                replyBox.anchorMin = new Vector2(0f, 1f);
                replyBox.anchorMax = new Vector2(1f, 1f);
                replyBox.pivot = new Vector2(0.5f, 1f);
                replyBox.offsetMin = new Vector2(padding.x - 10f, -padding.y - quoteHeight + 6f);
                replyBox.offsetMax = new Vector2(-padding.x + 10f, -padding.y + 6f);
            }

            var body = bodyLabel.rectTransform;
            body.anchorMin = new Vector2(0f, 0f);
            body.anchorMax = new Vector2(1f, 1f);
            body.offsetMin = new Vector2(padding.x, padding.y + metaHeight);
            body.offsetMax = new Vector2(-padding.x, -padding.y - quoteHeight);

            var meta = metaLabel.rectTransform;
            meta.anchorMin = new Vector2(0f, 0f);
            meta.anchorMax = new Vector2(1f, 0f);
            meta.pivot = new Vector2(0.5f, 0f);
            meta.offsetMin = new Vector2(padding.x, padding.y - 4f);
            meta.offsetMax = new Vector2(-padding.x, padding.y - 4f + metaHeight);
            metaLabel.alignment = mine ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.BottomLeft;
            bodyLabel.alignment = TextAlignmentOptions.TopLeft;

            if (reactions)
            {
                int icons = 0;
                if (reactionIcons != null) foreach (var icon in reactionIcons) if (icon != null && icon.gameObject.activeSelf) icons++;
                float countWidth = reactionsCountLabel != null ? reactionsCountLabel.GetPreferredValues(reactionsCountLabel.text).x : 30f;
                reactionsPill.anchorMin = reactionsPill.anchorMax = new Vector2(x, 0.5f);
                reactionsPill.pivot = new Vector2(x, 1f);
                float pillTop = below * 0.5f - size.y * 0.5f + 14f;
                reactionsPill.anchoredPosition = new Vector2(mine ? -sideMargin - 20f : sideMargin + 20f, pillTop);
                reactionsPill.sizeDelta = new Vector2(30f + icons * 40f + countWidth + 16f, reactionsHeight);
            }

            if (layout != null) layout.preferredHeight = layout.minHeight = size.y + 12f + below;
        }

        private void ApplyColors()
        {
            if (Entry == null) return;
            if (background != null && highlight == null) background.color = mine ? mineColor : theirsColor;
            if (bodyLabel != null) bodyLabel.color = mine ? mineText : theirsText;
            if (metaLabel != null)
                metaLabel.color = mine && Entry.Status == MessageStatus.Failed ? failedColor : mine ? mineMeta : theirsMeta;
            if (replyBackground != null)
                replyBackground.color = new Color(0f, 0f, 0f, mine ? 0.18f : 0.22f);
            if (replySenderLabel != null) replySenderLabel.color = mine ? mineText : theirsText;
            if (replyBodyLabel != null) replyBodyLabel.color = mine ? mineMeta : theirsMeta;
        }

        private static string OneLine(string text)
        {
            text = (text ?? string.Empty).Replace('\n', ' ').Trim();
            return text.Length > 80 ? text.Substring(0, 80) + "…" : text;
        }
    }
}
