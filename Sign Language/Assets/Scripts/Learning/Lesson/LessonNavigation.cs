using System.Text.RegularExpressions;
using SawtakBeidak.Core;

namespace SawtakBeidak.Learning.Lessons
{
    public static class LessonNavigation
    {
        public static string SelectedLessonId { get; private set; }
        public static string SelectedLessonTitle { get; private set; }

        public static void Open(LessonRecord lesson)
        {
            if (lesson == null || SceneTransition.IsLoading) return;
            SelectedLessonId = lesson.Id;
            SelectedLessonTitle = lesson.Title;
            SceneTransition.Push(lesson.IsQuiz ? SceneNames.Quiz : SceneNames.Lesson);
        }

        public static void Close()
        {
            if (SceneTransition.IsLoading) return;
            if (SceneTransition.CanPop) SceneTransition.Pop();
            else SceneTransition.LoadScene(SceneNames.Roadmap);
        }

        public static bool IsSupported(RoadmapData data, RoadmapLesson lesson) =>
            data != null && lesson?.Lesson != null && (lesson.Lesson.IsQuiz || lesson.Lesson.IsLearn);
    }

    public static class ExpectedNumber
    {
        private static readonly Regex ContentKey = new Regex(
            "\"(expected_class|expected_number|number|target|value|label|answer)\"\\s*:\\s*\"?\\s*(\\d{1,2})\\s*\"?",
            RegexOptions.IgnoreCase);
        private static readonly Regex Digits = new Regex("(?<![\\d.])(\\d{1,2})(?![\\d.])");

        public static bool TryResolve(Exercise exercise, out int number, out string source)
        {
            number = -1;
            source = null;
            if (exercise == null) return false;

            var match = string.IsNullOrEmpty(exercise.ContentJson) ? Match.Empty : ContentKey.Match(exercise.ContentJson);
            if (match.Success && InRange(match.Groups[2].Value, out number))
            {
                source = $"content.{match.Groups[1].Value}";
                return true;
            }
            if (exercise.Sign != null && SingleNumber(ToWesternDigits(exercise.Sign.Label), out number))
            {
                source = "signs.label";
                return true;
            }
            if (SingleNumber(ToWesternDigits(exercise.Prompt), out number))
            {
                source = "prompt";
                return true;
            }
            number = -1;
            return false;
        }

        private static bool SingleNumber(string text, out int number)
        {
            number = -1;
            if (string.IsNullOrEmpty(text)) return false;
            var matches = Digits.Matches(text);
            return matches.Count == 1 && InRange(matches[0].Groups[1].Value, out number);
        }

        private static bool InRange(string digits, out int number) =>
            int.TryParse(digits, out number) && number >= 0 && number <= 10;

        private static string ToWesternDigits(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var chars = text.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] >= '٠' && chars[i] <= '٩') chars[i] = (char)('0' + chars[i] - '٠');
                else if (chars[i] >= '۰' && chars[i] <= '۹') chars[i] = (char)('0' + chars[i] - '۰');
            }
            return new string(chars);
        }
    }
}
