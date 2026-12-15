using System;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Profile
{
    [Serializable]
    public class MyStatsDto
    {
        public bool ok;
        public long total_xp;
        public long xp_this_week;
        public int current_streak;
        public int longest_streak;
        public bool active_today;
        public string learning_day;
        public string timezone;
        public int gems;
        public bool streak_at_risk;
        public int at_risk_streak;
        public bool can_freeze;
        public int freeze_cost = 5;
        [NonSerialized] public bool HasGems;
    }

    [Serializable]
    public class StreakFreezeResult
    {
        public bool ok;
        public string error;
        public int streak;
        public int gems;
        public int cost = 5;
    }

    public static class MyStatsRepository
    {
        public static event Action<MyStatsDto> Loaded;

        public static async Task<SupabaseResult<StreakFreezeResult>> UseStreakFreezeAsync(SupabaseDatabase database)
        {
            if (database == null) return SupabaseResult<StreakFreezeResult>.Fail(SupabaseErrorKind.Unknown, "not configured");
            var result = await database.RpcAsync("use_streak_freeze", "{}");
            if (!result.Success) return SupabaseResult<StreakFreezeResult>.Fail(result.Error);
            try
            {
                var parsed = JsonUtility.FromJson<StreakFreezeResult>(result.Value);
                return parsed != null ? SupabaseResult<StreakFreezeResult>.Ok(parsed)
                    : SupabaseResult<StreakFreezeResult>.Fail(SupabaseErrorKind.Unknown, "invalid response");
            }
            catch (Exception e) { return SupabaseResult<StreakFreezeResult>.Fail(SupabaseErrorKind.Unknown, e.Message); }
        }

        public static async Task<SupabaseResult<MyStatsDto>> LoadAsync(SupabaseDatabase database)
        {
            if (database == null) return SupabaseResult<MyStatsDto>.Fail(SupabaseErrorKind.Unknown, "not configured");
            var result = await database.RpcAsync("get_my_stats", "{}");
            if (!result.Success) return SupabaseResult<MyStatsDto>.Fail(result.Error);
            try
            {
                var parsed = JsonUtility.FromJson<MyStatsDto>(result.Value);
                if (parsed != null) parsed.HasGems = result.Value.Contains("\"gems\"");
                if (parsed != null && parsed.ok) Loaded?.Invoke(parsed);
                return parsed != null && parsed.ok ? SupabaseResult<MyStatsDto>.Ok(parsed)
                    : SupabaseResult<MyStatsDto>.Fail(SupabaseErrorKind.Unknown, "invalid response");
            }
            catch (Exception e) { return SupabaseResult<MyStatsDto>.Fail(SupabaseErrorKind.Unknown, e.Message); }
        }
    }
}
