using System.Collections.Generic;

namespace SawtakBeidak.Learning
{
    public sealed class UnitRecord
    {
        public string Id;
        public string Title;
        public string Description;
        public int SortOrder;
    }

    public sealed class LessonRecord
    {
        public string Id;
        public string UnitId;
        public string Title;
        public string Description;
        public int SortOrder;
        public int XpReward;
        public string LessonType;
        public int MaxMistakes;
        public float PassingScore;

        public bool IsQuiz => string.Equals(LessonType, "quiz", System.StringComparison.OrdinalIgnoreCase);
        public bool IsLearn => string.Equals(LessonType, "learn", System.StringComparison.OrdinalIgnoreCase);
    }

    public sealed class LessonProgress
    {
        public string LessonId;
        public string Status;
        public float? BestScore;
        public int? FewestMistakes;

        public bool IsCompleted => string.Equals(Status, "completed", System.StringComparison.OrdinalIgnoreCase);
    }

    public enum LessonAvailability
    {
        Locked,
        Available,
        Completed,
    }

    public sealed class RoadmapLesson
    {
        public LessonRecord Lesson;
        public LessonAvailability Availability;
        public float? BestScore;
        public int Stars;
    }

    public sealed class RoadmapUnit
    {
        public UnitRecord Unit;
        public readonly List<RoadmapLesson> Lessons = new List<RoadmapLesson>();
        public bool Unlocked;
        public bool Completed => Lessons.Count > 0 && Lessons.TrueForAll(l => l.Availability == LessonAvailability.Completed);
    }

    public sealed class RoadmapData
    {
        public readonly List<RoadmapUnit> Units = new List<RoadmapUnit>();
        public bool ProgressLoaded;

        public RoadmapLesson FindLesson(string lessonId)
        {
            foreach (var unit in Units)
                foreach (var lesson in unit.Lessons)
                    if (lesson.Lesson.Id == lessonId) return lesson;
            return null;
        }
    }

    public enum ExerciseKind
    {
        Learn,
        Choice,
    }

    public sealed class SignRecord
    {
        public string Id;
        public string Label;
        public string ThumbnailPath;
        public string Description;
    }

    public sealed class ExerciseOption
    {
        public string Id;
        public int SortOrder;
        public string Text;
        public string MediaPath;
        public string MatchKey;
        public bool? IsCorrect;
    }

    public sealed class Exercise
    {
        public string Id;
        public string Type;
        public ExerciseKind Kind;
        public int SortOrder;
        public string Prompt;
        public string Instructions;
        public string ContentJson;
        public string MediaPath;
        public SignRecord Sign;
        public string RecognitionModelKey;
        public string ExpectedLabel;
        public readonly List<ExerciseOption> Options = new List<ExerciseOption>();

        public bool IsCamera => !string.IsNullOrEmpty(RecognitionModelKey) && !string.IsNullOrEmpty(ExpectedLabel);
        public bool IsMatching => string.Equals(Type, "matching", System.StringComparison.OrdinalIgnoreCase);
        public bool IsGraded => IsCamera || Options.Count > 0;
        public string AnswerFormat;
    }

    public sealed class LessonContent
    {
        public LessonRecord Lesson;
        public readonly List<Exercise> Exercises = new List<Exercise>();
        public readonly List<string> Issues = new List<string>();
        public int SkippedExercises;

        public bool IsPlayable => Exercises.Count > 0;
        public int GradedCount => Exercises.FindAll(e => e.IsGraded).Count;
        public bool AnswersVisible = true;
        public bool RecognitionMetadataAvailable = true;
    }

    public struct MatchPair
    {
        public string OptionId;
        public string Sign;
        public MatchPair(string optionId, string sign) { OptionId = optionId; Sign = sign; }
    }

    public sealed class ExerciseAnswer
    {
        public string ExerciseId;
        public string SelectedOptionId;

        public bool IsCamera;
        public bool CameraSkipped;
        public string ModelKey;
        public string ModelVersion;
        public string RecognizedLabel;
        public float Confidence;

        public bool IsMatching;
        public readonly List<MatchPair> MatchAttempts = new List<MatchPair>();
        public readonly List<MatchPair> MatchFinal = new List<MatchPair>();

        public static ExerciseAnswer Choice(string exerciseId, string optionId) =>
            new ExerciseAnswer { ExerciseId = exerciseId, SelectedOptionId = optionId };

        public static ExerciseAnswer CameraRecognized(string exerciseId, string modelKey, string modelVersion, string label, float confidence) =>
            new ExerciseAnswer { ExerciseId = exerciseId, IsCamera = true, ModelKey = modelKey, ModelVersion = modelVersion,
                                 RecognizedLabel = label, Confidence = confidence };

        public static ExerciseAnswer CameraSkip(string exerciseId) =>
            new ExerciseAnswer { ExerciseId = exerciseId, IsCamera = true, CameraSkipped = true };

        public static ExerciseAnswer Matching(string exerciseId) => new ExerciseAnswer { ExerciseId = exerciseId, IsMatching = true };
    }

    public sealed class LessonCompletionResult
    {
        public string SessionId;
        public float Score;
        public int CorrectAnswers;
        public int GradedExercises;
        public int XpAwarded;
        public bool FirstCompletion;
        public int CurrentStreak;
        public float BestScore;
        public string Status;
        public bool Passed;
        public int Mistakes;
        public int Answered;
        public int MaxMistakes;
        public float PassingScore;
        public bool Replayed;
    }
}
