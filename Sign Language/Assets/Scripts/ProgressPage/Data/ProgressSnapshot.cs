using System;
using System.Collections.Generic;
using SawtakBeidak.Profile;
using SawtakBeidak.Supabase;

namespace SawtakBeidak.ProgressPage
{
    public sealed class ProgressSnapshot
    {
        public bool StreakLoaded;
        public int CurrentStreak;
        public int LongestStreak;

        public bool XpLoaded;
        public long TotalXp;
        public readonly Dictionary<DateTime, long> DailyXp = new Dictionary<DateTime, long>();
        public DateTime? FirstActivityDate;

        public bool CompletionLoaded;
        public CompletionSummary Completion;

        public bool BestScoreLoaded;
        public float? BestScore;

        public bool AchievementsLoaded;
        public List<AchievementInfo> Achievements = new List<AchievementInfo>();

        public TimeZoneInfo TimeZone = TimeZoneInfo.Local;
        public string TimeZoneName = "";
        public string TimeZoneNote = "";

        public DateTime Today => TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZone).Date;

        public bool SessionExpired;
        public readonly List<SupabaseError> Errors = new List<SupabaseError>();
        public bool AnyLoaded => StreakLoaded || XpLoaded || CompletionLoaded || AchievementsLoaded;

        public long XpOn(DateTime day) => DailyXp.TryGetValue(day.Date, out var xp) ? xp : 0;
    }
}
