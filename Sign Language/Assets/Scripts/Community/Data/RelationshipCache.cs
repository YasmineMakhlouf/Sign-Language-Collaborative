using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Community
{
    public sealed class UserRelationshipState
    {
        public bool IsFollowing;
        public bool FollowsMe;
        public bool IsFriend => IsFollowing && FollowsMe;
    }

    public static class RelationshipCache
    {
        public const int MaxEntries = 2000;

        private static readonly Dictionary<string, UserRelationshipState> byUserId = new Dictionary<string, UserRelationshipState>(StringComparer.Ordinal);
        private static readonly Dictionary<string, SocialCounts> countsByUserId = new Dictionary<string, SocialCounts>(StringComparer.Ordinal);
        private static readonly HashSet<string> followingIds = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> followerIds = new HashSet<string>(StringComparer.Ordinal);
        private static string owner;
        private static Supabase.SupabaseAuth watchedAuth;

        public static event Action<string> Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (watchedAuth != null) watchedAuth.SessionChanged -= OnSessionChanged;
            watchedAuth = null;
            Clear();
            Changed = null;
        }

        public static int Count => byUserId.Count;
        public static int CountsCount => countsByUserId.Count;
        public static string Owner => owner;

        public static void Clear()
        {
            byUserId.Clear();
            countsByUserId.Clear();
            followingIds.Clear();
            followerIds.Clear();
            owner = null;
        }

        public static void UseAccount(string userId)
        {
            if (owner == userId) return;
            Clear();
            owner = userId;
        }

        private static void OnSessionChanged(Supabase.SupabaseSession session) => UseAccount(session?.userId);

        private static void EnsureCurrentAccount()
        {
            var auth = Supabase.SupabaseClient.Shared?.Auth;
            if (auth == null) return;
            if (!ReferenceEquals(auth, watchedAuth))
            {
                if (watchedAuth != null) watchedAuth.SessionChanged -= OnSessionChanged;
                watchedAuth = auth;
                auth.SessionChanged += OnSessionChanged;
            }
            UseAccount(auth.CurrentSession?.userId);
        }

        public static bool TryGet(string userId, out UserRelationshipState state)
        {
            EnsureCurrentAccount();
            return byUserId.TryGetValue(userId ?? string.Empty, out state);
        }

        public static bool IsFollowing(string userId) { EnsureCurrentAccount(); return userId != null && followingIds.Contains(userId); }

        public static bool FollowsMe(string userId) { EnsureCurrentAccount(); return userId != null && followerIds.Contains(userId); }

        public static bool IsFriend(string userId) => IsFollowing(userId) && FollowsMe(userId);

        public static HashSet<string> FriendIds()
        {
            EnsureCurrentAccount();
            var friends = new HashSet<string>(followingIds, StringComparer.Ordinal);
            friends.IntersectWith(followerIds);
            return friends;
        }

        public static void Set(string userId, bool following, bool followsMe)
        {
            EnsureCurrentAccount();
            if (string.IsNullOrEmpty(userId) || userId == owner || owner == null) return;
            if (!byUserId.TryGetValue(userId, out var state))
            {
                if (byUserId.Count >= MaxEntries) TrimStates();
                byUserId[userId] = state = new UserRelationshipState { IsFollowing = !following, FollowsMe = !followsMe };
            }
            if (state.IsFollowing == following && state.FollowsMe == followsMe) return;
            state.IsFollowing = following;
            state.FollowsMe = followsMe;
            if (following) followingIds.Add(userId); else followingIds.Remove(userId);
            if (followsMe) followerIds.Add(userId); else followerIds.Remove(userId);
            Changed?.Invoke(userId);
        }

        public static void Apply(RelationshipResult result)
        {
            if (result == null) return;
            Set(result.user_id, result.i_follow, result.follows_me);
            SetCounts(result.user_id, result.counts);
            SetCounts(owner, result.my_counts);
        }

        public static void Apply(FollowListItem item)
        {
            if (item != null && !item.is_self) Set(item.user_id, item.i_follow, item.follows_me);
        }

        public static void Apply(CommunityUser user)
        {
            if (user == null || string.IsNullOrEmpty(user.user_id) || user.relation == Relation.Self) return;
            if (user.relation == Relation.Blocked) Set(user.user_id, false, false);
            else Set(user.user_id, user.i_follow, user.follows_me);
        }

        public static void Apply(IEnumerable<CommunityUser> users)
        {
            if (users == null) return;
            foreach (var user in users) Apply(user);
        }

        public static void SetCounts(string userId, SocialCounts counts)
        {
            EnsureCurrentAccount();
            if (string.IsNullOrEmpty(userId) || counts == null || owner == null) return;
            if (countsByUserId.TryGetValue(userId, out var old) && old.followers == counts.followers && old.following == counts.following
                && old.friends == counts.friends) return;
            if (!countsByUserId.ContainsKey(userId) && countsByUserId.Count >= MaxEntries) countsByUserId.Clear();
            countsByUserId[userId] = new SocialCounts { followers = counts.followers, following = counts.following, friends = counts.friends };
            Changed?.Invoke(userId);
        }

        public static bool TryGetCounts(string userId, out SocialCounts counts)
        {
            EnsureCurrentAccount();
            return countsByUserId.TryGetValue(userId ?? string.Empty, out counts);
        }

        public static void InvalidateCounts(string userId)
        {
            if (!string.IsNullOrEmpty(userId)) countsByUserId.Remove(userId);
        }

        public static void Forget(string userId)
        {
            EnsureCurrentAccount();
            if (string.IsNullOrEmpty(userId)) return;
            bool known = byUserId.Remove(userId) | countsByUserId.Remove(userId);
            followingIds.Remove(userId);
            followerIds.Remove(userId);
            InvalidateCounts(owner);
            if (known) Changed?.Invoke(userId);
        }

        public static void OnBlocked(string userId)
        {
            EnsureCurrentAccount();
            if (string.IsNullOrEmpty(userId) || userId == owner) return;
            Set(userId, false, false);
            countsByUserId.Remove(userId);
            InvalidateCounts(owner);
        }

        private static void TrimStates()
        {
            var keep = new HashSet<string>(followingIds, StringComparer.Ordinal);
            keep.UnionWith(followerIds);
            var drop = new List<string>();
            foreach (var id in byUserId.Keys) if (!keep.Contains(id)) drop.Add(id);
            foreach (var id in drop) byUserId.Remove(id);
            if (byUserId.Count >= MaxEntries)
            {
                byUserId.Clear();
                followingIds.Clear();
                followerIds.Clear();
            }
        }
    }
}
