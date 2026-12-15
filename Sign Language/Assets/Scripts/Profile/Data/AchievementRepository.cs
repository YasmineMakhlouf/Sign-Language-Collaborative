using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Profile
{
    public sealed class AchievementRepository
    {
        [Serializable] private class Item
        {
            public string code; public string title; public string description; public string icon;
            public int xp_reward; public int target; public int progress; public bool earned; public string earned_at;
        }
        [Serializable] private class Response { public bool ok; public string error; public Item[] items; public int earned; public int total; public int bonus_xp; }

        private readonly SupabaseDatabase database;

        public AchievementRepository(SupabaseDatabase database) => this.database = database;

        public int LastBonusXp { get; private set; }

        public async Task<SupabaseResult<List<AchievementInfo>>> LoadAsync(string userId)
        {
            var result = await database.RpcAsync("get_achievements", "{}");
            if (!result.Success) return SupabaseResult<List<AchievementInfo>>.Fail(result.Error);
            Response response;
            try { response = JsonUtility.FromJson<Response>(result.Value); }
            catch (Exception e) { return SupabaseResult<List<AchievementInfo>>.Fail(SupabaseErrorKind.Unknown, e.Message); }
            if (response == null || !response.ok)
                return SupabaseResult<List<AchievementInfo>>.Fail(SupabaseErrorKind.Unknown, response?.error ?? "Empty response.");

            LastBonusXp = response.bonus_xp;
            var list = new List<AchievementInfo>();
            foreach (var item in response.items ?? Array.Empty<Item>())
            {
                DateTime? at = null;
                if (item.earned && DateTime.TryParse(item.earned_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)) at = parsed;
                list.Add(new AchievementInfo
                {
                    Code = item.code,
                    Title = item.title,
                    Description = item.description,
                    IconPath = item.icon,
                    Earned = item.earned,
                    EarnedAt = at,
                    XpReward = item.xp_reward,
                    Target = Mathf.Max(1, item.target),
                    Progress = Mathf.Clamp(item.progress, 0, Mathf.Max(1, item.target)),
                });
            }
            return SupabaseResult<List<AchievementInfo>>.Ok(list);
        }

        public static string Summary(List<AchievementInfo> items)
        {
            if (items == null || items.Count == 0) return "0 of 0";
            int earned = items.FindAll(a => a.Earned).Count;
            return $"{earned} of {items.Count} · {Mathf.RoundToInt(100f * earned / items.Count)}%";
        }
    }
}
