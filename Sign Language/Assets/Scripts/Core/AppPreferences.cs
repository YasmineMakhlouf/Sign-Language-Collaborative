using System;
using UnityEngine;

namespace SawtakBeidak.Core
{
    public static class AppPreferences
    {
        private const string SoundKey = "sawtak.sound_effects";
        private const string RetiredReduceMotionKey = "sawtak.reduce_motion";
        private const string TextScaleKey = "sawtak.text_scale";

        public static readonly float[] TextScales = { 1f, 1.15f, 1.3f };
        public static readonly string[] TextScaleNames = { "Default", "Large", "Larger" };

        public static event Action Changed;
        public static event Action<bool> SoundEffectsChanged;

        public static bool SoundEffectsEnabled
        {
            get => PlayerPrefs.GetInt(SoundKey, 1) == 1;
            set
            {
                bool changed = SoundEffectsEnabled != value;
                PlayerPrefs.SetInt(SoundKey, value ? 1 : 0);
                PlayerPrefs.Save();
                if (changed) SoundEffectsChanged?.Invoke(value);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RemoveRetiredPreferences()
        {
            if (!PlayerPrefs.HasKey(RetiredReduceMotionKey)) return;
            PlayerPrefs.DeleteKey(RetiredReduceMotionKey);
            PlayerPrefs.Save();
        }

        public static int TextScaleIndex
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(TextScaleKey, 0), 0, TextScales.Length - 1);
            set
            {
                PlayerPrefs.SetInt(TextScaleKey, Mathf.Clamp(value, 0, TextScales.Length - 1));
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static float TextScale => TextScales[TextScaleIndex];
    }
}
