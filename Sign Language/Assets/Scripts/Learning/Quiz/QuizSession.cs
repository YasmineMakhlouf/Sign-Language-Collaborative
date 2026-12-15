using System;
using System.Collections.Generic;

namespace SawtakBeidak.Learning.Quiz
{
    public sealed class QuizSession
    {
        private readonly List<Exercise> questions;
        private readonly List<ExerciseAnswer> answers = new List<ExerciseAnswer>();

        public LessonRecord Lesson { get; }
        public IReadOnlyList<Exercise> Questions => questions;
        public IReadOnlyList<ExerciseAnswer> Answers => answers;
        public int Index { get; private set; }
        public int Correct { get; private set; }
        public int Mistakes { get; private set; }
        public int Hearts => Lesson.MaxMistakes;
        public int HeartsLeft => Hearts > 0 ? Math.Max(0, Hearts - Mistakes) : int.MaxValue;
        public bool OutOfHearts => Hearts > 0 && Mistakes >= Hearts;
        public bool AllAnswered => answers.Count >= questions.Count;
        public bool IsOver => OutOfHearts || AllAnswered;
        public Exercise Current => IsOver || Index >= questions.Count ? null : questions[Index];
        public float Score => (float)ExactScore(Correct, questions.Count);
        public bool Passed => AllAnswered && !OutOfHearts && MeetsPassingScore(Correct, questions.Count, Lesson.PassingScore);
        public int RequiredCorrect => RequiredCorrectFor(questions.Count, Lesson.PassingScore);
        public int Stars => Passed ? RoadmapRules.StarsForMistakes(Mistakes, Hearts) : 0;

        public static decimal ExactScore(int correct, int total) =>
            total <= 0 ? 0m : Math.Round(100m * correct / total, 2, MidpointRounding.AwayFromZero);

        public static decimal ExactPassingScore(float passingScore) =>
            Math.Round((decimal)passingScore, 2, MidpointRounding.AwayFromZero);

        public static bool MeetsPassingScore(int correct, int total, float passingScore) =>
            ExactScore(correct, total) >= ExactPassingScore(passingScore);

        public static int EffectiveRequiredCorrect(int total, float passingScore, int hearts) =>
            hearts > 0 ? Math.Max(RequiredCorrectFor(total, passingScore), total - (hearts - 1)) : RequiredCorrectFor(total, passingScore);

        public static int RequiredCorrectFor(int total, float passingScore)
        {
            for (int c = 0; c <= total; c++)
                if (MeetsPassingScore(c, total, passingScore)) return c;
            return total + 1;
        }

        public QuizSession(LessonContent content, int seed)
        {
            Lesson = content.Lesson;
            questions = content.Exercises.FindAll(e => e.IsGraded);
            var random = new Random(seed);
            for (int i = questions.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (questions[i], questions[j]) = (questions[j], questions[i]);
            }
        }

        public bool AnswerChoice(ExerciseOption option)
        {
            var exercise = RequireCurrent();
            bool correct = option != null && option.IsCorrect == true;
            Finish(ExerciseAnswer.Choice(exercise.Id, option?.Id), correct);
            return correct;
        }

        public void AnswerCameraRecognized(string modelKey, string modelVersion, string label, float confidence)
        {
            var exercise = RequireCurrent();
            Finish(ExerciseAnswer.CameraRecognized(exercise.Id, modelKey, modelVersion, label, confidence), label == exercise.ExpectedLabel);
        }

        public void SkipCamera()
        {
            var exercise = RequireCurrent();
            Finish(ExerciseAnswer.CameraSkip(exercise.Id), false);
        }

        public void AnswerMatching(MatchingState state)
        {
            var exercise = RequireCurrent();
            if (state == null || state.Exercise != exercise) throw new InvalidOperationException("Matching state is for another question.");
            var answer = ExerciseAnswer.Matching(exercise.Id);
            answer.MatchAttempts.AddRange(state.Attempts);
            answer.MatchFinal.AddRange(state.Final);
            Finish(answer, !state.HadWrongPair && state.IsComplete);
        }

        public void Next()
        {
            if (!IsOver) Index = Math.Min(Index + 1, questions.Count);
        }

        private Exercise RequireCurrent()
        {
            var exercise = Current;
            if (exercise == null) throw new InvalidOperationException("The quiz is over.");
            if (answers.Exists(a => a.ExerciseId == exercise.Id)) throw new InvalidOperationException("This question is already answered.");
            return exercise;
        }

        private void Finish(ExerciseAnswer answer, bool correct)
        {
            answers.Add(answer);
            if (correct) Correct++;
            else Mistakes++;
        }
    }

    public sealed class MatchingState
    {
        private readonly Dictionary<string, string> placed = new Dictionary<string, string>();

        public Exercise Exercise { get; }
        public readonly List<MatchPair> Attempts = new List<MatchPair>();
        public bool HadWrongPair { get; private set; }
        public bool IsComplete => placed.Count == Exercise.Options.Count;

        public MatchingState(Exercise exercise) => Exercise = exercise;

        public bool IsPlaced(string optionId) => placed.ContainsKey(optionId);
        public bool IsSignUsed(string sign) => placed.ContainsValue(sign);

        public IEnumerable<MatchPair> Final
        {
            get { foreach (var pair in placed) yield return new MatchPair(pair.Key, pair.Value); }
        }

        public bool TryPair(ExerciseOption option, string sign, out bool firstMistake)
        {
            firstMistake = false;
            if (option == null || string.IsNullOrEmpty(sign) || IsPlaced(option.Id) || IsSignUsed(sign)) return false;
            Attempts.Add(new MatchPair(option.Id, sign));
            if (option.MatchKey == sign)
            {
                placed[option.Id] = sign;
                return true;
            }
            firstMistake = !HadWrongPair;
            HadWrongPair = true;
            return false;
        }
    }
}
