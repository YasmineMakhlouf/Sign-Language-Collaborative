using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Roadmap
{
    public static class LevelUnlockMemory
    {
        private const string Prefix = "sawtak.unlock_seen.";

        public static HashSet<string> Load(string userId)
        {
            if (string.IsNullOrEmpty(userId) || !PlayerPrefs.HasKey(Prefix + userId)) return null;
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in PlayerPrefs.GetString(Prefix + userId, string.Empty).Split(','))
                if (!string.IsNullOrWhiteSpace(id)) set.Add(id.Trim());
            return set;
        }

        public static void Save(string userId, IEnumerable<string> lessonIds)
        {
            if (string.IsNullOrEmpty(userId)) return;
            PlayerPrefs.SetString(Prefix + userId, string.Join(",", lessonIds));
            PlayerPrefs.Save();
        }

        public static List<string> NewlyUnlocked(HashSet<string> seen, IEnumerable<string> unlockedInOrder)
        {
            var fresh = new List<string>();
            if (seen == null) return fresh;
            foreach (var id in unlockedInOrder)
                if (!string.IsNullOrEmpty(id) && !seen.Contains(id) && !fresh.Contains(id)) fresh.Add(id);
            return fresh;
        }
    }
}
