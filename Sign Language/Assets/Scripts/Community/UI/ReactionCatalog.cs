using System;
using UnityEngine;

namespace SawtakBeidak.Community.UI
{
    [CreateAssetMenu(menuName = "Idak Sawtak/Reaction Catalog", fileName = "ReactionCatalog")]
    public class ReactionCatalog : ScriptableObject
    {
        public const string ResourcePath = "UI/ReactionCatalog";

        [Serializable]
        public class Reaction
        {
            public string key;
            public string label;
            public Sprite icon;
            public Color color = Color.white;
        }

        public Reaction[] reactions = Defaults();

        private static ReactionCatalog cached;

        public static ReactionCatalog Load()
        {
            if (cached != null) return cached;
            cached = Resources.Load<ReactionCatalog>(ResourcePath);
            if (cached == null) cached = CreateInstance<ReactionCatalog>();
            return cached;
        }

        public Reaction Find(string key)
        {
            if (reactions == null) return null;
            foreach (var reaction in reactions) if (reaction != null && reaction.key == key) return reaction;
            return null;
        }

        public string Label(string key) => Find(key)?.label ?? key;

        public static Reaction[] Defaults() => new[]
        {
            new Reaction { key = "like", label = "Like", color = new Color32(0x7E, 0xC8, 0xFF, 0xFF) },
            new Reaction { key = "love", label = "Love", color = new Color32(0xFF, 0x7A, 0x9A, 0xFF) },
            new Reaction { key = "laugh", label = "Haha", color = new Color32(0xFF, 0xC9, 0x4A, 0xFF) },
            new Reaction { key = "wow", label = "Wow", color = new Color32(0xFF, 0xB3, 0x5C, 0xFF) },
            new Reaction { key = "sad", label = "Sad", color = new Color32(0x9F, 0xB7, 0xFF, 0xFF) },
            new Reaction { key = "clap", label = "Bravo", color = new Color32(0xC9, 0xB2, 0xFF, 0xFF) },
        };
    }
}
