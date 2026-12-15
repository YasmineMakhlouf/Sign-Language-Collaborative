using System;
using UnityEngine;

namespace SawtakBeidak.Gamification
{
    [CreateAssetMenu(menuName = "Idak Sawtak/Achievement Icon Set", fileName = "AchievementIcons")]
    public class AchievementIconSet : ScriptableObject
    {
        public const string ResourcePath = "UI/AchievementIcons";

        [Serializable]
        public class Entry
        {
            public string key;
            public Sprite icon;
            public Color color = Color.white;
        }

        public Entry[] icons = Array.Empty<Entry>();
        [Tooltip("Shown for an unknown key.")] public Sprite fallbackIcon;
        public Color fallbackColor = new Color32(0xFF, 0xC9, 0x4A, 0xFF);
        [Tooltip("Shown on locked badges.")] public Sprite lockedIcon;

        private static AchievementIconSet cached;

        public static AchievementIconSet Load()
        {
            if (cached != null) return cached;
            cached = Resources.Load<AchievementIconSet>(ResourcePath);
            return cached;
        }

        public static (Sprite icon, Color color) For(string key, Sprite fallback = null, Color? fallbackColor = null)
        {
            var set = Load();
            if (set != null && set.icons != null)
                foreach (var entry in set.icons)
                    if (entry != null && entry.key == key && entry.icon != null) return (entry.icon, entry.color);
            if (set != null && set.fallbackIcon != null) return (set.fallbackIcon, set.fallbackColor);
            return (fallback, fallbackColor ?? new Color32(0xFF, 0xC9, 0x4A, 0xFF));
        }
    }
}
