using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Auth
{
    [Serializable]
    public class ProfileRow
    {
        public string id;
        public string display_name;
        public string avatar_path;
        public string age_group;
        public string role;
        public string created_at;
        public string updated_at;
        public string username;
        public string bio;
        public bool is_public;
        public bool searchable;
        [NonSerialized] public bool HasSearchable;
        public bool show_follow_lists = true;
        [NonSerialized] public bool HasShowFollowLists;
        public string[] learning_interests;
        public bool show_in_suggestions = true;
        public string allow_messages_from = "friends";
        public bool username_chosen = true;
    }

    public sealed class UserProfile
    {
        public string Id { get; }
        public string Email { get; }
        public ProfileRow Row { get; }

        public string DisplayName => Row.display_name;

        public UserProfile(string email, ProfileRow row)
        {
            Id = row.id;
            Email = email;
            Row = row;
        }
    }

    public sealed class UserProfileRepository
    {
        private const string IdColumn = "id";
        private const string DisplayNameColumn = "display_name";

        private readonly SupabaseDatabase database;
        private readonly string table;

        public UserProfileRepository(SupabaseDatabase database, string table)
        {
            this.database = database;
            this.table = table;
        }

        private static string FilterFor(string userId) => IdColumn + "=eq." + Uri.EscapeDataString(userId);

        public async Task<SupabaseResult<ProfileRow>> GetAsync(string userId)
        {
            var result = await database.SelectSingleJsonAsync(table, "*", FilterFor(userId));
            if (!result.Success) return SupabaseResult<ProfileRow>.Fail(result.Error);
            return SupabaseResult<ProfileRow>.Ok(Parse(result.Value));
        }

        public async Task<SupabaseResult<ProfileRow>> EnsureAsync(string userId, string displayName)
        {
            displayName = displayName?.Trim();

            var existing = await GetAsync(userId);
            if (!existing.Success) return existing;

            if (existing.Value != null)
            {
                bool needsName = string.IsNullOrWhiteSpace(existing.Value.display_name) && !string.IsNullOrEmpty(displayName);
                return needsName ? await SetDisplayNameAsync(userId, displayName, existing.Value) : existing;
            }

            var columns = new List<KeyValuePair<string, string>> { Pair(IdColumn, userId) };
            if (!string.IsNullOrEmpty(displayName)) columns.Add(Pair(DisplayNameColumn, displayName));

            var inserted = await database.InsertSingleJsonAsync(table, SupabaseDatabase.BuildJsonObject(columns));
            if (inserted.Success) return SupabaseResult<ProfileRow>.Ok(Parse(inserted.Value));

            if (inserted.Error.Kind == SupabaseErrorKind.Conflict)
                return await EnsureExistingAsync(userId, displayName);

            return SupabaseResult<ProfileRow>.Fail(inserted.Error);
        }

        /// <summary>
        /// Updates columns of the signed-in user's own profile (RLS profiles_update_own + column privileges
        /// limit this to display_name, avatar_path, age_group, username, bio, is_public).
        /// Returns the stored row. Fails with PermissionDenied when no row was updated.
        /// </summary>
        public async Task<SupabaseResult<ProfileRow>> UpdateAsync(string userId, IEnumerable<KeyValuePair<string, object>> changes)
        {
            var updated = await database.UpdateSingleJsonAsync(table, FilterFor(userId), SupabaseDatabase.BuildJsonObject(changes));
            if (!updated.Success) return SupabaseResult<ProfileRow>.Fail(updated.Error);
            if (updated.Value == null)
                return SupabaseResult<ProfileRow>.Fail(SupabaseErrorKind.PermissionDenied, "No profile row was updated.");
            return SupabaseResult<ProfileRow>.Ok(Parse(updated.Value));
        }

        public async Task<SupabaseResult<ProfileRow>> SetDisplayNameAsync(string userId, string displayName, ProfileRow fallback = null)
        {
            string changes = SupabaseDatabase.BuildJsonObject(new[] { Pair(DisplayNameColumn, displayName) });
            var updated = await database.UpdateSingleJsonAsync(table, FilterFor(userId), changes);
            if (!updated.Success)
            {
                Debug.LogWarning($"[Profiles] Couldn't set display_name: {updated.Error}");
                return fallback != null ? SupabaseResult<ProfileRow>.Ok(fallback) : SupabaseResult<ProfileRow>.Fail(updated.Error);
            }
            return SupabaseResult<ProfileRow>.Ok(Parse(updated.Value) ?? fallback);
        }

        private async Task<SupabaseResult<ProfileRow>> EnsureExistingAsync(string userId, string displayName)
        {
            var again = await GetAsync(userId);
            if (!again.Success || again.Value == null) return again;
            bool needsName = string.IsNullOrWhiteSpace(again.Value.display_name) && !string.IsNullOrEmpty(displayName);
            return needsName ? await SetDisplayNameAsync(userId, displayName, again.Value) : again;
        }

        private static ProfileRow Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var row = JsonUtility.FromJson<ProfileRow>(json);
            if (row != null)
            {
                row.HasSearchable = json.Contains("\"searchable\"");
                row.HasShowFollowLists = json.Contains("\"show_follow_lists\"");
            }
            return row;
        }

        private static KeyValuePair<string, string> Pair(string key, string value) => new KeyValuePair<string, string>(key, value);
    }
}
