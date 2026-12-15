using System;
using System.Collections.Generic;

namespace SawtakBeidak.Profile
{
    public sealed class ProfileStats
    {
        public bool StreakLoaded;
        public int CurrentStreak;
        public int LongestStreak;

        public bool XpLoaded;
        public long TotalXp;

        public bool ProgressLoaded;
        public int CompletedLessons;
        public int PublishedLessons;
        public int CompletedUnits;
        public int TotalUnits;
    }

    public sealed class AchievementInfo
    {
        public string Code;
        public string Title;
        public string Description;
        public string IconPath;
        public bool Earned;
        public DateTime? EarnedAt;
        public int XpReward;
        public int Progress;
        public int Target = 1;

        public float Fraction => Earned ? 1f : Target <= 0 ? 0f : UnityEngine.Mathf.Clamp01(Progress / (float)Target);
    }

    public sealed class ProfileEdit
    {
        public string DisplayName;
        public string Username;
        public string Bio;
        public string AgeGroup;
        public bool IsPublic;

        public IEnumerable<KeyValuePair<string, object>> ToColumns()
        {
            // Only columns users may change (column privileges also enforce this).
            yield return new KeyValuePair<string, object>("display_name", DisplayName);
            yield return new KeyValuePair<string, object>("username", Username);
            yield return new KeyValuePair<string, object>("bio", Bio);
            yield return new KeyValuePair<string, object>("age_group", AgeGroup);
        }
    }
}
