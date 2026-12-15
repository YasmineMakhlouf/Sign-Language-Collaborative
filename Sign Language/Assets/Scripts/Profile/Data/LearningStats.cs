using System;
using System.Collections.Generic;

namespace SawtakBeidak.Profile
{
    public sealed class LessonInfo
    {
        public string Id;
        public string UnitId;
        public string Title;
        public int SortOrder;
    }

    public sealed class UnitInfo
    {
        public string Id;
        public string Title;
        public int SortOrder;
    }

    public sealed class UnitCompletion
    {
        public UnitInfo Unit;
        public int PublishedLessons;
        public int CompletedLessons;
        public bool IsCompleted => PublishedLessons > 0 && CompletedLessons == PublishedLessons;
        public float Fraction => PublishedLessons > 0 ? CompletedLessons / (float)PublishedLessons : 0f;
    }

    public sealed class CompletionSummary
    {
        public int PublishedLessons;
        public int CompletedLessons;
        public int TotalUnits;
        public int CompletedUnits;
        public List<UnitCompletion> Units = new List<UnitCompletion>();
    }

    public static class LearningStats
    {
        public static long TotalXp(IEnumerable<int> amounts)
        {
            long total = 0;
            foreach (var amount in amounts) total += amount;
            return total;
        }

        public static CompletionSummary Completion(IEnumerable<string> completedLessonIds, IEnumerable<LessonInfo> publishedLessons,
            IEnumerable<UnitInfo> publishedUnits)
        {
            var completed = new HashSet<string>(completedLessonIds);
            var summary = new CompletionSummary();
            var byId = new Dictionary<string, UnitCompletion>();

            var units = new List<UnitInfo>(publishedUnits);
            units.Sort((a, b) => a.SortOrder != b.SortOrder ? a.SortOrder.CompareTo(b.SortOrder)
                : string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase));
            foreach (var unit in units)
            {
                var completion = new UnitCompletion { Unit = unit };
                byId[unit.Id] = completion;
                summary.Units.Add(completion);
            }

            foreach (var lesson in publishedLessons)
            {
                if (!byId.TryGetValue(lesson.UnitId ?? string.Empty, out var unit)) continue;
                unit.PublishedLessons++;
                summary.PublishedLessons++;
                if (completed.Contains(lesson.Id))
                {
                    unit.CompletedLessons++;
                    summary.CompletedLessons++;
                }
            }

            summary.TotalUnits = summary.Units.Count;
            foreach (var unit in summary.Units)
                if (unit.IsCompleted) summary.CompletedUnits++;
            return summary;
        }
    }
}
