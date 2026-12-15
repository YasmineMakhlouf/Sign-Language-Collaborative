using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Learning.Character
{
    public class CharacterMaterialMap : ScriptableObject
    {
        [Serializable]
        public class Pair
        {
            public string originalName;
            public Material replacement;
        }

        public List<Pair> pairs = new List<Pair>();

        public Material Find(string originalName)
        {
            foreach (var pair in pairs)
                if (pair != null && pair.originalName == originalName) return pair.replacement;
            return null;
        }
    }
}
