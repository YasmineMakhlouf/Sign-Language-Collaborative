using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Notifications
{
    public sealed class NotificationRepository
    {
        private readonly SupabaseDatabase database;

        public NotificationRepository(SupabaseDatabase database) => this.database = database;

        public static NotificationRepository CreateDefault()
        {
            var client = SupabaseClient.Shared;
            return client == null ? null : new NotificationRepository(client.Database);
        }

        public Task<SupabaseResult<NotificationPage>> GetPageAsync(string beforeCreatedAt = null, string beforeId = null, int limit = 30) =>
            Call<NotificationPage>("get_notifications", Args(("p_before", beforeCreatedAt), ("p_before_id", beforeId), ("p_limit", limit)));

        public Task<SupabaseResult<NotificationSummary>> GetSummaryAsync() => Call<NotificationSummary>("get_notification_summary", "{}");

        public Task<SupabaseResult<NotificationSummary>> MarkReadAsync(IEnumerable<string> ids) =>
            Call<NotificationSummary>("mark_notifications_read", Args(("p_ids", new List<string>(ids))));

        public Task<SupabaseResult<NotificationSummary>> MarkAllReadAsync() => Call<NotificationSummary>("mark_all_notifications_read", "{}");

        public Task<SupabaseResult<NotificationPreferences>> GetPreferencesAsync() =>
            Call<NotificationPreferences>("get_notification_preferences", "{}");

        public Task<SupabaseResult<NotificationPreferences>> SetPreferenceAsync(string key, bool value)
        {
            // p_prefs is jsonb: it must be sent as a JSON object, not as a string.
            var body = new StringBuilder("{\"p_prefs\":{\"");
            body.Append(key).Append("\":").Append(value ? "true" : "false").Append("}}");
            return Call<NotificationPreferences>("set_notification_preferences", body.ToString());
        }

        private async Task<SupabaseResult<T>> Call<T>(string function, string json) where T : class
        {
            var result = await database.RpcAsync(function, json);
            if (!result.Success) return SupabaseResult<T>.Fail(result.Error);
            try
            {
                var parsed = JsonUtility.FromJson<T>(result.Value);
                if (parsed == null) return SupabaseResult<T>.Fail(SupabaseErrorKind.Unknown, "Empty response.");
                string error = (parsed as NotificationPage)?.error ?? (parsed as NotificationSummary)?.error ?? (parsed as NotificationPreferences)?.error;
                bool ok = (parsed as NotificationPage)?.ok ?? (parsed as NotificationSummary)?.ok ?? (parsed as NotificationPreferences)?.ok ?? false;
                if (!ok) return SupabaseResult<T>.Fail(new SupabaseError(SupabaseErrorKind.InvalidInput, 200, error, error));
                return SupabaseResult<T>.Ok(parsed);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Notifications] {function}: unexpected response ({e.Message}).");
                return SupabaseResult<T>.Fail(SupabaseErrorKind.Unknown, "Unexpected response.");
            }
        }

        private static string Args(params (string name, object value)[] args)
        {
            var pairs = new List<KeyValuePair<string, object>>();
            foreach (var (name, value) in args) pairs.Add(new KeyValuePair<string, object>(name, value));
            return SupabaseDatabase.BuildJsonObject(pairs);
        }

        public static string Ago(string createdAt, DateTimeOffset now)
        {
            if (!DateTimeOffset.TryParse(createdAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)) return string.Empty;
            var span = now - time;
            if (span.TotalMinutes < 1) return Localization.Loc.T("Just now");
            if (span.TotalMinutes < 60) return Localization.Loc.T("{0} min", (int)span.TotalMinutes);
            var local = time.ToLocalTime();
            var today = now.ToLocalTime().Date;
            if (local.Date == today) return Localization.Loc.T("{0} h", (int)span.TotalHours);
            if (local.Date == today.AddDays(-1)) return Localization.Loc.T("Yesterday");
            if (local.Date > today.AddDays(-7)) return Localization.Loc.Weekday(local.DateTime);
            return Localization.Loc.ShortDate(local.DateTime);
        }
    }
}
