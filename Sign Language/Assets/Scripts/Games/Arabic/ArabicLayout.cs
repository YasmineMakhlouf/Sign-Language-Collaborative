using System.Text;

namespace SawtakBeidak.Games
{
    public static class ArabicLayout
    {
        public static string VisibleText(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('<') < 0) return text ?? string.Empty;
            var visible = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '<')
                {
                    int end = text.IndexOf('>', i + 1);
                    if (end > i && IsTag(text, i, end)) { i = end; continue; }
                }
                visible.Append(text[i]);
            }
            return visible.ToString();
        }

        public static bool IsTag(string text, int open, int close)
        {
            if (close - open < 2) return false;
            char first = text[open + 1] == '/' && close - open > 2 ? text[open + 2] : text[open + 1];
            if (!((first >= 'a' && first <= 'z') || (first >= 'A' && first <= 'Z') || first == '#')) return false;
            for (int i = open + 1; i < close; i++) if (text[i] == '<' || text[i] == '\n') return false;
            return true;
        }

        public static bool HasLatinLetter(string text)
        {
            foreach (char c in VisibleText(text)) if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return true;
            return false;
        }

        public static bool UseRightToLeft(string text, bool appRightToLeft) =>
            ArabicShaper.ContainsArabic(text) && (appRightToLeft || !HasLatinLetter(text));

        public static string ShapeRightToLeft(string logical)
        {
            if (string.IsNullOrEmpty(logical) || logical.IndexOf('<') >= 0 || !HasLatinLetter(logical)) return ArabicShaper.Shape(logical);
            var result = new StringBuilder(logical.Length + 8);
            int i = 0;
            while (i < logical.Length)
            {
                int start = i;
                if (IsLatin(logical[i]))
                {
                    while (i < logical.Length)
                    {
                        if (IsLatin(logical[i]) || IsDigit(logical[i])) { i++; continue; }
                        int j = i;
                        while (j < logical.Length && IsLatinBridge(logical[j])) j++;
                        if (j > i && j < logical.Length && IsLatin(logical[j])) { i = j; continue; }
                        break;
                    }
                    var run = logical.Substring(start, i - start).ToCharArray();
                    System.Array.Reverse(run);
                    result.Append(run);
                }
                else
                {
                    while (i < logical.Length && !IsLatin(logical[i])) i++;
                    result.Append(ArabicShaper.Shape(logical.Substring(start, i - start)));
                }
            }
            return result.ToString();
        }

        private static bool IsLatin(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        private static bool IsDigit(char c) => c >= '0' && c <= '9';
        private static bool IsLatinBridge(char c) => c == ' ' || c == '-' || c == '\'' || c == '.' || c == '&' || c == '/' || IsDigit(c);
    }
}
