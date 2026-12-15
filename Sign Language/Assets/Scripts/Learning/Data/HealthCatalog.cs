using System;
using System.Collections.Generic;

namespace SawtakBeidak.Learning
{
    public static class HealthCatalog
    {
        public readonly struct Sign
        {
            public readonly string Id;
            public readonly int Level;
            public Sign(string id, int level) { Id = id; Level = level; }
        }

        public static readonly IReadOnlyList<Sign> All = new[]
        {
            new Sign("Cough", 1), new Sign("Fever", 1), new Sign("Oxygen", 1), new Sign("Pain", 1),
        };

        private static readonly HashSet<string> Ids = new HashSet<string>(StringComparer.Ordinal) { "Cough", "Fever", "Oxygen", "Pain" };

        public static bool IsHealthSign(string label) => !string.IsNullOrEmpty(label) && Ids.Contains(label);

        public static string ClipName(string id) => "Health_" + id.ToLowerInvariant();
    }
}
