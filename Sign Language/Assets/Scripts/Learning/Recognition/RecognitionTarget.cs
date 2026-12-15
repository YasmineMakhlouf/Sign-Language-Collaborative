using System.Text.RegularExpressions;
using SawtakBeidak.Learning.Lessons;

namespace SawtakBeidak.Learning.Recognition
{
    public static class RecognitionTarget
    {
        private static readonly Regex ContentModelKey = new Regex("\"recognition_model_key\"\\s*:\\s*\"([a-z0-9_]+)\"", RegexOptions.IgnoreCase);
        private static readonly Regex ContentExpectedLabel = new Regex("\"expected_label\"\\s*:\\s*\"?([^\",}\\s]+)\"?", RegexOptions.IgnoreCase);

        public static bool TryGetModelKey(Exercise exercise, out string key, out string source)
        {
            key = null;
            source = null;
            if (exercise == null) return false;
            if (!string.IsNullOrWhiteSpace(exercise.RecognitionModelKey))
            {
                key = exercise.RecognitionModelKey.Trim();
                source = "exercises.recognition_model_key";
                return true;
            }
            var match = string.IsNullOrEmpty(exercise.ContentJson) ? Match.Empty : ContentModelKey.Match(exercise.ContentJson);
            if (match.Success)
            {
                key = match.Groups[1].Value;
                source = "exercises.content.recognition_model_key";
                return true;
            }
            return false;
        }

        public static bool TryGetExpectedLabel(Exercise exercise, ISignModel model, out string label, out string source)
        {
            label = null;
            source = null;
            if (exercise == null || model == null) return false;

            if (!string.IsNullOrWhiteSpace(exercise.ExpectedLabel))
            {
                label = exercise.ExpectedLabel.Trim();
                source = "exercises.expected_label";
            }
            else
            {
                var match = string.IsNullOrEmpty(exercise.ContentJson) ? Match.Empty : ContentExpectedLabel.Match(exercise.ContentJson);
                if (match.Success)
                {
                    label = match.Groups[1].Value;
                    source = "exercises.content.expected_label";
                }
                else if (model.Key == RecognitionModelKeys.Numbers && ExpectedNumber.TryResolve(exercise, out int number, out string numberSource))
                {
                    label = number.ToString();
                    source = numberSource;
                }
            }

            if (label == null) return false;
            foreach (var c in model.Classes)
                if (c == label) return true;
            source = $"{source} ('{label}' is not a class of {model.Key})";
            label = null;
            return false;
        }
    }
}
