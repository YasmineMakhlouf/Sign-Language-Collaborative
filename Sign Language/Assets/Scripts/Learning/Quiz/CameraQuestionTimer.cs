using SawtakBeidak.Learning.Recognition;

namespace SawtakBeidak.Learning.Quiz
{
    public sealed class CameraQuestionTimer
    {
        public const float AcceptSeconds = 1.0f;
        public const float WrongSeconds = 1.5f;
        public const float RetryPauseSeconds = 1.2f;
        public const float NoHandTipSeconds = 5f;
        public const float SkipAfterSeconds = 20f;
        public const int SkipAfterWrongReadings = 2;
        public const float PromptEverySeconds = 60f;
        public const int QuizAttempts = 2;

        public enum Event { None, Accepted, WrongReading, Failed, ShowPrompt }

        private readonly string target;
        private readonly int maxAttempts;
        private float elapsed;
        private float sincePrompt;
        private float noHandFor;
        private float pauseLeft;
        private string streakLabel;
        private float streakFor;
        private bool wrongStreakCounted;
        private string heldWrongLabel;
        private float releasedFor;
        public const float ReleaseSeconds = 0.5f;

        public int WrongReadings { get; private set; }
        public string LastWrongLabel { get; private set; }
        public float LastWrongConfidence { get; private set; }
        public bool Accepted { get; private set; }
        public bool Failed { get; private set; }
        public bool Finished => Accepted || Failed;
        public bool PromptVisible { get; private set; }
        public bool Paused => pauseLeft > 0f;
        public int MaxAttempts => maxAttempts;
        public int AttemptsLeft => maxAttempts > 0 ? System.Math.Max(0, maxAttempts - WrongReadings) : int.MaxValue;
        public bool ShowNoHandTips => noHandFor >= NoHandTipSeconds;
        public bool SkipAvailable => !Finished && (elapsed >= SkipAfterSeconds || (maxAttempts <= 0 && WrongReadings >= SkipAfterWrongReadings));
        public float AcceptedConfidence { get; private set; }

        public CameraQuestionTimer(string expectedLabel) : this(expectedLabel, 0) { }

        public CameraQuestionTimer(string expectedLabel, int maxAttempts)
        {
            target = expectedLabel;
            this.maxAttempts = maxAttempts;
        }

        public Event Update(float deltaSeconds, SignRecognitionResult result)
        {
            if (Finished) return Event.None;
            elapsed += deltaSeconds;
            if (!PromptVisible) sincePrompt += deltaSeconds;
            noHandFor = result.Status == SignRecognitionStatus.NoHand ? noHandFor + deltaSeconds : 0f;

            if (pauseLeft > 0f)
            {
                pauseLeft -= deltaSeconds;
                ResetStreak();
                return Event.None;
            }

            bool recognized = result.Status == SignRecognitionStatus.Recognized && !string.IsNullOrEmpty(result.Label);
            if (heldWrongLabel != null)
            {
                releasedFor = !recognized || result.Label != heldWrongLabel ? releasedFor + deltaSeconds : 0f;
                if (releasedFor >= ReleaseSeconds) heldWrongLabel = null;
            }

            if (recognized)
            {
                if (result.Label != streakLabel)
                {
                    streakLabel = result.Label;
                    streakFor = 0f;
                    wrongStreakCounted = false;
                }
                streakFor += deltaSeconds;

                if (streakLabel == target && streakFor >= AcceptSeconds)
                {
                    Accepted = true;
                    AcceptedConfidence = result.Confidence;
                    return Event.Accepted;
                }
                if (streakLabel != target && streakFor >= WrongSeconds && !wrongStreakCounted && streakLabel != heldWrongLabel)
                {
                    wrongStreakCounted = true;
                    WrongReadings++;
                    LastWrongLabel = streakLabel;
                    LastWrongConfidence = result.Confidence;
                    heldWrongLabel = streakLabel;
                    releasedFor = 0f;
                    if (maxAttempts > 0 && WrongReadings >= maxAttempts)
                    {
                        Failed = true;
                        return Event.Failed;
                    }
                    pauseLeft = RetryPauseSeconds;
                    return Event.WrongReading;
                }
            }
            else ResetStreak();

            if (!PromptVisible && sincePrompt >= PromptEverySeconds)
            {
                PromptVisible = true;
                return Event.ShowPrompt;
            }
            return Event.None;
        }

        private void ResetStreak()
        {
            streakLabel = null;
            streakFor = 0f;
            wrongStreakCounted = false;
        }

        public void KeepTrying()
        {
            PromptVisible = false;
            sincePrompt = 0f;
        }
    }
}
