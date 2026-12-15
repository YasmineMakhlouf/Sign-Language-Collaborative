using System;
using System.Globalization;
using UnityEngine;

namespace SawtakBeidak.Games
{
    [CreateAssetMenu(menuName = "Idak Sawtak/Sign Game Settings", fileName = "SignGameSettings")]
    public class SignGameSettings : ScriptableObject
    {
        public const string ResourcePath = "Games/SignGameSettings";
        public const int MinQuestionSeconds = 5, MaxQuestionSeconds = 60, MinRoundSeconds = 20, MaxRoundSeconds = 180;

        [Serializable]
        public class ChoiceLevel
        {
            [Range(MinQuestionSeconds, MaxQuestionSeconds), Tooltip("Seconds to answer each question.")] public int questionSeconds = 20;
            [Range(2, 6), Tooltip("Answer buttons shown (the scene has 4).")] public int choices = 4;
        }

        [Serializable]
        public class CameraLevel
        {
            [Range(MinQuestionSeconds, MaxQuestionSeconds), Tooltip("Seconds to sign each target, counted only once the camera and the right recognizer are ready.")]
            public int questionSeconds = 20;
        }

        [Serializable]
        public class PairsLevel
        {
            [Range(2, 8), Tooltip("Pairs in a round (limited by the cards in the scene).")] public int pairs = 3;
            [Range(MinRoundSeconds, MaxRoundSeconds), Tooltip("Seconds to find every pair.")] public int roundSeconds = 60;
        }

        [Serializable]
        public class Levels<T> where T : new()
        {
            public T easy = new T();
            public T medium = new T();
            public T hard = new T();

            public T Get(string difficulty) => difficulty == "hard" ? hard : difficulty == "medium" ? medium : easy;
        }

        [Serializable] public class ChoiceLevels : Levels<ChoiceLevel> { }
        [Serializable] public class CameraLevels : Levels<CameraLevel> { }
        [Serializable] public class PairsLevels : Levels<PairsLevel> { }

        [Header("Guess the Sign")]
        public ChoiceLevels guessTheSign = new ChoiceLevels
        {
            easy = new ChoiceLevel { questionSeconds = 20, choices = 3 },
            medium = new ChoiceLevel { questionSeconds = 12, choices = 4 },
            hard = new ChoiceLevel { questionSeconds = 7, choices = 4 },
        };

        [Header("Match the Signs")]
        public PairsLevels matchTheSigns = new PairsLevels
        {
            easy = new PairsLevel { pairs = 3, roundSeconds = 60 },
            medium = new PairsLevel { pairs = 4, roundSeconds = 45 },
            hard = new PairsLevel { pairs = 5, roundSeconds = 30 },
        };

        [Header("Camera Challenge")]
        public CameraLevels cameraChallenge = new CameraLevels
        {
            easy = new CameraLevel { questionSeconds = 20 },
            medium = new CameraLevel { questionSeconds = 12 },
            hard = new CameraLevel { questionSeconds = 7 },
        };
        [Range(MinQuestionSeconds, MaxQuestionSeconds), Tooltip("No camera question gets less time than this, whatever the difficulty says. " +
            "Recognition needs the hand held steady for 1 s after the sign is found; raise this if Hard is too short on the phone.")]
        public int cameraMinimumSeconds = 7;

        [Header("Memory Game")]
        public PairsLevels memoryGame = new PairsLevels
        {
            easy = new PairsLevel { pairs = 3, roundSeconds = 90 },
            medium = new PairsLevel { pairs = 5, roundSeconds = 60 },
            hard = new PairsLevel { pairs = 8, roundSeconds = 45 },
        };

        [Header("Speed Challenge")]
        [Range(MinRoundSeconds, MaxRoundSeconds), Tooltip("Watch and Guess: seconds for the whole round.")] public int watchAndGuessSeconds = 60;
        [Range(2, 6), Tooltip("Watch and Guess: answer buttons shown.")] public int watchAndGuessChoices = 4;
        [Range(MinRoundSeconds, MaxRoundSeconds), Tooltip("See and Sign: seconds for the whole round, counted once the camera is ready.")]
        public int seeAndSignSeconds = 60;

        [Header("Feedback")]
        [Range(0f, 3f), Tooltip("Speed Challenge: pause after an answer before the next sign.")] public float speedAdvanceSeconds = 0.45f;
        [Range(0f, 3f), Tooltip("See and Sign: pause after a recognized sign before the next target.")] public float signedAdvanceSeconds = 0.6f;
        [Range(0f, 60f), Tooltip("Timers turn to the warning colour below this many seconds.")] public float warnBelowSeconds = 5f;

        private static SignGameSettings current;

        public static SignGameSettings Current
        {
            get
            {
                if (current == null) current = Resources.Load<SignGameSettings>(ResourcePath);
                if (current == null) current = CreateInstance<SignGameSettings>();
                return current;
            }
        }

        public int CameraSeconds(string difficulty) => Mathf.Max(cameraMinimumSeconds, cameraChallenge.Get(difficulty).questionSeconds);

        public static string Json(params (string key, int value)[] values)
        {
            var parts = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
                parts[i] = "\"" + values[i].key + "\":" + values[i].value.ToString(CultureInfo.InvariantCulture);
            return "{" + string.Join(",", parts) + "}";
        }
    }
}
