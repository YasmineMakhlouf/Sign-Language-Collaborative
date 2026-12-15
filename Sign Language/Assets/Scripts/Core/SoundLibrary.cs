using System;
using UnityEngine;

namespace SawtakBeidak.Core
{
    public enum Sfx
    {
        Click,
        Notification,
        Correct,
        Incorrect,
        LessonComplete,
        LevelUnlock,
        Achievement,
    }

    [CreateAssetMenu(menuName = "Idak Sawtak/Sound Library", fileName = "SoundLibrary")]
    public class SoundLibrary : ScriptableObject
    {
        public const string ResourcePath = "Audio/SoundLibrary";

        [Serializable]
        public class Entry
        {
            public Sfx cue;
            public AudioClip clip;
            [Range(0f, 1f)] public float volume = 0.8f;
            [Tooltip("0 = play the whole clip. Otherwise the clip fades out after this many seconds.")]
            [Min(0f)] public float maxSeconds;
            [Tooltip("Requests closer together than this are ignored (stops repeated recognition sounds).")]
            [Min(0f)] public float minInterval = 0.08f;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public Entry Get(Sfx cue)
        {
            foreach (var entry in entries)
                if (entry != null && entry.cue == cue) return entry;
            return null;
        }

        public Entry[] Entries => entries;
    }
}
