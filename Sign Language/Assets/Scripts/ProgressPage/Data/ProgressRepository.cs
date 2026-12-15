using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using SawtakBeidak.Profile;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.ProgressPage
{
    public sealed class ProgressRepository
    {
        [Serializable] private class StreakRow { public int current_streak; public int longest_streak; }
        [Serializable] private class XpRow { public int amount; public string created_at; }
        [Serializable] private class ProgressRow { public string lesson_id; }
        [Serializable] private class ScoreRow { public float best_score; }
        [Serializable] private class LessonRow { public string id; public string unit_id; public string title; public int sort_order; }
        [Serializable] private class UnitRow { public string id; public string title; public int sort_order; }
        [Serializable] private class SettingsRow { public string timezone; }

        private readonly SupabaseDatabase database;
        private readonly AchievementRepository achievements;

        public ProgressRepository(SupabaseDatabase database)
        {
            this.database = database;
            achievements = new AchievementRepository(database);
        }

        public async Task<ProgressSnapshot> LoadAsync(string userId)
        {
            string user = "user_id=eq." + Uri.EscapeDataString(userId);

            var streakTask = database.SelectAsync<StreakRow>("streaks", "current_streak,longest_streak", user);
            var xpTask = database.SelectAllAsync<XpRow>("xp_transactions", "amount,created_at", user, "created_at.asc,id.asc");
            var completedTask = database.SelectAllAsync<ProgressRow>("user_progress", "lesson_id", user + "&status=eq.completed", "lesson_id.asc");
            var bestTask = database.SelectAsync<ScoreRow>("user_progress", "best_score",
                user + "&best_score=not.is.null&order=best_score.desc&limit=1");
            var lessonsTask = database.SelectAllAsync<LessonRow>("lessons", "id,unit_id,title,sort_order", "is_published=eq.true", "id.asc");
            var unitsTask = database.SelectAllAsync<UnitRow>("units", "id,title,sort_order", "is_published=eq.true", "id.asc");
            var badgesTask = achievements.LoadAsync(userId);
            var settingsTask = database.SelectAsync<SettingsRow>("user_settings", "timezone", user);
            var myStatsTask = Profile.MyStatsRepository.LoadAsync(database);

            await Task.WhenAll(streakTask, xpTask, completedTask, bestTask, lessonsTask, unitsTask, badgesTask, settingsTask, myStatsTask);

            var snapshot = new ProgressSnapshot();
            ResolveTimeZone(snapshot, settingsTask.Result);

            var streak = streakTask.Result;
            if (Track(snapshot, streak.Success, streak.Error, "streak"))
            {
                snapshot.StreakLoaded = true;
                if (streak.Value.Length > 0)
                {
                    snapshot.CurrentStreak = streak.Value[0].current_streak;
                    snapshot.LongestStreak = streak.Value[0].longest_streak;
                }
            }
            if (myStatsTask.Result.Success)
            {
                snapshot.StreakLoaded = true;
                snapshot.CurrentStreak = myStatsTask.Result.Value.current_streak;
                snapshot.LongestStreak = myStatsTask.Result.Value.longest_streak;
            }

            var xp = xpTask.Result;
            if (Track(snapshot, xp.Success, xp.Error, "XP"))
            {
                snapshot.XpLoaded = true;
                snapshot.TotalXp = LearningStats.TotalXp(xp.Value.ConvertAll(r => r.amount));
                foreach (var row in xp.Value)
                {
                    if (row.amount <= 0) continue;
                    if (!DateTimeOffset.TryParse(row.created_at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
                        continue;
                    var day = TimeZoneInfo.ConvertTime(at, snapshot.TimeZone).Date;
                    snapshot.DailyXp[day] = snapshot.XpOn(day) + row.amount;
                    if (snapshot.FirstActivityDate == null || day < snapshot.FirstActivityDate) snapshot.FirstActivityDate = day;
                }
            }

            var completed = completedTask.Result;
            var lessons = lessonsTask.Result;
            var units = unitsTask.Result;
            if (Track(snapshot, completed.Success && lessons.Success && units.Success,
                    completed.Error ?? lessons.Error ?? units.Error, "lessons/units"))
            {
                snapshot.CompletionLoaded = true;
                snapshot.Completion = LearningStats.Completion(
                    completed.Value.ConvertAll(r => r.lesson_id),
                    lessons.Value.ConvertAll(l => new LessonInfo { Id = l.id, UnitId = l.unit_id, Title = l.title, SortOrder = l.sort_order }),
                    units.Value.ConvertAll(u => new UnitInfo { Id = u.id, Title = u.title, SortOrder = u.sort_order }));
            }

            var best = bestTask.Result;
            if (Track(snapshot, best.Success, best.Error, "best score"))
            {
                snapshot.BestScoreLoaded = true;
                snapshot.BestScore = best.Value.Length > 0 ? best.Value[0].best_score : (float?)null;
            }

            var badges = badgesTask.Result;
            if (Track(snapshot, badges.Success, badges.Error, "achievements"))
            {
                snapshot.AchievementsLoaded = true;
                snapshot.Achievements = badges.Value;
            }

            return snapshot;
        }

        private static void ResolveTimeZone(ProgressSnapshot snapshot, SupabaseResult<SettingsRow[]> settings)
        {
            string name = null;
            if (!settings.Success)
            {
                Debug.LogWarning($"[Progress] Couldn't read user_settings.timezone ({settings.Error}). " +
                                 $"Using {TimeZoneResolver.DatabaseDefault}. See Supabase/04_user_settings_read_policy.sql.");
                snapshot.TimeZoneNote = "Days use Beirut time (your timezone setting couldn't be loaded).";
            }
            else if (settings.Value.Length == 0 || string.IsNullOrWhiteSpace(settings.Value[0].timezone))
            {
                Debug.Log("[Progress] No user_settings row visible; using the default timezone " + TimeZoneResolver.DatabaseDefault + ".");
            }
            else name = settings.Value[0].timezone;

            if (TimeZoneResolver.TryResolve(name ?? TimeZoneResolver.DatabaseDefault, out var zone))
            {
                snapshot.TimeZone = zone;
                snapshot.TimeZoneName = name ?? TimeZoneResolver.DatabaseDefault;
            }
            else
            {
                snapshot.TimeZone = TimeZoneInfo.Local;
                snapshot.TimeZoneName = TimeZoneInfo.Local.Id;
                snapshot.TimeZoneNote = "Days use this device's timezone.";
                Debug.LogWarning($"[Progress] Timezone '{name ?? TimeZoneResolver.DatabaseDefault}' isn't known on this device; using the device timezone.");
            }
        }

        private static bool Track(ProgressSnapshot snapshot, bool success, SupabaseError error, string what)
        {
            if (success) return true;
            snapshot.Errors.Add(error);
            if (error != null && (error.Kind == SupabaseErrorKind.SessionExpired || error.Kind == SupabaseErrorKind.NotSignedIn))
                snapshot.SessionExpired = true;
            Debug.LogWarning($"[Progress] Couldn't load {what}: {error}");
            return false;
        }
    }
}
