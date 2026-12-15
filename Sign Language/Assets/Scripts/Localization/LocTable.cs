using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SawtakBeidak.Localization
{
    public sealed class LocTable
    {
        private readonly Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.Ordinal);

        public int Count => map.Count;
        public IEnumerable<KeyValuePair<string, string>> Entries => map;

        public static readonly LocTable Empty = new LocTable();

        public bool TryGet(string source, out string translated)
        {
            translated = null;
            if (string.IsNullOrEmpty(source)) return false;
            if (map.TryGetValue(source, out translated)) return true;
            if (source.IndexOf('\r') >= 0 && map.TryGetValue(source.Replace("\r\n", "\n"), out translated)) return true;
            return false;
        }

        public bool Contains(string source) => TryGet(source, out _);

        private sealed class Pattern
        {
            public System.Text.RegularExpressions.Regex regex;
            public int[] slots;
            public string target;
            public int literalLength;
            public bool oneWord; // The literal part is one short word ("Sign {0}"): its values are checked.
        }

        private static bool IsNumberLike(string v)
        {
            if (string.IsNullOrEmpty(v)) return false;
            foreach (char c in v)
                if (!(char.IsDigit(c) || char.IsWhiteSpace(c) || ".,:%+-–/·()#".IndexOf(c) >= 0)) return false;
            return true;
        }

        private static bool HasArabic(string v)
        {
            foreach (char c in v) if ((c >= '؀' && c <= 'ۿ') || (c >= 'ﭐ' && c <= 'ﻼ')) return true;
            return false;
        }

        private List<Pattern> patterns;

        public bool TryMatchPattern(string text, Func<string, string> translateValue, out string translated)
        {
            translated = null;
            if (string.IsNullOrEmpty(text)) return false;
            if (patterns == null) BuildPatterns();
            foreach (var p in patterns)
            {
                var m = p.regex.Match(text);
                if (!m.Success) continue;
                var values = new object[p.slots.Length == 0 ? 0 : p.slots.Max() + 1];
                bool accepted = true;
                for (int g = 0; g < p.slots.Length; g++)
                {
                    string v = m.Groups[g + 1].Value;
                    string tv = translateValue != null ? translateValue(v) : v;
                    // "Sign {0}", "Report {0}", "Level {0}": a one-word pattern must not turn arbitrary English into
                    // half-translated text ("Sign Language"). Its value has to be a number, Arabic, an @handle or
                    // itself interface text.
                    if (p.oneWord && !(IsNumberLike(v) || HasArabic(v) || v.StartsWith("@", StringComparison.Ordinal)))
                        accepted = false;
                    values[p.slots[g]] = tv;
                }
                if (!accepted) continue;
                try { translated = string.Format(CultureInfo.InvariantCulture, p.target, values); }
                catch (FormatException) { continue; }
                return true;
            }
            return false;
        }

        private void BuildPatterns()
        {
            var list = new List<Pattern>();
            foreach (var pair in map)
            {
                string key = pair.Key;
                if (key.IndexOf('{') < 0) continue;
                var slots = new List<int>();
                var sb = new StringBuilder("^");
                int literal = 0, i = 0;
                while (i < key.Length)
                {
                    char c = key[i];
                    if (c == '{' && i + 1 < key.Length && key[i + 1] == '{') { sb.Append("\\{"); literal++; i += 2; continue; }
                    if (c == '}' && i + 1 < key.Length && key[i + 1] == '}') { sb.Append("\\}"); literal++; i += 2; continue; }
                    if (c == '{')
                    {
                        int close = key.IndexOf('}', i);
                        string inner = close > i ? key.Substring(i + 1, close - i - 1) : "";
                        int colon = inner.IndexOfAny(new[] { ':', ',' });
                        if (close > i && int.TryParse(colon >= 0 ? inner.Substring(0, colon) : inner, NumberStyles.None,
                                                      CultureInfo.InvariantCulture, out int slot))
                        {
                            slots.Add(slot);
                            sb.Append("(.+?)");
                            i = close + 1;
                            continue;
                        }
                    }
                    sb.Append(System.Text.RegularExpressions.Regex.Escape(c.ToString()));
                    if (!char.IsWhiteSpace(c)) literal++;
                    i++;
                }
                if (slots.Count == 0 || literal < 2) continue;
                sb.Append('$');
                string literalText = System.Text.RegularExpressions.Regex.Replace(key, @"\{\d+(?:[:,][^}]*)?\}", "").Trim();
                bool oneWord = literalText.Length < 9 && literalText.All(char.IsLetter);
                list.Add(new Pattern
                {
                    regex = new System.Text.RegularExpressions.Regex(sb.ToString(),
                        System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
                    slots = slots.ToArray(),
                    target = pair.Value,
                    literalLength = literal,
                    oneWord = oneWord,
                });
            }
            list.Sort((a, b) => b.literalLength.CompareTo(a.literalLength));
            patterns = list;
        }

        public static SortedSet<int> Placeholders(string text)
        {
            var found = new SortedSet<int>();
            if (string.IsNullOrEmpty(text)) return found;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '{') continue;
                if (i + 1 < text.Length && text[i + 1] == '{') { i++; continue; }
                int j = i + 1;
                while (j < text.Length && char.IsDigit(text[j])) j++;
                if (j > i + 1 && j < text.Length && (text[j] == '}' || text[j] == ':' || text[j] == ','))
                    found.Add(int.Parse(text.Substring(i + 1, j - i - 1), CultureInfo.InvariantCulture));
            }
            return found;
        }

        public static LocTable Parse(string json)
        {
            var table = new LocTable();
            foreach (var pair in ReadPairs(json))
            {
                if (pair.Key.StartsWith("__", StringComparison.Ordinal)) continue;
                if (table.map.ContainsKey(pair.Key)) throw new FormatException($"Duplicate key \"{pair.Key}\".");
                table.map[pair.Key] = pair.Value;
            }
            return table;
        }

        public static List<KeyValuePair<string, string>> ReadPairs(string json)
        {
            var pairs = new List<KeyValuePair<string, string>>();
            if (string.IsNullOrWhiteSpace(json)) return pairs;
            int i = 0;
            SkipSpace(json, ref i);
            Expect(json, ref i, '{');
            SkipSpace(json, ref i);
            if (i < json.Length && json[i] == '}') return pairs;
            while (true)
            {
                SkipSpace(json, ref i);
                string key = ReadString(json, ref i);
                SkipSpace(json, ref i);
                Expect(json, ref i, ':');
                SkipSpace(json, ref i);
                string value = ReadString(json, ref i);
                pairs.Add(new KeyValuePair<string, string>(key, value));
                SkipSpace(json, ref i);
                if (i < json.Length && json[i] == ',') { i++; continue; }
                Expect(json, ref i, '}');
                SkipSpace(json, ref i);
                if (i != json.Length) throw new FormatException($"Unexpected text after the object at {i}.");
                return pairs;
            }
        }

        public static string Write(IEnumerable<KeyValuePair<string, string>> pairs)
        {
            var sb = new StringBuilder("{\n");
            bool first = true;
            foreach (var pair in pairs)
            {
                if (!first) sb.Append(",\n");
                first = false;
                sb.Append(' ');
                AppendString(sb, pair.Key);
                sb.Append(": ");
                AppendString(sb, pair.Value);
            }
            return sb.Append("\n}\n").ToString();
        }

        private static void AppendString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s ?? string.Empty)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private static void SkipSpace(string s, ref int i)
        {
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '﻿')) i++;
        }

        private static void Expect(string s, ref int i, char c)
        {
            if (i >= s.Length || s[i] != c) throw new FormatException($"Expected '{c}' at {i}.");
            i++;
        }

        private static string ReadString(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (true)
            {
                if (i >= s.Length) throw new FormatException("Unterminated string.");
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("Unterminated escape.");
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException($"Bad \\u escape at {i}.");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException($"Unknown escape \\{e} at {i}.");
                }
            }
        }
    }
}
