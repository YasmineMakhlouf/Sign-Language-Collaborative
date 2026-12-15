using System;
using System.Collections.Generic;

namespace SawtakBeidak.Learning
{
    public static class RoadmapRules
    {
        public static RoadmapData Build(IEnumerable<UnitRecord> units, IEnumerable<LessonRecord> lessons,
            IDictionary<string, LessonProgress> progress)
        {
            var data = new RoadmapData { ProgressLoaded = progress != null };
            progress = progress ?? new Dictionary<string, LessonProgress>();

            var sortedUnits = new List<UnitRecord>(units);
            sortedUnits.Sort((a, b) => a.SortOrder != b.SortOrder ? a.SortOrder.CompareTo(b.SortOrder)
                : string.CompareOrdinal(a.Id, b.Id));

            var byUnit = new Dictionary<string, RoadmapUnit>();
            foreach (var unit in sortedUnits)
            {
                var roadmapUnit = new RoadmapUnit { Unit = unit };
                byUnit[unit.Id] = roadmapUnit;
                data.Units.Add(roadmapUnit);
            }

            foreach (var lesson in lessons)
                if (lesson.UnitId != null && byUnit.TryGetValue(lesson.UnitId, out var unit))
                    unit.Lessons.Add(new RoadmapLesson { Lesson = lesson });

            bool previousCompleted = true;
            foreach (var unit in data.Units)
            {
                unit.Lessons.Sort((a, b) => a.Lesson.SortOrder != b.Lesson.SortOrder
                    ? a.Lesson.SortOrder.CompareTo(b.Lesson.SortOrder)
                    : string.CompareOrdinal(a.Lesson.Id, b.Lesson.Id));

                foreach (var lesson in unit.Lessons)
                {
                    progress.TryGetValue(lesson.Lesson.Id, out var row);
                    lesson.BestScore = row?.BestScore;
                    if (row != null && row.IsCompleted)
                    {
                        lesson.Availability = LessonAvailability.Completed;
                        lesson.Stars = !lesson.Lesson.IsQuiz ? 0
                            : row.FewestMistakes.HasValue ? StarsForMistakes(row.FewestMistakes.Value, lesson.Lesson.MaxMistakes)
                            : StarsFor(row.BestScore);
                    }
                    else
                    {
                        lesson.Availability = previousCompleted ? LessonAvailability.Available : LessonAvailability.Locked;
                    }
                    previousCompleted = lesson.Availability == LessonAvailability.Completed;
                }

                unit.Unlocked = unit.Lessons.Count > 0 && unit.Lessons[0].Availability != LessonAvailability.Locked;
            }
            return data;
        }

        public static int StarsFor(float? bestScore)
        {
            if (!bestScore.HasValue) return 1;
            if (bestScore.Value >= 99.995f) return 3;
            if (bestScore.Value >= 70f) return 2;
            return 1;
        }

        public static int StarsForMistakes(int mistakes, int hearts)
        {
            if (mistakes <= 0) return 3;
            if (hearts <= 0) return mistakes == 1 ? 2 : 1;
            int heartsLeft = hearts - mistakes;
            return heartsLeft >= 2 ? 2 : 1;
        }
    }

    public static class ExerciseValidator
    {
        public static bool Validate(Exercise exercise, out string problem)
        {
            if (string.IsNullOrWhiteSpace(exercise.Id))
            {
                problem = "missing id";
                return false;
            }
            if (string.IsNullOrWhiteSpace(exercise.Type))
            {
                problem = "missing type";
                return false;
            }

            bool hasMedia = !string.IsNullOrWhiteSpace(exercise.MediaPath) || exercise.Sign != null;
            bool hasText = !string.IsNullOrWhiteSpace(exercise.Prompt) || !string.IsNullOrWhiteSpace(exercise.Instructions);

            if (exercise.IsMatching && exercise.Options.Exists(o => string.IsNullOrEmpty(o.MatchKey)))
            {
                problem = "a matching option has no match_key";
                return false;
            }

            if (exercise.Kind == ExerciseKind.Choice)
            {
                if (exercise.Options.Count < 2)
                {
                    problem = $"only {exercise.Options.Count} option(s); a question needs at least 2";
                    return false;
                }
                int correct = 0;
                bool answersKnown = exercise.Options.Exists(o => o.IsCorrect.HasValue);
                var seenIds = new HashSet<string>();
                foreach (var option in exercise.Options)
                {
                    if (string.IsNullOrWhiteSpace(option.Id) || !seenIds.Add(option.Id))
                    {
                        problem = "an option has a missing or duplicate id";
                        return false;
                    }
                    if (string.IsNullOrWhiteSpace(option.Text) && string.IsNullOrWhiteSpace(option.MediaPath))
                    {
                        problem = $"option {option.Id} has neither text nor media";
                        return false;
                    }
                    if (option.IsCorrect == true) correct++;
                }
                if (answersKnown && correct == 0)
                {
                    problem = "no option is marked correct";
                    return false;
                }
                if (!hasText && !hasMedia)
                {
                    problem = "no prompt, instructions, media or sign to ask about";
                    return false;
                }
            }
            else if (!hasText && !hasMedia)
            {
                problem = "a learn card with no prompt, instructions, media or sign";
                return false;
            }

            problem = null;
            return true;
        }

        public static bool HasSingleCorrectAnswer(Exercise exercise) =>
            exercise.Kind != ExerciseKind.Choice || exercise.IsMatching
            || exercise.Options.FindAll(o => o.IsCorrect == true).Count == 1;
    }
}
