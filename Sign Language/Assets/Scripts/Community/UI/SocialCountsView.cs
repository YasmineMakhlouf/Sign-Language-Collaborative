using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class SocialCountsView : MonoBehaviour
    {
        [SerializeField] private Button followersButton;
        [SerializeField] private TMP_Text followersCount;
        [SerializeField] private Button followingButton;
        [SerializeField] private TMP_Text followingCount;
        [SerializeField] private Button friendsButton;
        [SerializeField] private TMP_Text friendsCount;
        [SerializeField, Tooltip("Follow the cache so counts update when you follow or unfollow from a list.")]
        private bool liveUpdates = true;

        public string UserId { get; private set; }

        public event Action<string, string> Clicked;

        private void Awake()
        {
            if (followersButton != null) followersButton.onClick.AddListener(() => Raise(FollowKind.Followers));
            if (followingButton != null) followingButton.onClick.AddListener(() => Raise(FollowKind.Following));
            if (friendsButton != null) friendsButton.onClick.AddListener(() => Raise(FollowKind.Friends));
        }

        private void OnEnable() { if (liveUpdates) RelationshipCache.Changed += OnCacheChanged; }

        private void OnDisable() => RelationshipCache.Changed -= OnCacheChanged;

        private void Raise(string kind)
        {
            if (!string.IsNullOrEmpty(UserId)) Clicked?.Invoke(UserId, kind);
        }

        public void Bind(string userId, int followers, int following, int friends)
        {
            UserId = userId;
            Show(followers, following, friends);
            bool interactive = !string.IsNullOrEmpty(userId);
            if (followersButton != null) followersButton.interactable = interactive;
            if (followingButton != null) followingButton.interactable = interactive;
            if (friendsButton != null) friendsButton.interactable = interactive;
        }

        public void Bind(string userId, SocialCounts counts) =>
            Bind(userId, counts?.followers ?? 0, counts?.following ?? 0, counts?.friends ?? 0);

        private void Show(int followers, int following, int friends)
        {
            if (followersCount != null) followersCount.text = followers.ToString();
            if (followingCount != null) followingCount.text = following.ToString();
            if (friendsCount != null) friendsCount.text = friends.ToString();
        }

        private void OnCacheChanged(string userId)
        {
            if (userId != UserId || !RelationshipCache.TryGetCounts(userId, out var counts)) return;
            Show(counts.followers, counts.following, counts.friends);
        }
    }
}
