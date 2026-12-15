using System;
using SawtakBeidak.Profile.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class FollowRowView : MonoBehaviour
    {
        [SerializeField] private AvatarView avatar;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private TMP_Text handleLabel;
        [SerializeField, Tooltip("Shown only when you follow each other.")]
        private GameObject friendsBadge;
        [SerializeField] private Button openButton;
        [SerializeField, Tooltip("Filled button shown while you don't follow this person (Follow / Follow back).")]
        private Button followButton;
        [SerializeField] private TMP_Text followLabel;
        [SerializeField, Tooltip("Outlined button shown while you follow this person. Tapping it unfollows.")]
        private Button followingButton;
        [SerializeField, Tooltip("Label inside the Following button; shows Friends when you follow each other.")]
        private TMP_Text followingLabel;
        [SerializeField] private GameObject busyIndicator;

        public FollowListItem Item { get; private set; }

        public event Action<FollowRowView> Opened;
        public event Action<FollowRowView> FollowClicked;

        private void Awake()
        {
            if (openButton != null) openButton.onClick.AddListener(() => Opened?.Invoke(this));
            if (followButton != null) followButton.onClick.AddListener(() => FollowClicked?.Invoke(this));
            if (followingButton != null) followingButton.onClick.AddListener(() => FollowClicked?.Invoke(this));
            SetBusy(false);
        }

        public void Bind(FollowListItem item)
        {
            Item = item;
            nameLabel.text = item.NameOrHandle;
            if (handleLabel != null) handleLabel.text = item.Handle;
            CommunityAvatars.Show(avatar, item.avatar_path);
            Refresh();
        }

        public void Refresh()
        {
            if (Item == null) return;
            if (friendsBadge != null) friendsBadge.SetActive(false);
            bool canFollow = !Item.is_self;
            bool friends = Item.i_follow && Item.follows_me;
            if (followButton != null) followButton.gameObject.SetActive(canFollow && !Item.i_follow);
            if (followingButton != null) followingButton.gameObject.SetActive(canFollow && Item.i_follow);
            if (followLabel != null) followLabel.text = Community.CommunityText.FollowState(false, Item.follows_me);
            var following = FollowingLabel;
            if (following != null) following.text = friends ? "Friends" : "Following";
            var accessible = followingButton != null ? followingButton.GetComponent<SawtakBeidak.UI.AccessibleLabel>() : null;
            if (accessible != null) accessible.Text = friends ? "Friends. Tap to unfollow" : "Following. Tap to unfollow";
        }

        private TMP_Text FollowingLabel
        {
            get
            {
                if (followingLabel == null && followingButton != null) followingLabel = followingButton.GetComponentInChildren<TMP_Text>(true);
                return followingLabel;
            }
        }

        public void SetBusy(bool busy)
        {
            if (followButton != null) followButton.interactable = !busy;
            if (followingButton != null) followingButton.interactable = !busy;
            if (busyIndicator != null) busyIndicator.SetActive(busy);
        }
    }
}
