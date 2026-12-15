using System;
using System.Collections.Generic;
using System.Text;

namespace SawtakBeidak.SignUniverse
{
    public enum NameIssue { None, Empty, TooLong, InvalidCharacters, TooManyWords, UnsupportedLetters, TooShort }

    public sealed class NameSpelling
    {
        public NameIssue Issue { get; internal set; }
        public bool Ok => Issue == NameIssue.None;
        public string Name { get; internal set; } = string.Empty;
        public string Plain { get; internal set; } = string.Empty;
        public IReadOnlyList<string> Letters { get; internal set; } = Array.Empty<string>();
        public string Unsupported { get; internal set; } = string.Empty;
        public string Suggestion { get; internal set; }
    }

    public static class ArabicNameSpeller
    {
        public const int MaxCharacters = 40;
        public const int MinLetters = 2;
        public const int MaxLetters = 16;
        public const int MaxSpaces = 2;

        private const string Supported = "ابتثجحخدذرزسشصضطظعغفقكلمنهوية";
        private static readonly string[] Ids =
        {
            "aleff", "bb", "taa", "thaa", "jeem", "haa", "khaa", "dal", "thal", "ra", "zay", "seen", "sheen", "saad", "dhad",
            "ta", "dha", "ain", "ghain", "fa", "gaaf", "kaaf", "laam", "meem", "nun", "ha", "waw", "ya", "toot",
        };
        private const string Unsupported = "أإآٱءئؤىپچژگکی";

        public static bool IsDiacritic(char c) => (c >= 'ً' && c <= 'ْ') || c == 'ٰ';
        public const char Tatweel = 'ـ';

        private static bool IsSeparator(char c) =>
            c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\v' || c == '\f' ||
            c == '‌' || c == '‍' || c == '‎' || c == '‏';

        public static string ArabicFor(string id)
        {
            if (id == "la") return "لا";
            int i = Array.IndexOf(Ids, id);
            return i >= 0 ? Supported[i].ToString() : id;
        }

        public static NameSpelling Spell(string input)
        {
            var result = new NameSpelling();
            if (input == null) return Fail(result, NameIssue.Empty);

            string name;
            try { name = input.Normalize(NormalizationForm.FormC); }
            catch (Exception) { name = input; }

            var sb = new StringBuilder(name.Length);
            bool pendingSpace = false;
            foreach (char c in name)
            {
                if (IsSeparator(c)) { pendingSpace = true; continue; }
                if (pendingSpace && sb.Length > 0) sb.Append(' ');
                pendingSpace = false;
                sb.Append(c);
            }
            name = sb.ToString();
            result.Name = name;
            if (name.Length == 0) return Fail(result, NameIssue.Empty);
            if (CodePoints(name) > MaxCharacters) return Fail(result, NameIssue.TooLong);

            int spaces = 0;
            foreach (char c in name)
            {
                if (c == ' ') { spaces++; continue; }
                if (c == Tatweel || IsDiacritic(c)) continue;
                if (Supported.IndexOf(c) < 0 && Unsupported.IndexOf(c) < 0) return Fail(result, NameIssue.InvalidCharacters);
            }
            if (spaces > MaxSpaces) return Fail(result, NameIssue.TooManyWords);

            var plain = new StringBuilder(name.Length);
            foreach (char c in name)
                if (c != Tatweel && !IsDiacritic(c)) plain.Append(c);
            result.Plain = plain.ToString();
            if (result.Plain.Replace(" ", "").Length == 0) return Fail(result, NameIssue.Empty);

            var bad = new StringBuilder();
            var fix = new StringBuilder(name.Length);
            bool fixable = true;
            foreach (char c in name)
            {
                if (Unsupported.IndexOf(c) >= 0)
                {
                    if (bad.ToString().IndexOf(c) < 0) bad.Append(c);
                    string replacement = c == 'أ' || c == 'إ' || c == 'آ' || c == 'ٱ' ? "ا"
                        : c == 'ى' || c == 'ی' ? "ي" : c == 'ک' ? "ك" : null;
                    if (replacement == null) fixable = false;
                    else fix.Append(replacement);
                }
                else fix.Append(c);
            }
            if (bad.Length > 0)
            {
                result.Unsupported = bad.ToString();
                result.Suggestion = fixable ? fix.ToString() : null;
                return Fail(result, NameIssue.UnsupportedLetters);
            }

            var letters = new List<string>();
            string p = result.Plain;
            for (int i = 0; i < p.Length;)
            {
                char c = p[i];
                if (c == ' ') { i++; continue; }
                if (c == 'ل' && i + 1 < p.Length && p[i + 1] == 'ا') { letters.Add("la"); i += 2; continue; }
                letters.Add(Ids[Supported.IndexOf(c)]);
                i++;
            }
            result.Letters = letters;
            if (letters.Count < MinLetters) return Fail(result, NameIssue.TooShort);
            if (letters.Count > MaxLetters) return Fail(result, NameIssue.TooLong);
            result.Issue = NameIssue.None;
            return result;
        }

        public static NameIssue FromServerCode(string code)
        {
            switch (code)
            {
                case "empty": return NameIssue.Empty;
                case "too_long": return NameIssue.TooLong;
                case "invalid_characters": return NameIssue.InvalidCharacters;
                case "too_many_words": return NameIssue.TooManyWords;
                case "unsupported_letters": return NameIssue.UnsupportedLetters;
                case "too_short": return NameIssue.TooShort;
                default: return NameIssue.None;
            }
        }

        public static string ServerCode(NameIssue issue)
        {
            switch (issue)
            {
                case NameIssue.Empty: return "empty";
                case NameIssue.TooLong: return "too_long";
                case NameIssue.InvalidCharacters: return "invalid_characters";
                case NameIssue.TooManyWords: return "too_many_words";
                case NameIssue.UnsupportedLetters: return "unsupported_letters";
                case NameIssue.TooShort: return "too_short";
                default: return "ok";
            }
        }

        private static int CodePoints(string s)
        {
            int n = 0;
            foreach (char c in s) if (!char.IsLowSurrogate(c)) n++;
            return n;
        }

        private static NameSpelling Fail(NameSpelling r, NameIssue issue)
        {
            r.Issue = issue;
            r.Letters = Array.Empty<string>();
            return r;
        }
    }
}
