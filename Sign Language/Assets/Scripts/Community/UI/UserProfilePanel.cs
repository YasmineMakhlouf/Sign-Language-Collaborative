using System;
using SawtakBeidak.Profile.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class UserProfilePanel : MonoBehaviour
    {
        [SerializeField] private Button closeButton;
        [SerializeField] private Button backdropButton;
        [SerializeField] private AvatarView avatar;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private TMP_Text handleLabel;
        [SerializeField] private TMP_Text relationLabel;
        [SerializeField] private TMP_Text bioLabel;
        [SerializeField] private TMP_Text interestsLabel;
        [SerializeField] private TMP_Text mutualLabel;
        [SerializeField] private Button primaryButton;
        [SerializeField] private TMP_Text primaryLabel;
        [SerializeField] private Button secondaryButton;
        [SerializeField] private TMP_Text secondaryLabel;
        [SerializeField] private Button removeFriendButton;
        [SerializeField] private Button reportButton;
        [SerializeField] private Button blockButton;
        [SerializeField] private GameObject busyIndicator;
        [SerializeField, Tooltip("Followers / Following / Friends buttons (added by Community > Apply Followers).")]
        private SocialCountsView counts;

        public CommunityUser User { get; private set; }
        public bool IsOpen => gameObject.activeSelf;

        public event Action<CommunityUser> PrimaryClicked;
        public event Action<CommunityUser> SecondaryClicked;
        public event Action<CommunityUser> RemoveFriendClicked;
        public event Action<CommunityUser> ReportClicked;
        public event Action<CommunityUser> BlockClicked;
        public event Action<string, string> CountsClicked;

        private void Awake()
        {
            closeButton.onClick.AddListener(Close);
            if (backdropButton != null) backdropButton.onClick.AddListener(Close);
            primaryButton.onClick.AddListener(() => PrimaryClicked?.Invoke(User));
            secondaryButton.onClick.AddListener(() => SecondaryClicked?.Invoke(User));
            removeFriendButton.onClick.AddListener(() => RemoveFriendClicked?.Invoke(User));
            reportButton.onClick.AddListener(() => ReportClicked?.Invoke(User));
            blockButton.onClick.AddListener(() => BlockClicked?.Invoke(User));
            if (bioLabel != null) bioLabel.richText = false;
            if (counts != null) counts.Clicked += (id, kind) => CountsClicked?.Invoke(id, kind);
        }

        public void Show(CommunityUser user)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            Bind(user);
        }

        public void ShowLoading(string userId)
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            User = new CommunityUser { user_id = userId };
            nameLabel.text = handleLabel.text = relationLabel.text = bioLabel.text = mutualLabel.text = string.Empty;
            if (interestsLabel != null) interestsLabel.gameObject.SetActive(false);
            primaryButton.gameObject.SetActive(false);
            secondaryButton.gameObject.SetActive(false);
            removeFriendButton.gameObject.SetActive(false);
            reportButton.gameObject.SetActive(false);
            blockButton.gameObject.SetActive(false);
            if (counts != null) counts.Bind(null, 0, 0, 0);
            CommunityAvatars.Show(avatar, null);
            SetBusy(true);
        }

        public void Bind(CommunityUser user)
        {
            User = user;
            nameLabel.text = user.NameOrHandle;
            handleLabel.text = user.Handle;
            relationLabel.text = CommunityText.RelationTitle(user);
            bool visible = user.relation == Relation.Self || user.relation == Relation.Friend || user.is_public;
            bioLabel.text = string.IsNullOrWhiteSpace(user.bio)
                ? (visible ? "No bio yet." : "This profile is private. Only friends can see the bio and lists.")
                : user.bio;

            if (interestsLabel != null)
            {
                interestsLabel.text = string.Empty;
                interestsLabel.gameObject.SetActive(false);
            }
            mutualLabel.text = user.mutual_friends == 0 ? string.Empty
                : user.mutual_friends == 1 ? "1 mutual friend" : Localization.Loc.T("{0} mutual friends", user.mutual_friends);

            bool self = user.relation == Relation.Self;
            string primary = self ? null : CommunityText.PrimaryAction(user);
            primaryButton.gameObject.SetActive(primary != null);
            if (primary != null) primaryLabel.text = primary;

            string secondary = self ? null : CommunityText.SecondaryAction(user);
            secondaryButton.gameObject.SetActive(secondary != null);
            if (secondary != null) secondaryLabel.text = secondary;

            removeFriendButton.gameObject.SetActive(user.relation == Relation.Friend || user.relation == Relation.Outgoing);
            var unfollowLabel = removeFriendButton.GetComponentInChildren<TMP_Text>(true);
            if (unfollowLabel != null) unfollowLabel.text = "Unfollow";
            if (counts != null) counts.Bind(user.user_id, user.followers, user.following, user.friends);
            reportButton.gameObject.SetActive(!self);
            blockButton.gameObject.SetActive(!self && user.relation != Relation.Blocked);
            CommunityAvatars.Show(avatar, user.avatar_path);
            SetBusy(false);
        }

        public void SetBusy(bool busy)
        {
            if (busyIndicator != null) busyIndicator.SetActive(busy);
            primaryButton.interactable = secondaryButton.interactable = removeFriendButton.interactable =
                reportButton.interactable = blockButton.interactable = !busy;
        }

        public void Close() => gameObject.SetActive(false);
    }
}
