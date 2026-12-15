using System;
using SawtakBeidak.Community;

namespace SawtakBeidak.Admin
{
    [Serializable] public class WhoAmIResult : RpcResult { public string role; public string user_id; public string username; public string email; }

    [Serializable]
    public class UserBrief
    {
        public string user_id;
        public string username;
        public string display_name;
        public string avatar_path;
        public string role;
        public string status;
        public string suspended_until;
        public bool exists;
        public string username_at_report;
        public int previous_violations;
        public int reports_against;

        public string Label => !string.IsNullOrEmpty(username) ? "@" + username
            : !string.IsNullOrEmpty(username_at_report) ? "@" + username_at_report + (exists ? "" : " (deleted)")
            : exists ? (display_name ?? "(no username)") : "(deleted account)";
    }

    [Serializable]
    public class OverviewResult : RpcResult
    {
        public int days, total_users, new_users, active_users, suspended_users, banned_users, staff, friendships, conversations,
            active_conversations, messages_total, messages_period, reports_pending, reports_resolved, reports_period, appeals_pending,
            lessons_completed, lessons_completed_period, lesson_sessions_period, xp_period;
    }

    [Serializable] public class SeriesPoint { public string day; public int value; }
    [Serializable] public class SeriesResult : RpcResult { public string metric; public int days; public SeriesPoint[] items; }

    [Serializable] public class KeyCount { public string key; public string label; public int count; }
    [Serializable] public class QuizStats { public int attempts, passed, failed; public float pass_rate; }
    [Serializable] public class UnitStats { public string unit_id, title; public bool is_published; public int published_lessons, learners_started, learners_finished; }
    [Serializable] public class AnalyticsResult : RpcResult { public KeyCount[] report_categories; public KeyCount[] reports_by_status; public QuizStats quiz; public UnitStats[] units; }

    [Serializable]
    public class AdminUserRow
    {
        public string user_id, username, display_name, avatar_path, role, status, email, created_at, last_sign_in_at, last_activity;
        public int violations, reports_against;
        public long xp;
        public int followers, following, friends;
        public string last_learning_day;
        public string Label => string.IsNullOrEmpty(username) ? (display_name ?? user_id) : "@" + username;
    }
    [Serializable] public class AdminUserListResult : RpcResult { public int total; public AdminUserRow[] items; }

    [Serializable]
    public class AdminUserDetail
    {
        public string user_id, username, display_name, avatar_path, bio, role, age_group, email, created_at, last_sign_in_at,
            status, suspended_until, status_reason, last_activity;
        public bool is_public, email_confirmed;
    }
    [Serializable] public class LearningSummary
    {
        public int lessons_completed, lessons_published, sessions, sessions_completed, xp_total, current_streak, longest_streak,
            games_played, games_completed, missing_letter_levels;
        public string last_lesson_at, last_learning_day;
    }
    [Serializable] public class CommunitySummary { public int friends, followers, following, conversations, messages_sent, reports_submitted, reports_against, blocked_by; }
    [Serializable] public class ModerationEntry { public string id, action, reason, created_at, expires_at, actor, report_id, acknowledged_at; }
    [Serializable] public class AppealEntry { public string id, status, message, created_at, decision_note; }
    [Serializable]
    public class UserDetailResult : RpcResult
    {
        public AdminUserDetail user;
        public LearningSummary learning;
        public CommunitySummary community;
        public ModerationEntry[] history;
        public AppealEntry[] appeals;
    }

    [Serializable]
    public class ReportRow
    {
        public string id, status, reason, reason_label, created_at, details, message_preview;
        public bool is_message;
        public UserBrief reporter, reported;
        public int previous_violations, open_reports_against;
    }
    [Serializable] public class ReportListResult : RpcResult { public int total; public ReportRow[] items; }

    [Serializable]
    public class ReportInfo
    {
        public string id, status, reason, reason_label, details, created_at, updated_at, reviewed_at, reviewed_by, decision,
            moderator_notes, message_id, message_snapshot, message_created_at, conversation_id;
    }
    [Serializable] public class ReportMessageState { public bool exists, hidden, deleted; public string hidden_at, hidden_reason, deleted_at; }
    [Serializable] public class EvidenceItem { public int position; public string sender_id, sender_username, body, sent_at; public bool is_reported_message; }
    [Serializable] public class HistoryItem { public string action, reason, created_at, actor; }
    [Serializable]
    public class ReportDetailResult : RpcResult
    {
        public ReportInfo report;
        public UserBrief reporter, reported;
        public ReportMessageState message;
        public EvidenceItem[] evidence;
        public HistoryItem[] history;
        public HistoryItem[] recent_actions_against_user;
    }

    [Serializable]
    public class AdminConversationRow
    {
        public string conversation_id, created_at, last_message_at;
        public UserBrief participant_a, participant_b;
        public int message_count, hidden_count, deleted_count, report_count;
    }
    [Serializable] public class AdminConversationListResult : RpcResult { public int total; public AdminConversationRow[] items; }

    [Serializable] public class OriginalAction { public string action, reason, created_at, expires_at, actor; }
    [Serializable]
    public class AppealRow
    {
        public string id, status, message, created_at, status_at_submission, decision_note, decided_at;
        public UserBrief user;
        public OriginalAction original_action;
    }
    [Serializable] public class AppealListResult : RpcResult { public int total; public AppealRow[] items; }

    [Serializable]
    public class AuditRow
    {
        public long id;
        public string created_at, actor_id, actor_role, actor, action, target_type, target_id, target_label, reason, previous_text, new_text;
    }
    [Serializable] public class AuditListResult : RpcResult { public int total; public AuditRow[] items; }

    [Serializable]
    public class LessonAdmin
    {
        public string lesson_id, title, lesson_type;
        public int sort_order, xp_reward, exercise_count, learners_completed, sessions, sessions_completed, sessions_failed;
        public bool is_published;
        public float passing_score;
    }
    [Serializable] public class UnitAdmin { public string unit_id, title; public int sort_order; public bool is_published; public LessonAdmin[] lessons; }
    [Serializable] public class ContentResult : RpcResult { public UnitAdmin[] units; }

    [Serializable] public class CategoryRow { public string key, label, description; public bool is_active; public int sort_order, report_count; }
    [Serializable] public class CategoryListResult : RpcResult { public CategoryRow[] items; }

    [Serializable] public class OwnerInfo { public string user_id, username, email, created_at; }
    [Serializable] public class RoleInfo { public string role, description; public int count; }
    [Serializable] public class RestrictionInfo { public int suspended, banned, pending_appeals; }
    [Serializable]
    public class SettingsResult : RpcResult
    {
        public string my_role;
        public OwnerInfo owner;
        public RoleInfo[] roles;
        public RestrictionInfo restrictions;
        public string[] limits;
        public string[] rules;
    }

    [Serializable] public class AdminActionResult : RpcResult { public string status; public bool hidden; public bool is_published; public bool deleted; }

    [Serializable] public class WarningItem { public string id, reason, created_at; }
    [Serializable] public class LastAppeal { public string status, created_at, decision_note; }
    [Serializable] public class RestoredInfo { public string action, reason, created_at; }
    [Serializable]
    public class AccountStatusResult : RpcResult
    {
        public string status;
        public string role;
        public string username;
        public bool needs_username;
        public string suspended_until;
        public string reason;
        public string restricted_at;
        public WarningItem[] warnings;
        public bool pending_appeal;
        public bool can_appeal;
        public LastAppeal last_appeal;
        public string state;
        public RestoredInfo restored;

        public bool IsRestricted => status == "suspended" || status == "banned";
        public bool HasWarnings => warnings != null && warnings.Length > 0;
        public bool WasRestored => !IsRestricted && restored != null && !string.IsNullOrEmpty(restored.action);
        public bool NeedsNotice => HasWarnings || WasRestored;
    }


    public static class AdminText
    {
        public static string Time(string value)
        {
            if (!ServerTime.TryParse(value, out var t)) return "—";
            return t.ToLocalTime().ToString("d MMM yyyy, HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        }

        public static string Date(string value)
        {
            if (!ServerTime.TryParse(value, out var t)) return "—";
            return t.ToLocalTime().ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        }

        public static string ReportStatus(string status)
        {
            switch (status)
            {
                case "open": return "Pending";
                case "under_review": return "Under review";
                case "reviewed": case "resolved": return "Resolved";
                case "actioned": return "Actioned";
                case "dismissed": return "Dismissed";
                default: return status ?? "—";
            }
        }

        public static string AccountStatus(string status, string until = null)
        {
            switch (status)
            {
                case "suspended": return string.IsNullOrEmpty(until) ? "Suspended" : "Suspended until " + Time(until);
                case "banned": return "Banned";
                case "deleted": return "Deleted";
                default: return "Active";
            }
        }

        public static string Role(string role) =>
            role == "owner" ? "Owner" : role == "admin" ? "Admin" : "User";

        public static string Action(string action)
        {
            switch (action)
            {
                case "warn": return "Warning";
                case "suspend": return "Suspension";
                case "reactivate": return "Reactivated";
                case "ban": return "Ban";
                case "hide_message": return "Message removed";
                case "restore_message": return "Message restored";
                case "report_status": return "Report decision";
                case "appeal_accepted": return "Appeal accepted";
                case "appeal_rejected": return "Appeal rejected";
                case "delete_account": return "Account deleted";
                default: return action;
            }
        }

        public static string Error(Supabase.SupabaseError error)
        {
            if (error == null) return "Something went wrong.";
            switch (error.Code)
            {
                case "reason_required": return "Please write a reason or note.";
                case "protected_account": return "This account is protected (owner or staff).";
                case "cannot_moderate_self": return "You can't moderate your own account.";
                case "owner_only": return "Only the owner can do that.";
                case "already_banned": return "This account is already banned.";
                case "already_active": return "This account is already active.";
                case "already_hidden": return "This message is already removed.";
                case "already_decided": return "This has already been decided.";
                case "invalid_duration": return "Choose a suspension length.";
                case "confirmation_mismatch": return "The confirmation doesn't match the username.";
                case "message_deleted": return "The message no longer exists (the chat was deleted). The evidence copy is kept.";
                case "not_hidden": return "This message isn't removed.";
                case "deleted_by_sender": return "The sender deleted this message for everyone. The evidence copy is kept.";
                case "last_active_category": return "At least one report category must stay active.";
                case "invalid_key": return "Key: 2-30 lowercase letters or _.";
                case "invalid_label": return "Label: 2-40 characters.";
                case "unchanged": return "Nothing changed.";
                case "rate_limited": return "Too many actions in a minute. Please wait.";
            }
            if (error.Message != null && error.Message.Contains("not_authorized")) return "Your account doesn't have access to this.";
            if (error.Message != null && error.Message.Contains("rate_limited")) return "Too many actions in a minute. Please wait.";
            return CommunityText.Error(error);
        }
    }
}
