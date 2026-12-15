using System;
using System.Collections.Generic;
using SawtakBeidak.Learning;

namespace SawtakBeidak.Games
{
    public sealed class MissingLetterQuestion
    {
        public const char SlotGlyph = '_';
        public const char Tatweel = 'ـ';

        public string Word { get; }
        public int HiddenIndex { get; }
        public char Answer => Word[HiddenIndex];
        public string AnswerSign { get; }

        public string Prefix => Word.Substring(0, HiddenIndex);
        public string Suffix => Word.Substring(HiddenIndex + 1);

        private MissingLetterQuestion(string word, int hiddenIndex, string answerSign)
        {
            Word = word;
            HiddenIndex = hiddenIndex;
            AnswerSign = answerSign;
        }

        public static string SignFor(char letter)
        {
            foreach (var l in LetterCatalog.All)
                if (l.Arabic.Length == 1 && l.Arabic[0] == letter) return l.Id;
            return null;
        }

        public const float SlotRaiseEm = 0.17f;

        public bool ConnectsFromPrefix => HiddenIndex > 0 && ArabicLetters.JoinsToNext(Word[HiddenIndex - 1]) && ArabicLetters.JoinsToPrevious(Answer);

        public bool ConnectsToSuffix => HiddenIndex < Word.Length - 1 && ArabicLetters.JoinsToNext(Answer) && ArabicLetters.JoinsToPrevious(Word[HiddenIndex + 1]);

        public string MaskedWord(string slotColorHex = null, float slotRaiseEm = 0f)
        {
            bool validColor = slotColorHex != null && slotColorHex.Length == 7 && slotColorHex[0] == '#';
            string slot = SlotGlyph.ToString();
            if (slotRaiseEm > 0f)
                slot = "<voffset=" + slotRaiseEm.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "em>" + slot + "</voffset>";
            if (validColor) slot = $"<color={slotColorHex}>{slot}</color>";
            return Prefix + (ConnectsFromPrefix ? Tatweel.ToString() : "") + slot + (ConnectsToSuffix ? Tatweel.ToString() : "") + Suffix;
        }

        public static MissingLetterQuestion Create(string word, Random random, IList<int> allowedIndices = null)
        {
            var candidates = SignablePositions(word, allowedIndices);
            if (candidates.Count == 0) return null;
            int index = candidates[random.Next(candidates.Count)];
            return new MissingLetterQuestion(word, index, SignFor(word[index]));
        }

        public static MissingLetterQuestion FromItem(string word, int hiddenIndex, string missingChar, string expectedLabel, out string problem)
        {
            problem = null;
            if (string.IsNullOrEmpty(word) || hiddenIndex < 0 || hiddenIndex >= word.Length) { problem = "position outside the word"; return null; }
            if (string.IsNullOrEmpty(missingChar) || missingChar.Length != 1 || word[hiddenIndex] != missingChar[0])
            { problem = $"the letter at position {hiddenIndex} isn't '{missingChar}'"; return null; }
            string sign = SignFor(word[hiddenIndex]);
            if (sign == null) { problem = $"U+{(int)word[hiddenIndex]:X4} has no trained sign"; return null; }
            if (sign != expectedLabel) { problem = $"expected sign '{expectedLabel}' doesn't match the letter's sign '{sign}'"; return null; }
            return new MissingLetterQuestion(word, hiddenIndex, sign);
        }

        public static List<int> SignablePositions(string word, IList<int> allowedIndices = null)
        {
            var result = new List<int>();
            if (string.IsNullOrEmpty(word)) return result;
            if (allowedIndices != null && allowedIndices.Count > 0)
            {
                foreach (int i in allowedIndices)
                    if (i >= 0 && i < word.Length && SignFor(word[i]) != null && !result.Contains(i)) result.Add(i);
            }
            else
            {
                for (int i = 0; i < word.Length; i++)
                    if (SignFor(word[i]) != null) result.Add(i);
            }
            return result;
        }

        public static void Shuffle<T>(IList<T> list, Random random)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
