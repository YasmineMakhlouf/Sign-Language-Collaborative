using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Leaderboard
{
    [Serializable]
    public class LeaderboardEntry
    {
        public int rank;
        public string user_id;
        public string username;
        public string display_name;
        public string avatar_path;
        public int weekly_xp;
        public bool is_me;
        public bool is_friend;

        public string Name => !string.IsNullOrWhiteSpace(display_name) ? display_name : "@" + username;
    }

    [Serializable] public class LeaderboardMe { public int rank; public int weekly_xp; }

    [Serializable]
    public class LeaderboardPage
    {
        public bool ok;
        public string error;
        public int week;
        public string week_start;
        public string week_end;
        public string next_reset_at;
        public string server_now;
        public LeaderboardEntry[] items;
        public int total;
        public bool has_more;
        public LeaderboardMe me;
        public bool visible;
    }

    public sealed class LeaderboardRepository
    {
        private readonly SupabaseDatabase database;

        public LeaderboardRepository(SupabaseDatabase database) => this.database = database;

        public async Task<SupabaseResult<LeaderboardPage>> GetAsync(int week, int offset, int limit = 50)
        {
            var body = SupabaseDatabase.BuildJsonObject(new List<KeyValuePair<string, object>>
            {
                new KeyValuePair<string, object>("p_week", week),
                new KeyValuePair<string, object>("p_limit", limit),
                new KeyValuePair<string, object>("p_offset", offset),
            });
            var result = await database.RpcAsync("get_weekly_leaderboard", body);
            if (!result.Success) return SupabaseResult<LeaderboardPage>.Fail(result.Error);
            try
            {
                var page = JsonUtility.FromJson<LeaderboardPage>(result.Value);
                if (page == null || !page.ok)
                    return SupabaseResult<LeaderboardPage>.Fail(new SupabaseError(SupabaseErrorKind.InvalidInput, 200, page?.error, page?.error));
                return SupabaseResult<LeaderboardPage>.Ok(page);
            }
            catch (Exception e)
            {
                return SupabaseResult<LeaderboardPage>.Fail(SupabaseErrorKind.Unknown, e.Message);
            }
        }

        public async Task<SupabaseResult<bool>> SetVisibleAsync(bool visible)
        {
            var body = SupabaseDatabase.BuildJsonObject(new[] { new KeyValuePair<string, object>("p_visible", visible) });
            var result = await database.RpcAsync("set_leaderboard_visibility", body);
            return result.Success ? SupabaseResult<bool>.Ok(visible) : SupabaseResult<bool>.Fail(result.Error);
        }
    }
}
