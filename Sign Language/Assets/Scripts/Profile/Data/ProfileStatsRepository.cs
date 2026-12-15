using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Profile
{
    public sealed class ProfileStatsRepository
    {
        [Serializable] private class StreakRow { public int current_streak; public int longest_streak; }
        [Serializable] private class XpRow { public int amount; }
        [Serializable] private class ProgressRow { public string lesson_id; }
        [Serializable] private class LessonRow { public string id; public string unit_id; }
        [Serializable] private class UnitRow { public string id; }

        private readonly SupabaseDatabase database;

        public ProfileStatsRepository(SupabaseDatabase database) => this.database = database;

        public async Task<ProfileStats> LoadAsync(string userId)
        {
            string user = "user_id=eq." + Uri.EscapeDataString(userId);

            var myStatsTask = MyStatsRepository.LoadAsync(database);
            var progressTask = database.SelectAllAsync<ProgressRow>("user_progress", "lesson_id", user + "&status=eq.completed", "lesson_id.asc");
            var lessonsTask = database.SelectAllAsync<LessonRow>("lessons", "id,unit_id", "is_published=eq.true", "id.asc");
            var unitsTask = database.SelectAllAsync<UnitRow>("units", "id", "is_published=eq.true", "id.asc");
            await Task.WhenAll(myStatsTask, progressTask, lessonsTask, unitsTask);

            var stats = new ProfileStats();
            if (myStatsTask.Result.Success)
            {
                var my = myStatsTask.Result.Value;
                stats.StreakLoaded = stats.XpLoaded = true;
                stats.CurrentStreak = my.current_streak;
                stats.LongestStreak = my.longest_streak;
                stats.TotalXp = my.total_xp;
            }
            else await LoadStreakAndXpDirectly(stats, user);

            var progress = progressTask.Result;
            var lessons = lessonsTask.Result;
            var units = unitsTask.Result;
            if (progress.Success && lessons.Success && units.Success)
            {
                stats.ProgressLoaded = true;
                CountProgress(stats, progress.Value, lessons.Value, units.Value);
            }
            else Log("progress", progress.Error ?? lessons.Error ?? units.Error);

            return stats;
        }

        private async Task LoadStreakAndXpDirectly(ProfileStats stats, string user)
        {
            var streakTask = database.SelectAsync<StreakRow>("streaks", "current_streak,longest_streak", user);
            var xpTask = database.SelectAllAsync<XpRow>("xp_transactions", "amount", user, "id.asc");
            await Task.WhenAll(streakTask, xpTask);

            var streak = streakTask.Result;
            if (streak.Success)
            {
                stats.StreakLoaded = true;
                if (streak.Value.Length > 0)
                {
                    stats.CurrentStreak = streak.Value[0].current_streak;
                    stats.LongestStreak = streak.Value[0].longest_streak;
                }
            }
            else Log("streak", streak.Error);

            var xp = xpTask.Result;
            if (xp.Success)
            {
                stats.XpLoaded = true;
                stats.TotalXp = LearningStats.TotalXp(xp.Value.ConvertAll(row => row.amount));
            }
            else Log("XP", xp.Error);
        }

        public async Task<int?> LoadCurrentStreakAsync(string userId)
        {
            var my = await MyStatsRepository.LoadAsync(database);
            if (my.Success) return my.Value.current_streak;
            var result = await database.SelectAsync<StreakRow>("streaks", "current_streak", "user_id=eq." + Uri.EscapeDataString(userId));
            if (!result.Success) return null;
            return result.Value.Length > 0 ? result.Value[0].current_streak : 0;
        }

        private static void CountProgress(ProfileStats stats, List<ProgressRow> completed, List<LessonRow> lessons, List<UnitRow> units)
        {
            var summary = LearningStats.Completion(
                completed.ConvertAll(row => row.lesson_id),
                lessons.ConvertAll(l => new LessonInfo { Id = l.id, UnitId = l.unit_id }),
                units.ConvertAll(u => new UnitInfo { Id = u.id }));
            stats.PublishedLessons = summary.PublishedLessons;
            stats.CompletedLessons = summary.CompletedLessons;
            stats.TotalUnits = summary.TotalUnits;
            stats.CompletedUnits = summary.CompletedUnits;
        }

        private static void Log(string what, SupabaseError error) =>
            Debug.LogWarning($"[Profile] Couldn't load {what}: {error}");
    }
}
