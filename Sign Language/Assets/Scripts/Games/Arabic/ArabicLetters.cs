using System.Collections.Generic;

namespace SawtakBeidak.Games
{
    public static class ArabicLetters
    {
        public const string Alphabet = "ابتثجحخدذرزسشصضطظعغفقكلمنهوي";

        private const string RightJoiningOnly = "اأإآدذرزوؤةى";

        private const string NonJoining = "ء";

        private static readonly string[] LookAlikeGroups =
        {
            "بتثني", "جحخ", "دذ", "رز", "سش", "صض", "طظ", "عغ", "فق", "كل", "مه", "وي",
        };

        public static bool IsLetter(char c) => (c >= 'ء' && c <= 'ي') || c == 'ٱ';

        public static bool JoinsToNext(char c) => IsLetter(c) && RightJoiningOnly.IndexOf(c) < 0 && NonJoining.IndexOf(c) < 0;

        public static bool JoinsToPrevious(char c) => IsLetter(c) && NonJoining.IndexOf(c) < 0;

        public static IEnumerable<char> LookAlikes(char c)
        {
            foreach (var group in LookAlikeGroups)
            {
                if (group.IndexOf(c) < 0) continue;
                foreach (var other in group)
                    if (other != c) yield return other;
            }
        }

        public static bool IsHideableByDefault(char c) => Alphabet.IndexOf(c) >= 0;
    }
}
