using System.Collections.Generic;
using RTLTMPro;

namespace SawtakBeidak.Games
{
    /// <summary>
    /// Arabic shaping + right-to-left ordering, built on the project's existing RTLTMPro package (RTLSupport):
    /// every letter gets its contextual form (initial / medial / final, lam-alef ligatures) and the text is ordered
    /// for a TMP label with isRightToLeftText = true, exactly as the RTLTextMeshPro component does.
    /// One addition: RTLTMPro encodes stand-alone letters as isolated presentation forms (U+FE8D...), which none
    /// of the project's fonts contain. They're mapped back to the plain letters, whose glyph IS the isolated shape,
    /// so single letters and letters after non-joining letters render instead of showing boxes.
    /// No Unity dependencies (unit-testable). Strings are never reversed manually.
    /// </summary>
    public static class ArabicShaper
    {
        private static readonly FastStringBuilder Buffer = new FastStringBuilder(RTLSupport.DefaultBufferSize);
        private static Dictionary<char, char> isolatedToBase;

        public static string Shape(string logical)
        {
            if (string.IsNullOrEmpty(logical)) return logical ?? string.Empty;
            lock (Buffer)
            {
                Buffer.Clear();
                RTLSupport.FixRTL(logical, Buffer, false, true, true);
                Buffer.Reverse();
                return RestorePlainIsolatedLetters(Buffer.ToString());
            }
        }

        public static bool ContainsArabic(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text)
                if ((c >= '؀' && c <= 'ۿ') || (c >= 'ﭐ' && c <= '﻿')) return true;
            return false;
        }

        private static string RestorePlainIsolatedLetters(string shaped)
        {
            if (isolatedToBase == null) BuildMap();
            var chars = shaped.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (isolatedToBase.TryGetValue(chars[i], out var plain)) chars[i] = plain;
            return new string(chars);
        }

        // The isolated presentation forms RTLTMPro emits (its ArabicIsolatedLetters enum, which is internal to the
        // package) and the plain letter for each, index by index.
        private const string IsolatedForms =
            "ﺀﺁﺃﺅﺇﺉﺍﺏﺓﺕﺙﺝﺡﺥﺩﺫﺭﺯﺱﺵﺹ" +
            "ﺽﻁﻅﻉﻍﻑﻕﻙﻝﻡﻥﻩﻭﻯﻱﯼﭖﭺﮊﮎﮒ";
        private const string PlainLetters =
            "ءآأؤإئابةتثجحخدذرزسشص" +
            "ضطظعغفقكلمنهوىيیپچژکگ";

        private static void BuildMap()
        {
            var map = new Dictionary<char, char>();
            for (int i = 0; i < IsolatedForms.Length; i++) map[IsolatedForms[i]] = PlainLetters[i];
            isolatedToBase = map;
        }
    }
}
