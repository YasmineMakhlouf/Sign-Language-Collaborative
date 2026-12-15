using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Learning
{
    /// <summary>
    /// Reads published learning content: public.units, public.lessons, public.exercises (+ exercise_options, signs).
    /// Requests use the signed-in user's token, so the database's RLS policies decide what is visible.
    /// Ids and free-form columns are cast to text in the query (::text), so the app works whether they are
    /// uuid/bigint or jsonb/text in the database.
    /// </summary>
    public sealed class LearningContentRepository
    {
        [Serializable] private class UnitRow { public string id; public string title; public string description; public int sort_order; }

        [Serializable]
        private class LessonRow
        {
            public string id;
            public string unit_id;
            public string title;
            public string description;
            public int sort_order;
            public int xp_reward;
            public string lesson_type;
            public bool is_published;
            public int max_mistakes;
            public float passing_score;
        }

        [Serializable] private class OptionRow { public string id; public int sort_order; public string option_text; public bool is_correct; public string media_path; public string match_key; }
        [Serializable] private class ContentFields { public string answer_format; }
        [Serializable] private class SignRow { public string id; public string label; public string thumbnail_path; public string description; }

        [Serializable]
        private class ExerciseRow
        {
            public string id;
            public string type;
            public int sort_order;
            public string prompt;
            public string instructions;
            public string content;
            public string media_path;
            public string sign_id;
            public string recognition_model_key;
            public string expected_label;
            public OptionRow[] exercise_options;
            public SignRow signs;
        }

        private const string UnitColumns = "id:id::text,title,description,sort_order";
        private const string LessonColumns = "id:id::text,unit_id:unit_id::text,title,description,sort_order,xp_reward,lesson_type:lesson_type::text,is_published,max_mistakes,passing_score";
        private const string ExerciseColumns =
            "id:id::text,type:type::text,sort_order,prompt,instructions,content:content::text,media_path,sign_id:sign_id::text," +
            "signs(id:id::text,label,thumbnail_path,description),";
        // Added by Supabase/11_recognition_metadata.sql. Before it runs, PostgREST rejects them (42703) and the
        // exercises are read again without them.
        private const string RecognitionColumns = "recognition_model_key:recognition_model_key::text,expected_label,";
        private const string OptionsWithAnswers = "exercise_options(id:id::text,sort_order,option_text,is_correct,media_path,match_key)";
        private const string OptionsWithoutAnswers = "exercise_options(id:id::text,sort_order,option_text,media_path,match_key)";

        private readonly SupabaseDatabase database;

        public LearningContentRepository(SupabaseDatabase database) => this.database = database;

        public async Task<SupabaseResult<List<UnitRecord>>> GetPublishedUnitsAsync()
        {
            var result = await database.SelectAllAsync<UnitRow>("units", UnitColumns, "is_published=eq.true", "sort_order.asc.nullslast,id.asc");
            if (!result.Success) return SupabaseResult<List<UnitRecord>>.Fail(result.Error);
            return SupabaseResult<List<UnitRecord>>.Ok(result.Value.ConvertAll(ToUnit));
        }

        public async Task<SupabaseResult<List<LessonRecord>>> GetPublishedLessonsAsync()
        {
            var result = await database.SelectAllAsync<LessonRow>("lessons", LessonColumns, "is_published=eq.true",
                "unit_id.asc,sort_order.asc.nullslast,id.asc");
            if (!result.Success) return SupabaseResult<List<LessonRecord>>.Fail(result.Error);
            return SupabaseResult<List<LessonRecord>>.Ok(result.Value.ConvertAll(ToLesson));
        }

        public async Task<SupabaseResult<LessonContent>> GetLessonContentAsync(string lessonId)
        {
            if (string.IsNullOrWhiteSpace(lessonId)) return SupabaseResult<LessonContent>.Ok(null);
            string id = Uri.EscapeDataString(lessonId);

            var lessonResult = await database.SelectAsync<LessonRow>("lessons", LessonColumns, $"id=eq.{id}&is_published=eq.true&limit=1");
            if (!lessonResult.Success) return SupabaseResult<LessonContent>.Fail(lessonResult.Error);
            if (lessonResult.Value.Length == 0) return SupabaseResult<LessonContent>.Ok(null);

            var content = new LessonContent { Lesson = ToLesson(lessonResult.Value[0]) };

            string filter = $"lesson_id=eq.{id}&order=sort_order.asc.nullslast,id.asc";
            string Columns(bool answers) =>
                ExerciseColumns + (content.RecognitionMetadataAvailable ? RecognitionColumns : "") + (answers ? OptionsWithAnswers : OptionsWithoutAnswers);

            var exercises = await database.SelectAsync<ExerciseRow>("exercises", Columns(true), filter);
            if (!exercises.Success && exercises.Error.Kind == SupabaseErrorKind.NotConfigured)
            {
                content.RecognitionMetadataAvailable = false;
                Debug.Log("[Lessons] exercises.recognition_model_key / expected_label don't exist yet " +
                          "(Supabase/11_recognition_metadata.sql not run); reading exercises without them.");
                exercises = await database.SelectAsync<ExerciseRow>("exercises", Columns(true), filter);
            }
            if (!exercises.Success && exercises.Error.Kind == SupabaseErrorKind.PermissionDenied)
            {
                content.AnswersVisible = false;
                exercises = await database.SelectAsync<ExerciseRow>("exercises", Columns(false), filter);
            }
            if (!exercises.Success) return SupabaseResult<LessonContent>.Fail(exercises.Error);

            foreach (var row in exercises.Value)
            {
                var exercise = ToExercise(row, content.AnswersVisible);
                if (ExerciseValidator.Validate(exercise, out string problem))
                {
                    if (!ExerciseValidator.HasSingleCorrectAnswer(exercise))
                        content.Issues.Add($"Exercise {exercise.Id} ({exercise.Type}) has more than one correct option.");
                    content.Exercises.Add(exercise);
                }
                else
                {
                    content.SkippedExercises++;
                    content.Issues.Add($"Skipped exercise {row.id ?? "(no id)"} ({row.type ?? "no type"}): {problem}.");
                }
            }

            if (exercises.Value.Length == 0) content.Issues.Add("This lesson has no exercises yet.");
            foreach (var issue in content.Issues) Debug.LogWarning($"[Lessons] '{content.Lesson.Title}': {issue}");
            return SupabaseResult<LessonContent>.Ok(content);
        }

        private static UnitRecord ToUnit(UnitRow row) => new UnitRecord
        {
            Id = row.id,
            Title = string.IsNullOrWhiteSpace(row.title) ? "Unit" : row.title.Trim(),
            Description = row.description,
            SortOrder = row.sort_order,
        };

        private static LessonRecord ToLesson(LessonRow row) => new LessonRecord
        {
            Id = row.id,
            UnitId = row.unit_id,
            Title = string.IsNullOrWhiteSpace(row.title) ? "Lesson" : row.title.Trim(),
            Description = row.description,
            SortOrder = row.sort_order,
            XpReward = row.xp_reward,
            LessonType = row.lesson_type,
            MaxMistakes = Math.Max(0, row.max_mistakes),
            PassingScore = row.passing_score,
        };

        private static Exercise ToExercise(ExerciseRow row, bool answersVisible)
        {
            var options = row.exercise_options ?? Array.Empty<OptionRow>();
            var exercise = new Exercise
            {
                Id = row.id,
                Type = row.type?.Trim(),
                Kind = options.Length > 0 ? ExerciseKind.Choice : ExerciseKind.Learn,
                SortOrder = row.sort_order,
                Prompt = row.prompt,
                Instructions = row.instructions,
                ContentJson = row.content,
                MediaPath = row.media_path,
                RecognitionModelKey = string.IsNullOrWhiteSpace(row.recognition_model_key) ? null : row.recognition_model_key.Trim(),
                ExpectedLabel = string.IsNullOrWhiteSpace(row.expected_label) ? null : row.expected_label.Trim(),
                AnswerFormat = ReadAnswerFormat(row.content),
                // JsonUtility fills a missing embedded object with an empty instance, so check the id.
                Sign = row.signs != null && !string.IsNullOrEmpty(row.signs.id)
                    ? new SignRecord { Id = row.signs.id, Label = row.signs.label, ThumbnailPath = row.signs.thumbnail_path, Description = row.signs.description }
                    : null,
            };

            foreach (var option in options)
                exercise.Options.Add(new ExerciseOption
                {
                    Id = option.id,
                    SortOrder = option.sort_order,
                    Text = option.option_text,
                    MediaPath = option.media_path,
                    MatchKey = string.IsNullOrWhiteSpace(option.match_key) ? null : option.match_key.Trim(),
                    IsCorrect = answersVisible ? option.is_correct : (bool?)null,
                });
            exercise.Options.Sort((a, b) => a.SortOrder != b.SortOrder ? a.SortOrder.CompareTo(b.SortOrder) : string.CompareOrdinal(a.Id, b.Id));
            return exercise;
        }

        private static string ReadAnswerFormat(string contentJson)
        {
            if (string.IsNullOrWhiteSpace(contentJson) || !contentJson.TrimStart().StartsWith("{")) return null;
            try
            {
                string format = JsonUtility.FromJson<ContentFields>(contentJson)?.answer_format;
                return string.IsNullOrWhiteSpace(format) ? null : format.Trim().ToLowerInvariant();
            }
            catch (ArgumentException) { return null; }
        }
    }
}
