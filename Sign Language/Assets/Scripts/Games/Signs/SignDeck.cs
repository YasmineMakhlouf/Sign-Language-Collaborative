using System.Collections.Generic;
using SawtakBeidak.Learning;
using SawtakBeidak.Learning.Recognition;

namespace SawtakBeidak.Games
{
    public enum SignDeckKind { Numbers, Letters, Health, Mixed }

    public static class SignDeck
    {
        public const string NumbersModel = RecognitionModelKeys.Numbers;
        public const string LettersModel = RecognitionModelKeys.Alphabet;
        public const string HealthModel = RecognitionModelKeys.Health;

        public static readonly SignDeckKind[] Categories = { SignDeckKind.Numbers, SignDeckKind.Letters, SignDeckKind.Health };

        private static readonly string[] NumberLabels = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10" };

        public static IReadOnlyList<string> Labels(SignDeckKind kind)
        {
            var labels = new List<string>();
            if (kind == SignDeckKind.Numbers || kind == SignDeckKind.Mixed) labels.AddRange(NumberLabels);
            if (kind == SignDeckKind.Letters || kind == SignDeckKind.Mixed)
                foreach (var letter in LetterCatalog.All) labels.Add(letter.Id);
            if (kind == SignDeckKind.Health || kind == SignDeckKind.Mixed)
                foreach (var sign in HealthCatalog.All) labels.Add(sign.Id);
            return labels;
        }

        public static string Display(string label) => LetterCatalog.IsLetter(label) ? LetterCatalog.Display(label) : label ?? string.Empty;

        public static string ModelKey(SignDeckKind kind) =>
            kind == SignDeckKind.Numbers ? NumbersModel : kind == SignDeckKind.Letters ? LettersModel
            : kind == SignDeckKind.Health ? HealthModel : null;

        public static string ServerName(SignDeckKind kind) =>
            kind == SignDeckKind.Numbers ? "numbers" : kind == SignDeckKind.Letters ? "letters" : kind == SignDeckKind.Health ? "health" : "mixed";

        public static string Title(SignDeckKind kind) =>
            kind == SignDeckKind.Numbers ? "Numbers" : kind == SignDeckKind.Letters ? "Letters" : kind == SignDeckKind.Health ? "Health" : "Mixed";

        public static SignDeckKind? CategoryOf(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            if (HealthCatalog.IsHealthSign(label)) return SignDeckKind.Health;
            if (LetterCatalog.IsLetter(label)) return SignDeckKind.Letters;
            foreach (var n in NumberLabels) if (n == label) return SignDeckKind.Numbers;
            return null;
        }

        public static SignDeckKind? ParseCategory(string serverName)
        {
            foreach (var kind in Categories) if (ServerName(kind) == serverName) return kind;
            return null;
        }

        public static bool Contains(SignDeckKind kind, string label)
        {
            var category = CategoryOf(label);
            return category.HasValue && (kind == SignDeckKind.Mixed || kind == category.Value);
        }
    }
}
