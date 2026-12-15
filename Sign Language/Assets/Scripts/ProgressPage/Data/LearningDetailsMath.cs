using System;
using System.Globalization;
using SawtakBeidak.Learning;

namespace SawtakBeidak.ProgressPage
{
    public static class LearningDetailsMath
    {
        public static int BestStars(DetailLessonDto lesson)
        {
            if (lesson == null || !lesson.IsQuiz || !lesson.IsCompleted) return 0;
            return lesson.fewest_mistakes >= 0
                ? RoadmapRules.StarsForMistakes(lesson.fewest_mistakes, lesson.max_mistakes)
                : RoadmapRules.StarsFor(lesson.BestScore);
        }

        public static int AttemptStars(DetailAttemptDto attempt, DetailLessonDto lesson)
        {
            if (attempt == null || lesson == null || !attempt.Passed) return 0;
            return RoadmapRules.StarsForMistakes(attempt.mistakes, lesson.max_mistakes);
        }

        public static float? BestScore(DetailLessonDto lesson)
        {
            if (lesson == null) return null;
            float best = Math.Max(lesson.best_score, lesson.best_attempt_score);
            return best >= 0f ? best : (float?)null;
        }

        public static int CompletedLessons(DetailUnitDto unit)
        {
            int count = 0;
            if (unit?.lessons != null)
                foreach (var lesson in unit.lessons)
                    if (lesson != null && lesson.IsCompleted) count++;
            return count;
        }

        public static UnitState StateOf(DetailUnitDto unit)
        {
            if (unit?.lessons == null || unit.lessons.Length == 0) return UnitState.NotStarted;
            int completed = CompletedLessons(unit);
            if (completed == unit.lessons.Length) return UnitState.Completed;
            foreach (var lesson in unit.lessons)
                if (lesson != null && lesson.IsStarted) return UnitState.InProgress;
            return UnitState.NotStarted;
        }

        public static float UnitPercent(DetailUnitDto unit)
        {
            if (unit?.lessons == null || unit.lessons.Length == 0) return 0f;
            return 100f * CompletedLessons(unit) / unit.lessons.Length;
        }

        public static int ActiveMistakes(DetailUnitDto unit)
        {
            int count = 0;
            if (unit?.lessons != null)
                foreach (var lesson in unit.lessons)
                    if (lesson != null) count += Math.Max(0, lesson.active_mistakes);
            return count;
        }

        public static LearningOverview Overview(LearningDetailsDto details)
        {
            var result = new LearningOverview();
            if (details == null) return result;
            result.XpTotal = details.xp_total;
            result.ActiveMistakes = details.active_mistakes;
            result.ResolvedMistakes = details.resolved_mistakes;
            int allLessons = 0, allCompleted = 0;
            foreach (var unit in details.units ?? new DetailUnitDto[0])
            {
                if (unit?.lessons == null || unit.lessons.Length == 0) continue;
                result.UnitsTotal++;
                var state = StateOf(unit);
                if (state == UnitState.Completed) result.UnitsCompleted++;
                else if (state == UnitState.InProgress) result.UnitsInProgress++;
                foreach (var lesson in unit.lessons)
                {
                    if (lesson == null) continue;
                    allLessons++;
                    if (lesson.IsCompleted) allCompleted++;
                    if (lesson.IsQuiz)
                    {
                        result.QuizzesTotal++;
                        result.StarsPossible += 3;
                        if (lesson.attempts_total > 0) result.QuizzesAttempted++;
                        if (lesson.IsCompleted) result.QuizzesPassed++;
                        result.StarsEarned += BestStars(lesson);
                    }
                    else
                    {
                        result.LessonsTotal++;
                        if (lesson.IsCompleted) result.LessonsCompleted++;
                    }
                }
            }
            result.OverallPercent = allLessons > 0 ? 100f * allCompleted / allLessons : 0f;
            return result;
        }

        public static string Percent(float value) =>
            Math.Round((decimal)value, 2).ToString("0.##", CultureInfo.InvariantCulture) + "%";

        public static DateTimeOffset? ParseDate(string value) =>
            !string.IsNullOrEmpty(value) && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
                ? date : (DateTimeOffset?)null;

        public static string DemoSign(AnswerSummaryDto summary, int pair)
        {
            if (summary == null) return null;
            if (summary.IsMatching)
            {
                var pairs = summary.wrong_pairs;
                return pairs != null && pairs.Length > 0 ? pairs[Math.Max(0, Math.Min(pair, pairs.Length - 1))].correct_sign : null;
            }
            return string.IsNullOrEmpty(summary.demo_sign) ? null : summary.demo_sign;
        }
    }
}
