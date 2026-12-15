using System;

namespace SawtakBeidak.Games
{
    public sealed class GameSession
    {
        public const int DefaultHearts = 3;
        public const int PointsPerCorrect = 10;

        public int Score { get; private set; }
        public int Correct { get; private set; }
        public int Mistakes { get; private set; }
        public int MaxHearts { get; }
        public int HeartsLeft => Math.Max(0, MaxHearts - Mistakes);
        public bool UsesHearts => MaxHearts > 0;
        public bool OutOfHearts => UsesHearts && HeartsLeft == 0;
        public int Answered => Correct + Mistakes;

        public int AccuracyPercent => Answered == 0 ? 0 : (int)Math.Round(100.0 * Correct / Answered);

        public GameSession(int maxHearts = DefaultHearts)
        {
            MaxHearts = Math.Max(0, maxHearts);
        }

        public void RecordCorrect(int points = PointsPerCorrect)
        {
            Correct++;
            Score += Math.Max(0, points);
        }

        public void RecordMistake() => Mistakes++;
    }

    public readonly struct GameResult
    {
        public readonly string Title;
        public readonly int Score;
        public readonly int Correct;
        public readonly int Mistakes;
        public readonly int Accuracy;
        public readonly bool Completed;

        public GameResult(string title, GameSession session, bool completed)
        {
            Title = title;
            Score = session.Score;
            Correct = session.Correct;
            Mistakes = session.Mistakes;
            Accuracy = session.AccuracyPercent;
            Completed = completed;
        }
    }
}
