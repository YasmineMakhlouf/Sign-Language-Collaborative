using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Learning
{
    public sealed class LessonProgressRepository
    {
        public const string SubmitFunction = "submit_lesson";
        public const string SubmitAttemptFunction = "submit_lesson_attempt";

        [Serializable] private class ProgressRow { public string lesson_id; public string status; public string best_score; }
        [Serializable] private class SessionRow { public string lesson_id; public int mistakes_used; }

        [Serializable]
        private class SubmitResponse
        {
            public string session_id;
            public float score;
            public int correct_answers;
            public int graded_exercises;
            public int xp_awarded;
            public bool first_completion;
            public int current_streak;
            public float best_score;
            public string status;
            public bool passed;
            public int mistakes;
            public int answered;
            public int max_mistakes;
            public float passing_score;
            public bool replayed;
        }

        private static readonly HashSet<string> Submitting = new HashSet<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Submitting.Clear();

        private readonly SupabaseDatabase database;

        public LessonProgressRepository(SupabaseDatabase database) => this.database = database;

        public async Task<SupabaseResult<Dictionary<string, LessonProgress>>> GetProgressAsync(string userId)
        {
            if (string.IsNullOrEmpty(userId))
                return SupabaseResult<Dictionary<string, LessonProgress>>.Fail(SupabaseErrorKind.NotSignedIn);

            var result = await database.SelectAllAsync<ProgressRow>("user_progress",
                "lesson_id:lesson_id::text,status:status::text,best_score:best_score::text",
                "user_id=eq." + Uri.EscapeDataString(userId), "lesson_id.asc");
            if (!result.Success) return SupabaseResult<Dictionary<string, LessonProgress>>.Fail(result.Error);

            var map = new Dictionary<string, LessonProgress>();
            foreach (var row in result.Value)
            {
                if (string.IsNullOrEmpty(row.lesson_id)) continue;
                map[row.lesson_id] = new LessonProgress
                {
                    LessonId = row.lesson_id,
                    Status = row.status,
                    BestScore = float.TryParse(row.best_score, NumberStyles.Float, CultureInfo.InvariantCulture, out float score)
                        ? score : (float?)null,
                };
            }

            var sessions = await database.SelectAllAsync<SessionRow>("lesson_sessions", "lesson_id:lesson_id::text,mistakes_used",
                "user_id=eq." + Uri.EscapeDataString(userId) + "&status=eq.completed", "lesson_id.asc");
            if (sessions.Success)
            {
                foreach (var s in sessions.Value)
                    if (s != null && !string.IsNullOrEmpty(s.lesson_id) && map.TryGetValue(s.lesson_id, out var p))
                        p.FewestMistakes = p.FewestMistakes.HasValue ? Math.Min(p.FewestMistakes.Value, s.mistakes_used) : s.mistakes_used;
            }
            else Debug.LogWarning("[Roadmap] Couldn't load quiz attempts for stars; using the best score instead. " + sessions.Error);
            return SupabaseResult<Dictionary<string, LessonProgress>>.Ok(map);
        }

        public async Task<SupabaseResult<LessonCompletionResult>> SubmitLessonAsync(string lessonId, IList<ExerciseAnswer> answers, string attemptKey = null)
        {
            if (string.IsNullOrWhiteSpace(lessonId))
                return SupabaseResult<LessonCompletionResult>.Fail(SupabaseErrorKind.InvalidInput, "Missing lesson id.");
            if (!Submitting.Add(lessonId))
                return SupabaseResult<LessonCompletionResult>.Fail(SupabaseErrorKind.Conflict, "This lesson is already being saved.");

            try
            {
                string args = BuildArgs(lessonId, answers);
                SupabaseResult<string> response;
                if (!string.IsNullOrEmpty(attemptKey))
                {
                    response = await database.RpcAsync(SubmitAttemptFunction, WithAttemptKey(args, attemptKey));
                    if (!response.Success && response.Error.Kind == SupabaseErrorKind.NotConfigured)
                    {
                        Debug.LogWarning("[Lessons] submit_lesson_attempt isn't installed yet (migration 20261124100000); saving without the retry guard.");
                        response = await database.RpcAsync(SubmitFunction, args);
                    }
                }
                else response = await database.RpcAsync(SubmitFunction, args);
                if (!response.Success)
                {
                    if (response.Error.Kind == SupabaseErrorKind.NotConfigured)
                        Debug.LogWarning("[Lessons] The database function submit_lesson isn't installed, so progress can't be saved. " +
                                         "It is created by Supabase/migrations/20261108222623_submit_lesson_v3.sql.");
                    return SupabaseResult<LessonCompletionResult>.Fail(response.Error);
                }

                SubmitResponse dto;
                try { dto = JsonUtility.FromJson<SubmitResponse>(response.Value); }
                catch (ArgumentException e) { dto = null; Debug.LogWarning("[Lessons] Unexpected submit_lesson response: " + e.Message); }
                if (dto == null || string.IsNullOrEmpty(dto.session_id))
                    return SupabaseResult<LessonCompletionResult>.Fail(SupabaseErrorKind.Unknown, "submit_lesson returned no session.");

                Gamification.AchievementCelebration.CheckSoon(1.5f);

                return SupabaseResult<LessonCompletionResult>.Ok(new LessonCompletionResult
                {
                    SessionId = dto.session_id,
                    Score = dto.score,
                    CorrectAnswers = dto.correct_answers,
                    GradedExercises = dto.graded_exercises,
                    XpAwarded = dto.xp_awarded,
                    FirstCompletion = dto.first_completion,
                    CurrentStreak = dto.current_streak,
                    BestScore = dto.best_score,
                    Status = dto.status,
                    Passed = dto.passed,
                    Mistakes = dto.mistakes,
                    Answered = dto.answered,
                    MaxMistakes = dto.max_mistakes,
                    PassingScore = dto.passing_score,
                    Replayed = dto.replayed,
                });
            }
            finally
            {
                Submitting.Remove(lessonId);
            }
        }

        public static string BuildArgs(string lessonId, IList<ExerciseAnswer> answers)
        {
            var json = new StringBuilder();
            json.Append("{\"p_lesson_id\":").Append(Quote(lessonId)).Append(",\"p_answers\":[");
            bool first = true;
            if (answers != null)
                foreach (var answer in answers)
                {
                    if (answer == null || string.IsNullOrEmpty(answer.ExerciseId)) continue;
                    if (!first) json.Append(',');
                    first = false;
                    AppendAnswer(json, answer);
                }
            return json.Append("]}").ToString();
        }

        public static string AnswerJson(ExerciseAnswer answer)
        {
            var json = new StringBuilder();
            AppendAnswer(json, answer);
            return json.ToString();
        }

        private static void AppendAnswer(StringBuilder json, ExerciseAnswer answer)
        {
            json.Append("{\"exercise_id\":").Append(Quote(answer.ExerciseId));
            if (answer.IsCamera)
            {
                if (answer.CameraSkipped) json.Append(",\"result\":\"skipped\"");
                else json.Append(",\"result\":\"recognized\",\"model_key\":").Append(Quote(answer.ModelKey))
                         .Append(",\"model_version\":").Append(Quote(answer.ModelVersion))
                         .Append(",\"label\":").Append(Quote(answer.RecognizedLabel))
                         .Append(",\"confidence\":").Append(answer.Confidence.ToString("0.####", CultureInfo.InvariantCulture));
            }
            else if (answer.IsMatching)
            {
                json.Append(",\"attempts\":");
                AppendPairs(json, answer.MatchAttempts);
                json.Append(",\"final\":");
                AppendPairs(json, answer.MatchFinal);
            }
            else
            {
                json.Append(",\"option_id\":").Append(answer.SelectedOptionId == null ? "null" : Quote(answer.SelectedOptionId));
            }
            json.Append('}');
        }

        public static string WithAttemptKey(string args, string attemptKey) =>
            args.Substring(0, args.Length - 1) + ",\"p_attempt_key\":" + Quote(attemptKey) + "}";

        private static void AppendPairs(StringBuilder json, List<MatchPair> pairs)
        {
            json.Append('[');
            for (int i = 0; i < pairs.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append("{\"option_id\":").Append(Quote(pairs[i].OptionId)).Append(",\"sign\":").Append(Quote(pairs[i].Sign)).Append('}');
            }
            json.Append(']');
        }

        private static string Quote(string value) => SupabaseDatabase.JsonString(value);
    }
}
