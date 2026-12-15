using System;
using System.Globalization;

namespace SawtakBeidak.Community
{
    [Serializable]
    public class CommunityUser
    {
        public string user_id;
        public string username;
        public string display_name;
        public string avatar_path;
        public string bio;
        public string[] learning_interests;
        public bool is_public;
        public string relation;
        public string request_id;
        public string friends_since;
        public int mutual_friends;
        public bool can_message;
        public string message_status;
        public bool lists_visible = true;
        public string requested_at;
        public string[] shared_interests;
        public bool i_follow;
        public bool follows_me;
        public bool is_friend;
        public int followers;
        public int following;
        public int friends;

        public string Handle => string.IsNullOrEmpty(username) ? string.Empty : "@" + username;
        public string NameOrHandle => !string.IsNullOrWhiteSpace(display_name) ? display_name : Handle;
    }

    public static class Relation
    {
        public const string Self = "self";
        public const string Friend = "friend";
        public const string Incoming = "incoming";
        public const string Outgoing = "outgoing";
        public const string None = "none";
        public const string Blocked = "blocked";
    }

    [Serializable]
    public class ChatMessageDto
    {
        public string id;
        public string conversation_id;
        public string sender_id;
        public string client_id;
        public string body;
        public string created_at;
        public string hidden_at;
        public string deleted_at;
        public string changed_at;
        public string updated_at;
        public string reply_to_id;
        public ReplyPreviewDto reply_preview;
        public ReactionDto[] reactions;

        public bool IsDeleted => !string.IsNullOrEmpty(deleted_at);
        public bool IsHidden => !string.IsNullOrEmpty(hidden_at);
    }

    [Serializable]
    public class ReplyPreviewDto
    {
        public string id;
        public string sender_id;
        public string body;
        public bool unavailable;
    }

    [Serializable]
    public class ReactionDto
    {
        public string r;
        public int n;
        public string[] u;
    }

    [Serializable] public class ReportCategory { public string key; public string label; public string description; }
    [Serializable] public class ReportCategoriesResult : RpcResult { public ReportCategory[] items; }

    [Serializable]
    public class ParticipantDto
    {
        public string conversation_id;
        public string user_id;
        public string last_read_at;
    }

    [Serializable]
    public class ConversationSummary
    {
        public string conversation_id;
        public CommunityUser other;
        public ChatMessageDto last_message;
        public int unread;
        public string other_last_read_at;
        public string last_activity;
    }

    [Serializable] public class RpcResult { public bool ok; public string error; }
    [Serializable] public class UserListResult : RpcResult { public CommunityUser[] items; }
    [Serializable] public class SuggestionsResult : UserListResult { public bool has_more; public int next_offset; public int excluded; }
    [Serializable] public class ProfileResult : RpcResult { public CommunityUser user; }
    [Serializable] public class ActionResult : RpcResult { public string status; public string request_id; public bool duplicate; public bool blocked; }
    [Serializable] public class FriendsOverview : RpcResult
    {
        public CommunityUser[] friends;
        public CommunityUser[] incoming;
        public CommunityUser[] outgoing;
        public CommunityUser[] blocked;
        public SocialCounts counts;
    }

    [Serializable] public class SocialCounts { public int followers; public int following; public int friends; }

    [Serializable] public class RelationshipResult : RpcResult
    {
        public string user_id;
        public string status;
        public bool i_follow;
        public bool follows_me;
        public bool is_friend;
        public SocialCounts counts;
        public SocialCounts my_counts;
    }

    [Serializable] public class FollowListItem
    {
        public string user_id;
        public string username;
        public string display_name;
        public string avatar_path;
        public string since;
        public string status;
        public bool is_self;
        public bool i_follow;
        public bool follows_me;
        public bool is_friend;

        public string Handle => string.IsNullOrEmpty(username) ? string.Empty : "@" + username;
        public string NameOrHandle => !string.IsNullOrWhiteSpace(display_name) ? display_name : Handle;
    }

    [Serializable] public class FollowListResult : RpcResult
    {
        public string kind;
        public string user_id;
        public int total;
        public bool has_more;
        public int next_offset;
        public FollowListItem[] items;
        public SocialCounts counts;
    }

    public static class FollowKind
    {
        public const string Followers = "followers";
        public const string Following = "following";
        public const string Friends = "friends";
    }
    [Serializable] public class ConversationListResult : RpcResult { public ConversationSummary[] items; }
    [Serializable] public class OpenConversationResult : RpcResult { public string conversation_id; public CommunityUser other; public string other_last_read_at; }
    [Serializable] public class SendMessageResult : RpcResult { public ChatMessageDto message; public bool duplicate; }
    [Serializable] public class MessagePageResult : RpcResult { public ChatMessageDto[] messages; public bool has_more; public string other_last_read_at; }
    [Serializable] public class MarkReadResult : RpcResult { public string last_read_at; }
    [Serializable] public class DeleteMessageResult : RpcResult { public string scope; public string message_id; public ChatMessageDto message; }
    [Serializable] public class BadgeResult : RpcResult { public int unread_messages; public int incoming_requests; }
    [Serializable] public class ToggleReactionResult : RpcResult { public bool active; public string reaction; public ChatMessageDto message; }

    public static class LearningInterests
    {
        public static readonly (string key, string label)[] All =
        {
            ("alphabet", "Alphabet"), ("numbers", "Numbers"), ("greetings", "Greetings"), ("family", "Family"),
            ("colors", "Colors"), ("daily_life", "Daily life"), ("emotions", "Emotions"), ("games", "Games"),
        };

        public static string Label(string key)
        {
            foreach (var (k, label) in All) if (k == key) return label;
            return key;
        }
    }

    public static class ServerTime
    {
        public static bool TryParse(string value, out DateTimeOffset time) =>
            DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);

        public static DateTimeOffset ParseOrMin(string value) => TryParse(value, out var t) ? t : DateTimeOffset.MinValue;

        public static string Format(DateTimeOffset time) =>
            time.ToUniversalTime().ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'ffffff'+00:00'", CultureInfo.InvariantCulture);

        public static string Short(DateTimeOffset time, DateTimeOffset now)
        {
            var local = time.ToLocalTime();
            var today = now.ToLocalTime().Date;
            if (local.Date == today) return local.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (local.Date == today.AddDays(-1)) return Localization.Loc.T("Yesterday");
            if (local.Date > today.AddDays(-7)) return Localization.Loc.Weekday(local.DateTime);
            return Localization.Loc.ShortDate(local.DateTime);
        }

        public static string InChat(DateTimeOffset time, DateTimeOffset now)
        {
            var local = time.ToLocalTime();
            return local.Date == now.ToLocalTime().Date
                ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
                : Localization.Loc.ShortDate(local.DateTime) + " " + local.ToString("HH:mm", CultureInfo.InvariantCulture);
        }
    }
}
