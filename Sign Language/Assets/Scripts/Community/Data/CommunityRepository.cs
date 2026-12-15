using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Community
{
    /// <summary>
    /// Calls the Community database functions (migrations community_*). Every rule (friendship, blocks, rate limits,
    /// who may read what) is enforced by the server with the user's own token and RLS; this class only sends the
    /// request and parses the JSON. Business errors come back as <see cref="SupabaseError.Code"/> = the server's
    /// error code (e.g. "cooldown"), shown to the user through <see cref="CommunityText.Error"/>.
    /// </summary>
    public sealed class CommunityRepository
    {
        private readonly SupabaseDatabase database;

        public CommunityRepository(SupabaseDatabase database) => this.database = database;

        public static CommunityRepository CreateDefault()
        {
            var client = SupabaseClient.Shared;
            return client == null ? null : new CommunityRepository(client.Database);
        }

        public async Task<SupabaseResult<string>> CheckUsernameAsync(string username)
        {
            var result = await database.RpcAsync("check_username_available", Args(("p_username", username)));
            if (!result.Success) return SupabaseResult<string>.Fail(result.Error);
            return SupabaseResult<string>.Ok((result.Value ?? string.Empty).Trim().Trim('"'));
        }

        public async Task<SupabaseResult<UserListResult>> SearchUsersAsync(string query)
        {
            var result = await Call<UserListResult>("search_users", ("p_query", query), ("p_limit", 20));
            if (result.Success) RelationshipCache.Apply(result.Value.items);
            return result;
        }

        public async Task<SupabaseResult<SuggestionsResult>> SuggestUsersAsync(int offset = 0)
        {
            var result = await Call<SuggestionsResult>("suggest_users", ("p_limit", 10), ("p_offset", offset));
            if (result.Success) RelationshipCache.Apply(result.Value.items);
            return result;
        }

        private bool refreshUnavailable;

        public async Task<SupabaseResult<SuggestionsResult>> SuggestUsersRefreshAsync(IReadOnlyCollection<string> exclude, int legacyOffset = 0)
        {
            if (!refreshUnavailable)
            {
                var ids = new List<string>();
                if (exclude != null)
                    foreach (var id in exclude)
                        if (Guid.TryParse(id, out _) && ids.Count < 300) ids.Add(id);
                var result = await Call<SuggestionsResult>("suggest_users_refresh", ("p_limit", 10), ("p_exclude", ids));
                if (result.Success)
                {
                    RelationshipCache.Apply(result.Value.items);
                    return result;
                }
                if (!IsMissingFunction(result.Error)) return result;
                refreshUnavailable = true;
            }
            return await SuggestUsersAsync(legacyOffset);
        }

        private static bool IsMissingFunction(SupabaseError error) =>
            error != null && (error.Kind == SupabaseErrorKind.NotConfigured || error.Status == 404
                              || (error.Code ?? string.Empty) == "PGRST202" || (error.Message ?? string.Empty).Contains("PGRST202"));

        public Task<SupabaseResult<ActionResult>> DismissSuggestionAsync(string userId) =>
            Call<ActionResult>("dismiss_suggestion", ("p_user", userId));

        public async Task<SupabaseResult<FriendsOverview>> GetFriendsOverviewAsync()
        {
            var result = await Call<FriendsOverview>("get_friends_overview");
            if (result.Success)
            {
                var o = result.Value;
                RelationshipCache.Apply(o.friends);
                RelationshipCache.Apply(o.incoming);
                RelationshipCache.Apply(o.outgoing);
                RelationshipCache.Apply(o.blocked);
                RelationshipCache.SetCounts(RelationshipCache.Owner, o.counts);
            }
            return result;
        }

        public async Task<SupabaseResult<ProfileResult>> GetProfileAsync(string userId)
        {
            var result = await Call<ProfileResult>("get_community_profile", ("p_user", userId));
            var user = result.Success ? result.Value.user : null;
            if (user != null)
            {
                RelationshipCache.Apply(user);
                if (user.relation != Relation.Blocked)
                    RelationshipCache.SetCounts(user.user_id, new SocialCounts { followers = user.followers, following = user.following, friends = user.friends });
            }
            return result;
        }

        public async Task<SupabaseResult<RelationshipResult>> FollowAsync(string userId)
        {
            var result = await Call<RelationshipResult>("follow_user", ("p_user", userId));
            if (result.Success) RelationshipCache.Apply(result.Value);
            return result;
        }

        public async Task<SupabaseResult<RelationshipResult>> UnfollowAsync(string userId)
        {
            var result = await Call<RelationshipResult>("unfollow_user", ("p_user", userId));
            if (result.Success) RelationshipCache.Apply(result.Value);
            return result;
        }

        public async Task<SupabaseResult<FollowListResult>> GetFollowListAsync(string userId, string kind, string search, int limit, int offset)
        {
            var result = await Call<FollowListResult>("get_follow_list", ("p_user", userId), ("p_kind", kind),
                ("p_search", string.IsNullOrWhiteSpace(search) ? null : search.Trim()), ("p_limit", limit), ("p_offset", offset));
            if (result.Success)
            {
                RelationshipCache.SetCounts(result.Value.user_id, result.Value.counts);
                foreach (var item in result.Value.items ?? Array.Empty<FollowListItem>()) RelationshipCache.Apply(item);
            }
            return result;
        }

        public async Task<SupabaseResult<SocialCounts>> GetSocialCountsAsync(string userId)
        {
            var result = await Call<FollowListResult>("get_follow_list", true, ("p_user", userId), ("p_kind", FollowKind.Followers),
                ("p_search", null), ("p_limit", 1), ("p_offset", 0));
            if (!result.Success) return SupabaseResult<SocialCounts>.Fail(result.Error);
            var page = result.Value;
            if (page.counts == null)
                return page.ok ? SupabaseResult<SocialCounts>.Ok(new SocialCounts())
                    : SupabaseResult<SocialCounts>.Fail(new SupabaseError(SupabaseErrorKind.InvalidInput, 200, page.error, page.error));
            RelationshipCache.SetCounts(string.IsNullOrEmpty(page.user_id) ? userId : page.user_id, page.counts);
            return SupabaseResult<SocialCounts>.Ok(page.counts);
        }

        public Task<SupabaseResult<ActionResult>> SendFriendRequestAsync(string userId) =>
            AfterLegacyAsync(Call<ActionResult>("send_friend_request", ("p_user", userId)), userId);

        public Task<SupabaseResult<ActionResult>> RespondFriendRequestAsync(string requestId, bool accept) =>
            AfterLegacyAsync(Call<ActionResult>("respond_friend_request", ("p_request_id", requestId), ("p_accept", accept)), null);

        public Task<SupabaseResult<ActionResult>> CancelFriendRequestAsync(string requestId) =>
            AfterLegacyAsync(Call<ActionResult>("cancel_friend_request", ("p_request_id", requestId)), null);

        public Task<SupabaseResult<ActionResult>> RemoveFriendAsync(string userId) =>
            AfterLegacyAsync(Call<ActionResult>("remove_friend", ("p_user", userId)), userId);

        public async Task<SupabaseResult<ActionResult>> BlockAsync(string userId)
        {
            var result = await Call<ActionResult>("block_user", ("p_user", userId));
            if (result.Success) RelationshipCache.OnBlocked(userId);
            return result;
        }

        public async Task<SupabaseResult<ActionResult>> UnblockAsync(string userId)
        {
            var result = await Call<ActionResult>("unblock_user", ("p_user", userId));
            if (result.Success) RelationshipCache.Forget(userId);
            return result;
        }

        public async Task<SupabaseResult<ActionResult>> ReportUserAsync(string userId, string reason, string details, bool block)
        {
            var result = await Call<ActionResult>("report_user", ("p_user", userId), ("p_reason", reason), ("p_details", details), ("p_block", block));
            if (result.Success && block) RelationshipCache.OnBlocked(userId);
            return result;
        }

        private static async Task<SupabaseResult<ActionResult>> AfterLegacyAsync(Task<SupabaseResult<ActionResult>> call, string userId)
        {
            var result = await call;
            if (!result.Success) return result;
            if (!string.IsNullOrEmpty(userId)) RelationshipCache.Forget(userId);
            else RelationshipCache.InvalidateCounts(RelationshipCache.Owner);
            return result;
        }

        public Task<SupabaseResult<ActionResult>> ReportMessageAsync(string messageId, string reason, string details, bool block, int contextCount = 0) =>
            Call<ActionResult>("report_message_v2", ("p_message_id", messageId), ("p_reason", reason), ("p_details", details), ("p_block", block),
                ("p_context_count", contextCount));

        public Task<SupabaseResult<ReportCategoriesResult>> GetReportCategoriesAsync() => Call<ReportCategoriesResult>("get_report_categories");

        public Task<SupabaseResult<ConversationListResult>> ListConversationsAsync(string search) =>
            Call<ConversationListResult>("list_conversations", ("p_search", string.IsNullOrWhiteSpace(search) ? null : search.Trim()), ("p_limit", 50));

        public Task<SupabaseResult<OpenConversationResult>> OpenConversationAsync(string otherUserId) =>
            Call<OpenConversationResult>("get_or_create_conversation", ("p_user", otherUserId));

        public Task<SupabaseResult<SendMessageResult>> SendMessageAsync(string conversationId, string clientId, string body, string replyToId = null) =>
            Call<SendMessageResult>("send_message_v2", ("p_conversation_id", conversationId), ("p_client_id", clientId), ("p_body", body),
                ("p_reply_to", replyToId));

        public Task<SupabaseResult<ToggleReactionResult>> ToggleReactionAsync(string messageId, string reaction) =>
            Call<ToggleReactionResult>("toggle_reaction", ("p_message_id", messageId), ("p_reaction", reaction));

        public Task<SupabaseResult<MessagePageResult>> GetMessagesAsync(string conversationId, string beforeCreatedAt, string beforeId, int limit = 30) =>
            Call<MessagePageResult>("get_messages", ("p_conversation_id", conversationId), ("p_before", beforeCreatedAt),
                ("p_before_id", beforeId), ("p_limit", limit));

        public Task<SupabaseResult<MessagePageResult>> GetMessagesSinceAsync(string since) =>
            Call<MessagePageResult>("get_messages_since", ("p_since", since), ("p_limit", 200));

        public Task<SupabaseResult<DeleteMessageResult>> DeleteMessageAsync(string messageId, bool forEveryone) =>
            Call<DeleteMessageResult>("delete_message", ("p_message_id", messageId), ("p_scope", forEveryone ? "everyone" : "me"));

        public Task<SupabaseResult<MarkReadResult>> MarkReadAsync(string conversationId) =>
            Call<MarkReadResult>("mark_conversation_read", ("p_conversation_id", conversationId));

        public Task<SupabaseResult<BadgeResult>> GetBadgesAsync() => Call<BadgeResult>("get_community_badges");

        private Task<SupabaseResult<T>> Call<T>(string function, params (string name, object value)[] args) where T : RpcResult =>
            Call<T>(function, false, args);

        private async Task<SupabaseResult<T>> Call<T>(string function, bool keepRefusals, params (string name, object value)[] args) where T : RpcResult
        {
            var result = await database.RpcAsync(function, Args(args));
            if (!result.Success) return SupabaseResult<T>.Fail(result.Error);

            T parsed;
            try
            {
                parsed = JsonUtility.FromJson<T>(result.Value);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Community] {function}: unexpected response ({e.Message}).");
                return SupabaseResult<T>.Fail(SupabaseErrorKind.Unknown, "Unexpected response.");
            }
            if (parsed == null) return SupabaseResult<T>.Fail(SupabaseErrorKind.Unknown, "Empty response.");
            if (!parsed.ok && !keepRefusals)
                return SupabaseResult<T>.Fail(new SupabaseError(SupabaseErrorKind.InvalidInput, 200, parsed.error, parsed.error));
            return SupabaseResult<T>.Ok(parsed);
        }

        private static string Args(params (string name, object value)[] args)
        {
            var pairs = new List<KeyValuePair<string, object>>();
            foreach (var (name, value) in args) pairs.Add(new KeyValuePair<string, object>(name, value));
            return SupabaseDatabase.BuildJsonObject(pairs);
        }
    }
}
