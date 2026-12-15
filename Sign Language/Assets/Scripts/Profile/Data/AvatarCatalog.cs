using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Profile
{
    [CreateAssetMenu(menuName = "Idak Sawtak/Avatar Catalog", fileName = "AvatarCatalog")]
    public class AvatarCatalog : ScriptableObject
    {
        public const string ResourcePath = "AvatarCatalog";

        public static readonly (string file, string name)[] ExpectedAvatars =
        {
            ("avatar_purple_cat", "Purple Cat"),
            ("avatar_lavender_bunny", "Lavender Bunny"),
            ("avatar_baby_fox", "Baby Fox"),
            ("avatar_panda", "Panda"),
            ("avatar_little_dragon", "Little Dragon"),
            ("avatar_axolotl", "Axolotl"),
            ("avatar_owl", "Owl"),
            ("avatar_fantasy_creature", "Fantasy Creature"),
        };

        [Serializable]
        public class AvatarOption
        {
            public string id;
            public string displayName;
            public Sprite sprite;
        }

        [SerializeField, Tooltip("Shown when a user hasn't picked an avatar (the app mascot).")]
        private Sprite defaultAvatar;
        [SerializeField] private List<AvatarOption> avatars = new List<AvatarOption>();

        public Sprite DefaultAvatar => defaultAvatar;
        public IReadOnlyList<AvatarOption> Avatars => avatars;

        public void SetAvatars(List<AvatarOption> options) => avatars = options;
        public void SetDefaultAvatar(Sprite sprite) => defaultAvatar = sprite;

        private static AvatarCatalog cached;

        public static AvatarCatalog Load() => cached != null ? cached : cached = Resources.Load<AvatarCatalog>(ResourcePath);
    }
}
