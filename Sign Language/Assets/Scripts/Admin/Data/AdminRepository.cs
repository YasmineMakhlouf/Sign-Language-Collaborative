using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Community;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Admin
{
    /// <summary>
    /// Calls the Owner/Admin Dashboard database functions (migrations admin_*). Authorization happens on the
    /// server from the signed-in user's token and profiles.role; this class never decides who is allowed.
    /// No service-role key is used anywhere in the app.
    /// </summary>
    public sealed class AdminRepository
    {
        public const int PageSize = 30;
        private readonly SupabaseDatabase database;

        public AdminRepository(SupabaseDatabase database) => this.database = database;

        public static AdminRepository CreateDefault()
        {
            var client = SupabaseClient.Shared;
            return client == null ? null : new AdminRepository(client.Database);
        }

        public Task<SupabaseResult<WhoAmIResult>> WhoAmIAsync() => Call<WhoAmIResult>("admin_whoami");
        public Task<SupabaseResult<AccountStatusResult>> GetMyAccountStatusAsync() => Call<AccountStatusResult>("get_my_account_status");
        public Task<SupabaseResult<RpcResult>> AcknowledgeWarningsAsync() => Call<RpcResult>("acknowledge_warnings");
        public Task<SupabaseResult<RpcResult>> SubmitAppealAsync(string message) => Call<RpcResult>("submit_appeal", ("p_message", message));

        public Task<SupabaseResult<OverviewResult>> OverviewAsync(int days) => Call<OverviewResult>("admin_overview", ("p_days", days));
        public Task<SupabaseResult<SeriesResult>> SeriesAsync(string metric, int days) =>
            Call<SeriesResult>("admin_timeseries", ("p_metric", metric), ("p_days", days));
        public Task<SupabaseResult<AnalyticsResult>> AnalyticsAsync(int days) => Call<AnalyticsResult>("admin_analytics", ("p_days", days));

        public Task<SupabaseResult<AdminUserListResult>> ListUsersAsync(string search, string status, int? joinedDays, int offset) =>
            Call<AdminUserListResult>("admin_list_users", ("p_search", Blank(search)), ("p_status", status ?? "all"),
                ("p_joined_days", joinedDays), ("p_limit", PageSize), ("p_offset", offset));
        public Task<SupabaseResult<AdminUserListResult>> ListUsersAsync(AdminUserFilters filters, string sort, int limit, int offset) =>
            Call<AdminUserListResult>("admin_list_users_v2", ("p_filters", (filters ?? new AdminUserFilters()).ToDictionary()),
                ("p_sort", AdminUserFilters.NormalizeSort(sort)), ("p_limit", limit), ("p_offset", offset));
        public Task<SupabaseResult<FollowListResult>> GetFollowListAsync(string userId, string kind, string search, int limit, int offset) =>
            Call<FollowListResult>("admin_get_follow_list", ("p_user", userId), ("p_kind", kind), ("p_search", Blank(search)),
                ("p_limit", limit), ("p_offset", offset));
        public Task<SupabaseResult<UserDetailResult>> GetUserAsync(string userId) => Call<UserDetailResult>("admin_get_user", ("p_user", userId));
        public Task<SupabaseResult<AdminActionResult>> ModerateAsync(string userId, string action, string reason, int? hours, string reportId) =>
            Call<AdminActionResult>("admin_moderate_user", ("p_user", userId), ("p_action", action), ("p_reason", reason),
                ("p_duration_hours", hours), ("p_report_id", reportId));
        public Task<SupabaseResult<AdminActionResult>> DeleteUserAsync(string userId, string confirm, string reason) =>
            Call<AdminActionResult>("admin_delete_user", ("p_user", userId), ("p_confirm", confirm), ("p_reason", reason));

        public Task<SupabaseResult<ReportListResult>> ListReportsAsync(string status, string search, string kind, int offset) =>
            Call<ReportListResult>("admin_list_reports", ("p_status", status ?? "pending"), ("p_search", Blank(search)),
                ("p_kind", kind ?? "all"), ("p_limit", PageSize), ("p_offset", offset));
        public Task<SupabaseResult<ReportDetailResult>> GetReportAsync(string reportId) => Call<ReportDetailResult>("admin_get_report", ("p_report", reportId));
        public Task<SupabaseResult<AdminActionResult>> UpdateReportAsync(string reportId, string status, string note) =>
            Call<AdminActionResult>("admin_update_report", ("p_report", reportId), ("p_status", status), ("p_note", Blank(note)));
        public Task<SupabaseResult<AdminActionResult>> NoteReportAsync(string reportId, string note) =>
            Call<AdminActionResult>("admin_note_report", ("p_report", reportId), ("p_note", note));
        public Task<SupabaseResult<AdminActionResult>> HideMessageAsync(string reportId, string reason) =>
            Call<AdminActionResult>("admin_hide_message", ("p_report", reportId), ("p_reason", reason));
        public Task<SupabaseResult<AdminActionResult>> RestoreMessageAsync(string reportId, string reason) =>
            Call<AdminActionResult>("admin_restore_message", ("p_report", reportId), ("p_reason", reason));
        public Task<SupabaseResult<AdminConversationListResult>> ListConversationsAsync(string search, bool reportedOnly, int offset) =>
            Call<AdminConversationListResult>("admin_list_conversations", ("p_search", Blank(search)), ("p_reported_only", reportedOnly),
                ("p_limit", PageSize), ("p_offset", offset));

        public Task<SupabaseResult<AppealListResult>> ListAppealsAsync(string status, int offset) =>
            Call<AppealListResult>("admin_list_appeals", ("p_status", status ?? "pending"), ("p_limit", PageSize), ("p_offset", offset));
        public Task<SupabaseResult<AdminActionResult>> DecideAppealAsync(string appealId, bool accept, string note) =>
            Call<AdminActionResult>("admin_decide_appeal", ("p_appeal", appealId), ("p_accept", accept), ("p_note", note));

        public Task<SupabaseResult<AuditListResult>> ListAuditAsync(string actionPrefix, string search, int offset) =>
            Call<AuditListResult>("admin_list_audit", ("p_action", Blank(actionPrefix)), ("p_search", Blank(search)),
                ("p_limit", 50), ("p_offset", offset));
        public Task<SupabaseResult<ContentResult>> ListContentAsync() => Call<ContentResult>("admin_list_content");
        public Task<SupabaseResult<AdminActionResult>> SetPublishedAsync(string kind, string id, bool published, string reason) =>
            Call<AdminActionResult>("admin_set_published", ("p_kind", kind), ("p_id", id), ("p_published", published), ("p_reason", reason));
        public Task<SupabaseResult<CategoryListResult>> ListCategoriesAsync() => Call<CategoryListResult>("admin_list_report_categories");
        public Task<SupabaseResult<AdminActionResult>> SaveCategoryAsync(string key, string label, string description, bool active) =>
            Call<AdminActionResult>("admin_save_report_category", ("p_key", key), ("p_label", label), ("p_description", Blank(description)),
                ("p_active", active), ("p_sort_order", null));
        public Task<SupabaseResult<SettingsResult>> SettingsAsync() => Call<SettingsResult>("admin_settings");

        private static string Blank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private async Task<SupabaseResult<T>> Call<T>(string function, params (string name, object value)[] args) where T : RpcResult
        {
            var pairs = new List<KeyValuePair<string, object>>();
            foreach (var (name, value) in args) pairs.Add(new KeyValuePair<string, object>(name, value));
            var result = await database.RpcAsync(function, SupabaseDatabase.BuildJsonObject(pairs));
            if (!result.Success) return SupabaseResult<T>.Fail(result.Error);

            T parsed;
            try { parsed = JsonUtility.FromJson<T>(result.Value); }
            catch (Exception e)
            {
                Debug.LogWarning($"[Admin] {function}: unexpected response ({e.Message}).");
                return SupabaseResult<T>.Fail(SupabaseErrorKind.Unknown, "Unexpected response.");
            }
            if (parsed == null) return SupabaseResult<T>.Fail(SupabaseErrorKind.Unknown, "Empty response.");
            if (!parsed.ok) return SupabaseResult<T>.Fail(new SupabaseError(SupabaseErrorKind.InvalidInput, 200, parsed.error, parsed.error));
            return SupabaseResult<T>.Ok(parsed);
        }
    }
}
