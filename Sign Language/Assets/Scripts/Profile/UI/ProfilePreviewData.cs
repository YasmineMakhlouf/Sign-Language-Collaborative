using System;
using UnityEngine;

namespace SawtakBeidak.Profile.UI
{
    [Serializable]
    public class ProfilePreviewData
    {
        public string displayName = "Lina";
        public string username = "lina_sb";
        public string role = "learner";
        [TextArea] public string bio = "Learning Lebanese Sign Language!";
        public string ageGroup = "13-17";
        public bool isPublic = true;
        public Sprite avatar;

        [Header("Sample statistics")]
        public int currentStreak = 12;
        public int totalXp = 1250;
        public int completedLessons = 3;
        public int completedUnits = 1;
        public int totalUnits = 4;

        [Header("Sample achievements")]
        public string[] earnedAchievements = { "First Lesson", "7-Day Streak", "100 XP" };
        public string[] lockedAchievements = { "Coming Soon" };
    }
}
