using System;
using System.Collections.Generic;
using System.Text;

namespace SawtakBeidak.Learning
{
    public static class LetterCatalog
    {
        public readonly struct Letter
        {
            public readonly string Id;
            public readonly string Arabic;
            public readonly int Level;
            public Letter(string id, string arabic, int level) { Id = id; Arabic = arabic; Level = level; }
        }

        public static readonly IReadOnlyList<Letter> All = new[]
        {
            new Letter("aleff", "ا", 1), new Letter("bb", "ب", 1), new Letter("taa", "ت", 1), new Letter("thaa", "ث", 1), new Letter("jeem", "ج", 1),
            new Letter("haa", "ح", 2), new Letter("khaa", "خ", 2), new Letter("dal", "د", 2), new Letter("thal", "ذ", 2), new Letter("ra", "ر", 2),
            new Letter("zay", "ز", 3), new Letter("seen", "س", 3), new Letter("sheen", "ش", 3), new Letter("saad", "ص", 3), new Letter("dhad", "ض", 3),
            new Letter("ta", "ط", 4), new Letter("dha", "ظ", 4), new Letter("ain", "ع", 4), new Letter("ghain", "غ", 4), new Letter("fa", "ف", 4),
            new Letter("gaaf", "ق", 5), new Letter("kaaf", "ك", 5), new Letter("laam", "ل", 5), new Letter("meem", "م", 5), new Letter("nun", "ن", 5),
            new Letter("ha", "ه", 6), new Letter("waw", "و", 6), new Letter("ya", "ي", 6), new Letter("la", "لا", 6), new Letter("al", "ال", 6), new Letter("toot", "ة", 6),
        };

        private static Dictionary<string, Letter> byId;

        private static Dictionary<string, Letter> ById
        {
            get
            {
                if (byId != null) return byId;
                var map = new Dictionary<string, Letter>(StringComparer.Ordinal);
                foreach (var letter in All) map.Add(letter.Id, letter);
                return byId = map;
            }
        }

        public static bool TryGet(string id, out Letter letter)
        {
            letter = default;
            return !string.IsNullOrEmpty(id) && ById.TryGetValue(id, out letter);
        }

        public static bool IsLetter(string id) => !string.IsNullOrEmpty(id) && ById.ContainsKey(id);

        public static string Display(string label) => TryGet(label, out var letter) ? letter.Arabic : label;

        public static string ClipName(string label) =>
            IsLetter(label) ? "Letter_" + label : int.TryParse(label, out int n) && n >= 0 && n <= 10 ? "Number_" + n : null;
    }

    /// <summary>
    /// Arabic inside an otherwise left-to-right label (e.g. "Sign the letter لا"). TextMesh Pro doesn't shape Arabic or
    /// reorder mixed text, so every run of Arabic letters is shaped (contextual forms, lam-alef ligature) and put in
    /// the visual order an LTR label draws. Text without Arabic is returned unchanged. The shaping function is passed
    /// in (Games.ArabicShaper.Shape in the app) so this stays testable without Unity.
    /// </summary>
    public static class InlineArabic
    {
        public static bool IsArabicLetter(char c) => (c >= 'ء' && c <= 'ي') || (c >= 'ﭐ' && c <= 'ﻼ');

        private static bool IsArabicRunChar(char c) =>
            IsArabicLetter(c) || c == 'ـ' || (c >= 'ً' && c <= 'ٟ') || c == 'ٰ' || c == '،' || c == '؛' || c == '؟';

        private static bool IsBridge(char c) =>
            c == ' ' || c == '-' || c == '‐' || c == '‑' || c == '–' || c == '—' || c == '_' || c == '.' || c == ',' ||
            c == ':' || c == ';' || c == '!' || c == '?' || c == '/' || c == '&' || c == '·' || c == '\'' || c == '"' ||
            (c >= '0' && c <= '9') || (c >= '٠' && c <= '٩');

        public static string Fix(string text, Func<string, string> shapeForRightToLeft)
        {
            if (string.IsNullOrEmpty(text) || shapeForRightToLeft == null) return text ?? string.Empty;
            StringBuilder result = null;
            int i = 0;
            while (i < text.Length)
            {
                if (!IsArabicLetter(text[i])) { result?.Append(text[i]); i++; continue; }
                if (result == null) result = new StringBuilder(text.Length).Append(text, 0, i);
                int start = i;
                while (i < text.Length)
                {
                    if (IsArabicRunChar(text[i])) { i++; continue; }
                    int j = i;
                    while (j < text.Length && IsBridge(text[j])) j++;
                    if (j > i && j < text.Length && IsArabicLetter(text[j])) { i = j; continue; }
                    break;
                }
                var shaped = shapeForRightToLeft(text.Substring(start, i - start)).ToCharArray();
                Array.Reverse(shaped);
                result.Append(shaped);
            }
            return result == null ? text : result.ToString();
        }
    }
}
