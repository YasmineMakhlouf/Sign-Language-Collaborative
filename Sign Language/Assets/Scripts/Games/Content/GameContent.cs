using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Games
{
    public enum GameId
    {
        GuessTheSign,
        MatchTheSigns,
        CameraChallenge,
        SpeedChallenge,
        MemoryGame,
        MissingLetter,
    }

    [Serializable]
    public class SignItem
    {
        public string id;
        [Tooltip("Meaning in Arabic (shown in the games when present).")] public string arabicLabel;
        [Tooltip("Meaning in English (used when there's no Arabic label).")] public string englishLabel;
        public string category;
        [Tooltip("Picture of the sign (illustration or photo frame).")] public Sprite image;
        [Tooltip("Optional: public.signs.id of this sign.")] public string supabaseSignId;

        public string Label => !string.IsNullOrWhiteSpace(arabicLabel) ? arabicLabel.Trim() : (englishLabel ?? string.Empty).Trim();
        public bool IsUsable => image != null && Label.Length > 0;
    }

    [Serializable]
    public class ArabicWordEntry
    {
        [Tooltip("The word in Arabic letters, without diacritics (e.g. قطة).")] public string word;
        public string english;
        public string category;
        [Tooltip("A picture that clearly shows this word.")] public Sprite image;
        [Tooltip("Letter positions (0 = first letter) that may be hidden. Empty = any plain letter.")]
        public int[] hideableIndices = Array.Empty<int>();
        [Tooltip("Letters never offered as wrong answers (e.g. ones that would make another real word).")]
        public string blockedChoices = "";
        [Tooltip("Reserved: id of the matching LSL sign (SignItem.id or public.signs.id).")] public string signId;

        public bool IsUsable => image != null && !string.IsNullOrWhiteSpace(word);
    }

    public readonly struct GameAvailability
    {
        public readonly bool Available;
        public readonly string Reason;
        public GameAvailability(bool available, string reason) { Available = available; Reason = reason; }
        public static GameAvailability Ready => new GameAvailability(true, null);
    }

    public interface ISignRecognizer
    {
        bool IsReady { get; }
        System.Threading.Tasks.Task<(string label, float confidence)?> RecognizeAsync(Texture frame);
    }

    public static class GameContent
    {
        public const int MinSignsForChoices = 4;
        public const int MinSignsForMatch = 4;
        public const int MinSignsForMemory = 4;
        public const int MinWordsForMissingLetter = 3;

        public static ISignRecognizer Recognizer { get; set; }

        public static List<SignItem> Signs()
        {
            var library = Resources.Load<SignLibrary>("SignLibrary");
            var result = new List<SignItem>();
            var seen = new HashSet<string>();
            if (library != null)
                foreach (var sign in library.signs)
                    if (sign != null && sign.IsUsable && seen.Add(sign.Label)) result.Add(sign);
            return result;
        }

        public static List<ArabicWordEntry> Words()
        {
            var library = Resources.Load<ArabicWordLibrary>("ArabicWords");
            var result = new List<ArabicWordEntry>();
            if (library != null)
                foreach (var entry in library.words)
                    if (entry != null && entry.IsUsable) result.Add(entry);
            return result;
        }

        public static List<string> WordCategories()
        {
            var categories = new List<string>();
            foreach (var entry in Words())
            {
                string category = string.IsNullOrWhiteSpace(entry.category) ? "Other" : entry.category;
                if (!categories.Contains(category)) categories.Add(category);
            }
            return categories;
        }

        public static GameAvailability Availability(GameId game)
        {
            int signs = Signs().Count;
            string signReason(int needed) =>
                $"Needs at least {needed} sign images with their meanings ({signs} available). " +
                "Add verified LSL sign pictures to Assets/Resources/SignLibrary.asset.";

            switch (game)
            {
                case GameId.GuessTheSign:
                case GameId.SpeedChallenge:
                    return signs >= MinSignsForChoices ? GameAvailability.Ready : new GameAvailability(false, signReason(MinSignsForChoices));
                case GameId.MatchTheSigns:
                    return signs >= MinSignsForMatch ? GameAvailability.Ready : new GameAvailability(false, signReason(MinSignsForMatch));
                case GameId.MemoryGame:
                    return signs >= MinSignsForMemory ? GameAvailability.Ready : new GameAvailability(false, signReason(MinSignsForMemory));
                case GameId.CameraChallenge:
                    if (Recognizer == null || !Recognizer.IsReady)
                        return new GameAvailability(false,
                            "The sign-recognition model isn't integrated into the app yet, so signs can't be checked. " +
                            "This game never pretends to recognize a sign." +
                            (signs == 0 ? " It also needs sign content in the Sign Library." : ""));
                    return signs >= 1 ? GameAvailability.Ready : new GameAvailability(false, signReason(1));
                case GameId.MissingLetter:
                    int words = Words().Count;
                    return words >= MinWordsForMissingLetter ? GameAvailability.Ready
                        : new GameAvailability(false, $"Needs at least {MinWordsForMissingLetter} Arabic words with pictures ({words} available) in Assets/Resources/ArabicWords.asset.");
                default:
                    return new GameAvailability(false, "Unknown game.");
            }
        }
    }
}
