using SawtakBeidak.Supabase;
using SawtakBeidak.Localization;

namespace SawtakBeidak.Community
{
    public static class CommunityText
    {
        public const string DeletedBody = "This message was deleted";
        public const string RemovedBody = "Message removed by a moderator";

        public static string RemovedPlaceholder(bool deleted, bool hidden) =>
            hidden ? Loc.T(RemovedBody) : deleted ? Loc.T(DeletedBody) : null;

        public static string LocalizedServerBody(string body) =>
            body == DeletedBody || body == RemovedBody ? Loc.T(body) : body;

        public static string Error(SupabaseError error)
        {
            if (error == null) return "Something went wrong. Please try again.";
            if ((error.Message ?? string.Empty).Contains("username_required"))
                return "Please choose your username first.";
            if ((error.Message ?? string.Empty).Contains("account_restricted"))
                return "Your account is restricted. Open the app's home screen to see why and to appeal.";
            switch (error.Code)
            {
                case "username_required": return "Create a username first so friends can find you.";
                case "invalid_user": return "That user can't be added.";
                case "unavailable": return "This user isn't available.";
                case "already_friends": return "You're already friends.";
                case "cooldown": return "They declined recently. You can ask again in a day.";
                case "rate_limited": return "You're doing that too fast. Please wait a moment.";
                case "too_many_pending": return "You have too many pending requests. Wait for some answers first.";
                case "not_found": return "This isn't available anymore.";
                case "private": return "This account is private. Only friends can see these lists.";
                case "lists_hidden": return "This learner keeps their Followers and Following lists hidden.";
                case "not_friends": return "You can only message friends.";
                case "not_blocked": return "This user isn't blocked.";
                case "messages_off": return "Messages are turned off for this chat.";
                case "empty": return "Type a message first.";
                case "too_long": return "That's too long.";
                case "invalid_reason": return "Please choose a reason.";
                case "invalid_client_id": return "Couldn't send that message. Please try again.";
                case "not_sender": return "You can only delete your own messages for everyone.";
                case "message_deleted": return "This message was deleted.";
                case "invalid_scope": return "Couldn't delete that message.";
            }
            switch (error.Kind)
            {
                case SupabaseErrorKind.Network: return "You're offline. Check your connection and try again.";
                case SupabaseErrorKind.SessionExpired: return "Your session expired. Please log in again.";
                case SupabaseErrorKind.RateLimited: return "Too many requests. Please wait a moment.";
                case SupabaseErrorKind.NotConfigured: return "Community isn't set up on the server yet.";
                case SupabaseErrorKind.PermissionDenied: return "You don't have access to that.";
                default: return "Something went wrong. Please try again.";
            }
        }

        public static string UsernameStatus(string status)
        {
            switch (status)
            {
                case "available": return "Available";
                case "yours": return "This is your username";
                case "taken": return "Already taken (usernames ignore upper/lower case)";
                case "reserved": return "This username is reserved";
                case "invalid": return "3–20 letters, numbers or _, starting with a letter";
                default: return string.Empty;
            }
        }

        public static string Detail(CommunityUser user)
        {
            switch (user.relation)
            {
                case Relation.Friend: return "Friends";
                case Relation.Incoming: return "Follows you";
                case Relation.Outgoing: return "Following";
                case Relation.Blocked: return "Blocked";
            }
            var parts = new System.Collections.Generic.List<string>();
            if (user.mutual_friends > 0) parts.Add(user.mutual_friends == 1 ? Loc.T("1 mutual friend") : Loc.T("{0} mutual friends", user.mutual_friends));
            if (user.shared_interests != null && user.shared_interests.Length > 0)
            {
                var labels = new string[user.shared_interests.Length];
                for (int i = 0; i < labels.Length; i++) labels[i] = Loc.T(LearningInterests.Label(user.shared_interests[i]));
                parts.Add(Loc.T("Also learning {0}", string.Join(Loc.IsArabic ? "، " : ", ", labels)));
            }
            return parts.Count > 0 ? string.Join(" · ", parts) : user.Handle;
        }

        public static string PrimaryAction(CommunityUser user)
        {
            switch (user.relation)
            {
                case Relation.None: return "Follow";
                case Relation.Incoming: return "Follow back";
                case Relation.Outgoing: return "Following";
                case Relation.Friend: return "Friends";
                case Relation.Blocked: return "Unblock";
                default: return null;
            }
        }

        public static string SecondaryAction(CommunityUser user) =>
            user.relation == Relation.Friend ? (CanMessage(user) ? "Message" : "Messages off") : null;

        public static string FollowState(bool iFollow, bool followsMe) =>
            iFollow && followsMe ? "Friends" : iFollow ? "Following" : followsMe ? "Follow back" : "Follow";

        public static bool CanMessage(CommunityUser user) =>
            user != null && user.relation == Relation.Friend && user.can_message
            && (string.IsNullOrEmpty(user.message_status) || user.message_status == "ok");

        public static string MessageNotice(CommunityUser user, string errorCode = null)
        {
            if (user == null) return "This chat isn't available.";
            if (user.relation == Relation.Blocked) return Loc.T("You blocked {0}. Unblock them to chat.", user.Handle);
            switch (user.message_status)
            {
                case "you_off": return "You turned messages off. Turn on Allow messages in Community profile to chat.";
                case "they_off": return Loc.T("{0} has turned messages off.", user.Handle);
                case "unavailable": return "This chat isn't available.";
                case "not_friends": return Loc.T("You can only message friends. You and {0} need to follow each other.", user.Handle);
            }
            if (errorCode == "messages_off" || user.relation == Relation.Friend) return "Messages are turned off for this chat.";
            return Loc.T("You can only message friends. You and {0} need to follow each other.", user.Handle);
        }

        public static string RelationTitle(CommunityUser user)
        {
            switch (user.relation)
            {
                case Relation.Friend: return "Friends";
                case Relation.Incoming: return "Follows you";
                case Relation.Outgoing: return "You follow them";
                case Relation.Blocked: return "You blocked this user";
                case Relation.Self: return "This is you";
                default: return "You don't follow each other";
            }
        }

        public static readonly (string key, string label)[] ReportReasons =
        {
            ("spam", "Spam"), ("harassment", "Bullying or harassment"), ("inappropriate", "Inappropriate content"),
            ("impersonation", "Pretending to be someone"), ("safety", "I feel unsafe"), ("other", "Something else"),
        };
    }
}
