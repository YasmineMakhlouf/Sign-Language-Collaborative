using System;
using SawtakBeidak.Profile.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class UserCardView : MonoBehaviour
    {
        [SerializeField] private AvatarView avatar;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private TMP_Text handleLabel;
        [SerializeField] private TMP_Text detailLabel;
        [SerializeField] private Button openButton;
        [SerializeField] private Button primaryButton;
        [SerializeField] private TMP_Text primaryLabel;
        [SerializeField] private Button secondaryButton;
        [SerializeField] private TMP_Text secondaryLabel;
        [SerializeField] private GameObject busyIndicator;
        [SerializeField, Tooltip("Vertical distance between the two buttons' centers when both are shown.")]
        private float buttonSpacing = 72f;

        public CommunityUser User { get; private set; }
        public bool IsSuggestion { get; private set; }
        private bool primaryLocked;

        public event Action<UserCardView> Opened;
        public event Action<UserCardView> PrimaryClicked;
        public event Action<UserCardView> SecondaryClicked;

        private void Awake()
        {
            if (openButton != null) openButton.onClick.AddListener(() => Opened?.Invoke(this));
            if (primaryButton != null) primaryButton.onClick.AddListener(() => PrimaryClicked?.Invoke(this));
            if (secondaryButton != null) secondaryButton.onClick.AddListener(() => SecondaryClicked?.Invoke(this));
            SetBusy(false);
        }

        private void OnEnable() => RelationshipCache.Changed += OnRelationshipChanged;

        private void OnDisable() => RelationshipCache.Changed -= OnRelationshipChanged;

        private void OnRelationshipChanged(string userId)
        {
            var user = User;
            if (user == null || userId != user.user_id || user.relation == Relation.Self || user.relation == Relation.Blocked) return;
            if (!RelationshipCache.TryGet(userId, out var state)) return;
            if (state.IsFollowing == user.i_follow && state.FollowsMe == user.follows_me) return;
            user.i_follow = state.IsFollowing;
            user.follows_me = state.FollowsMe;
            user.is_friend = state.IsFriend;
            user.relation = state.IsFriend ? Relation.Friend : state.IsFollowing ? Relation.Outgoing : state.FollowsMe ? Relation.Incoming : Relation.None;
            if (IsSuggestion) BindSuggestion(user);
            else if (IsChat) BindChat(user);
            else Bind(user, detailOverride);
        }

        private string detailOverride;

        public bool IsChat { get; private set; }

        public void BindChat(CommunityUser user)
        {
            Bind(user, null);
            IsChat = true;
            primaryButton.gameObject.SetActive(true);
            primaryLabel.text = CommunityText.CanMessage(user) ? "Message" : "Messages off";
            secondaryButton.gameObject.SetActive(false);
            LayoutButtons(true, false);
        }

        public void Bind(CommunityUser user, string detailOverride = null)
        {
            this.detailOverride = detailOverride;
            User = user;
            IsSuggestion = false;
            IsChat = false;
            primaryLocked = false;
            nameLabel.text = user.NameOrHandle;
            handleLabel.text = user.Handle;
            detailLabel.text = detailOverride ?? CommunityText.Detail(user);

            string primary = CommunityText.PrimaryAction(user);
            primaryButton.gameObject.SetActive(primary != null);
            if (primary != null) primaryLabel.text = primary;

            string secondary = CommunityText.SecondaryAction(user);
            secondaryButton.gameObject.SetActive(secondary != null);
            if (secondary != null) secondaryLabel.text = secondary;

            LayoutButtons(primary != null, secondary != null);
            CommunityAvatars.Show(avatar, user.avatar_path);
            SetBusy(false);
        }

        public void BindSuggestion(CommunityUser user)
        {
            Bind(user, user.mutual_friends > 0
                ? (user.mutual_friends == 1 ? "1 mutual friend" : Localization.Loc.T("{0} mutual friends", user.mutual_friends))
                : user.relation == Relation.Incoming ? "Follows you" : "Suggested for you");
            IsSuggestion = true;
            bool sent = user.relation == Relation.Outgoing || user.relation == Relation.Friend;
            primaryButton.gameObject.SetActive(true);
            primaryLabel.text = CommunityText.FollowState(user.i_follow || sent, user.follows_me || user.relation == Relation.Friend);
            primaryLocked = sent;
            secondaryButton.gameObject.SetActive(!sent);
            secondaryLabel.text = "Dismiss";
            LayoutButtons(true, !sent);
            SetBusy(false);
        }

        private void LayoutButtons(bool primary, bool secondary)
        {
            var primaryRect = (RectTransform)primaryButton.transform;
            var secondaryRect = (RectTransform)secondaryButton.transform;
            float spacing = buttonSpacing / 2f;
            primaryRect.anchoredPosition = new Vector2(primaryRect.anchoredPosition.x, secondary ? spacing : 0f);
            secondaryRect.anchoredPosition = new Vector2(secondaryRect.anchoredPosition.x, primary ? -spacing : 0f);
        }

        public void SetBusy(bool busy)
        {
            if (busyIndicator != null) busyIndicator.SetActive(busy);
            if (primaryButton != null) primaryButton.interactable = !busy && !primaryLocked;
            if (secondaryButton != null) secondaryButton.interactable = !busy;
        }
    }
}
