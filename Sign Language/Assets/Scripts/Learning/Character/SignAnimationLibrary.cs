using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Learning.Character
{
    [CreateAssetMenu(menuName = "Idak Sawtak/Sign Animation Library", fileName = "SignAnimationLibrary")]
    public class SignAnimationLibrary : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("Letters: the sign's identifier (e.g. \"bb\", \"haa\", \"toot\"), the same as the alphabet model's class " +
                     "and Letter_<key>.anim. Leave empty for a number.")]
            public string key = "";
            [Tooltip("The number this clip signs (0–10). Ignored when Key is set.")] public int number;
            [Tooltip("Humanoid clip (works on Sima through Unity's humanoid retargeting).")] public AnimationClip clip;
            [Tooltip("Tick only after the sign was checked against a reliable LSL source or signer.")] public bool verified;
            [Tooltip("Who/what it was verified against (signer name, video, dictionary page).")] public string verifiedAgainst;
            [Tooltip("Play once and hold the last frame, instead of looping.")] public bool holdLastFrame = true;
        }

        public List<Entry> entries = new List<Entry>();

        public Entry GetVerified(int number)
        {
            foreach (var entry in entries)
                if (entry != null && string.IsNullOrEmpty(entry.key) && entry.number == number && Usable(entry))
                    return entry;
            return null;
        }

        public Entry GetVerified(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            if (int.TryParse(label, out int number)) return GetVerified(number);
            foreach (var entry in entries)
                if (entry != null && entry.key == label && Usable(entry)) return entry;
            return null;
        }

        private static bool Usable(Entry entry) => entry.verified && entry.clip != null && entry.clip.isHumanMotion;
    }
}
