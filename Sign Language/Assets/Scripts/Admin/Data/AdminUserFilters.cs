using System;
using System.Collections.Generic;
using System.Globalization;

namespace SawtakBeidak.Admin
{
    public sealed class AdminUserFilters
    {
        public string Search;
        public string Status = "all";
        public string Role = "all";
        public string Joined = "all";
        public string JoinedFrom;
        public string JoinedTo;
        public string Activity = "all";
        public long? XpMin;
        public long? XpMax;
        public int? FollowersMin;
        public int? FollowingMin;
        public int? FriendsMin;

        public static readonly HashSet<string> Sorts = new HashSet<string>(StringComparer.Ordinal)
        {
            "joined_desc", "joined_asc", "username_asc", "username_desc", "xp_desc", "xp_asc", "followers_desc", "followers_asc",
            "following_desc", "following_asc", "friends_desc", "friends_asc", "activity_desc", "activity_asc",
        };

        private static readonly HashSet<string> Statuses = new HashSet<string>(StringComparer.Ordinal) { "all", "active", "suspended", "banned" };
        private static readonly HashSet<string> Roles = new HashSet<string>(StringComparer.Ordinal) { "all", "learner", "admin", "owner" };
        private static readonly HashSet<string> JoinedRanges = new HashSet<string>(StringComparer.Ordinal) { "all", "today", "last_7", "last_30", "custom" };
        private static readonly HashSet<string> Activities = new HashSet<string>(StringComparer.Ordinal) { "all", "recent", "inactive", "never" };

        public static string NormalizeSort(string sort) => sort != null && Sorts.Contains(sort) ? sort : "joined_desc";

        public void ApplyLegacyValues(DateTime today)
        {
            if (Status == "staff") { Status = "all"; if (Role == "all") Role = "admin"; }
            switch (Joined)
            {
                case "7": Joined = "last_7"; break;
                case "30": Joined = "last_30"; break;
                case "0": case "": case null: Joined = "all"; break;
                default:
                    if (int.TryParse(Joined, NumberStyles.Integer, CultureInfo.InvariantCulture, out int days) && days > 0)
                    {
                        Joined = "custom";
                        JoinedFrom = today.AddDays(-days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        JoinedTo = null;
                    }
                    break;
            }
        }

        public string Validate()
        {
            if (!Statuses.Contains(Status ?? "all")) return "Unknown status filter.";
            if (!Roles.Contains(Role ?? "all")) return "Unknown role filter.";
            if (!JoinedRanges.Contains(Joined ?? "all")) return "Unknown registration filter.";
            if (!Activities.Contains(Activity ?? "all")) return "Unknown activity filter.";
            if (XpMin.HasValue && XpMax.HasValue && XpMin.Value > XpMax.Value) return "Minimum XP can't be higher than maximum XP.";
            if (XpMin < 0 || XpMax < 0 || FollowersMin < 0 || FollowingMin < 0 || FriendsMin < 0) return "Numbers can't be negative.";
            if (Joined == "custom")
            {
                bool hasFrom = TryDate(JoinedFrom, out var from);
                bool hasTo = TryDate(JoinedTo, out var to);
                if (!string.IsNullOrWhiteSpace(JoinedFrom) && !hasFrom) return "Use YYYY-MM-DD for the start date.";
                if (!string.IsNullOrWhiteSpace(JoinedTo) && !hasTo) return "Use YYYY-MM-DD for the end date.";
                if (!hasFrom && !hasTo) return "Enter a start or end date.";
                if (hasFrom && hasTo && from > to) return "The start date must be before the end date.";
            }
            return null;
        }

        public Dictionary<string, object> ToDictionary()
        {
            var map = new Dictionary<string, object>(StringComparer.Ordinal);
            string search = Search?.Trim();
            if (!string.IsNullOrEmpty(search)) map["search"] = search;
            Put(map, "status", Status);
            Put(map, "role", Role);
            Put(map, "activity", Activity);
            Put(map, "joined", Joined);
            if (Joined == "custom")
            {
                if (TryDate(JoinedFrom, out _)) map["joined_from"] = JoinedFrom.Trim();
                if (TryDate(JoinedTo, out _)) map["joined_to"] = JoinedTo.Trim();
            }
            if (XpMin.HasValue) map["xp_min"] = XpMin.Value;
            if (XpMax.HasValue) map["xp_max"] = XpMax.Value;
            if (FollowersMin.HasValue) map["followers_min"] = FollowersMin.Value;
            if (FollowingMin.HasValue) map["following_min"] = FollowingMin.Value;
            if (FriendsMin.HasValue) map["friends_min"] = FriendsMin.Value;
            return map;
        }

        public int ActiveCount
        {
            get
            {
                var map = ToDictionary();
                map.Remove("search");
                map.Remove("joined_from");
                map.Remove("joined_to");
                return map.Count;
            }
        }

        public static long? ParseLong(string text) =>
            long.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? value : (long?)null;

        public static int? ParseInt(string text) =>
            int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : (int?)null;

        public static bool TryDate(string text, out DateTime date) =>
            DateTime.TryParseExact(text?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

        private static void Put(Dictionary<string, object> map, string key, string value)
        {
            if (!string.IsNullOrEmpty(value) && value != "all") map[key] = value;
        }
    }

    public sealed class AdminUserCache
    {
        private readonly Dictionary<string, AdminUserRow> usersById = new Dictionary<string, AdminUserRow>(StringComparer.Ordinal);
        private string owner;

        public int Count => usersById.Count;

        public void UseAccount(string adminId)
        {
            if (owner == adminId) return;
            usersById.Clear();
            owner = adminId;
        }

        public void Put(AdminUserRow row)
        {
            if (row != null && !string.IsNullOrEmpty(row.user_id)) usersById[row.user_id] = row;
        }

        public bool TryGet(string userId, out AdminUserRow row) => usersById.TryGetValue(userId ?? string.Empty, out row);

        public void UpdateStatus(string userId, string status)
        {
            if (TryGet(userId, out var row)) row.status = status;
        }

        public void Remove(string userId)
        {
            if (!string.IsNullOrEmpty(userId)) usersById.Remove(userId);
        }

        public void Clear() => usersById.Clear();
    }
}
