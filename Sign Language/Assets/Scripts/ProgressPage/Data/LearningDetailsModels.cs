using System;

namespace SawtakBeidak.ProgressPage
{
    [Serializable]
    public class LearningDetailsDto
    {
        public DetailUnitDto[] units = new DetailUnitDto[0];
        public int xp_total;
        public int active_mistakes;
        public int resolved_mistakes;
    }

    [Serializable]
    public class DetailUnitDto
    {
        public string id;
        public string title;
        public string description;
        public int sort_order;
        public DetailLessonDto[] lessons = new DetailLessonDto[0];
    }

    [Serializable]
    public class DetailLessonDto
    {
        public string id;
        public string title;
        public string description;
        public string lesson_type;
        public int sort_order;
        public int xp_reward;
        public int max_mistakes;
        public float passing_score;
        public int graded;
        public string status;
        public float best_score = -1f;
        public int progress_attempts;
        public string first_completed_at;
        public string last_played_at;
        public int attempts_total;
        public int attempts_passed;
        public float best_attempt_score = -1f;
        public int fewest_mistakes = -1;
        public int active_mistakes;
        public int resolved_mistakes;
        public DetailAttemptDto[] attempts = new DetailAttemptDto[0];

        public bool IsQuiz => string.Equals(lesson_type, "quiz", StringComparison.OrdinalIgnoreCase);
        public bool IsCompleted => string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase);
        public bool IsStarted => IsCompleted || progress_attempts > 0 || attempts_total > 0 || !string.IsNullOrEmpty(status);
        public float? BestScore => best_score >= 0f ? best_score : (float?)null;
        public DetailAttemptDto Latest => attempts != null && attempts.Length > 0 ? attempts[0] : null;
    }

    [Serializable]
    public class DetailAttemptDto
    {
        public string session_id;
        public string status;
        public float score;
        public int correct;
        public int answered;
        public int mistakes;
        public int xp;
        public string completed_at;

        public bool Passed => string.Equals(status, "completed", StringComparison.OrdinalIgnoreCase);
    }

    [Serializable]
    public class AnswerSummaryDto
    {
        public string kind;
        public string type;
        public string answer_format;
        public string prompt;
        public string sign_label;
        public string expected_label;
        public string correct_text;
        public string chosen_text;
        public string demo_sign;
        public bool skipped;
        public WrongPairDto[] wrong_pairs = new WrongPairDto[0];

        public bool IsCamera => kind == "camera";
        public bool IsMatching => kind == "matching";
        public bool IsSignChoice => kind == "sign_choice";
    }

    [Serializable]
    public class WrongPairDto
    {
        public string item;
        public string correct_sign;
        public string chosen_sign;
    }

    [Serializable]
    public class ReviewMistakeDto
    {
        public string exercise_id;
        public string lesson_id;
        public string lesson_title;
        public string unit_id;
        public string unit_title;
        public string status;
        public int wrong_count;
        public string first_wrong_at;
        public string last_wrong_at;
        public string resolved_at;
        public AnswerSummaryDto summary = new AnswerSummaryDto();

        public bool IsActive => status == "active";
    }

    [Serializable]
    public class AttemptAnswerDto
    {
        public string exercise_id;
        public int sort_order;
        public bool is_correct;
        public string review_status;
        public AnswerSummaryDto summary = new AnswerSummaryDto();
    }

    public enum UnitState
    {
        NotStarted,
        InProgress,
        Completed,
    }

    public sealed class LearningOverview
    {
        public int UnitsTotal;
        public int UnitsCompleted;
        public int UnitsInProgress;
        public int LessonsTotal;
        public int LessonsCompleted;
        public int QuizzesTotal;
        public int QuizzesAttempted;
        public int QuizzesPassed;
        public int StarsEarned;
        public int StarsPossible;
        public int XpTotal;
        public int ActiveMistakes;
        public int ResolvedMistakes;
        public float OverallPercent;
    }
}
