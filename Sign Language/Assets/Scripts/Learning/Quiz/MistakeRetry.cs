using System;
using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Learning.Quiz
{
    public static class MistakeRetry
    {
        public const string Function = "retry_review_mistake";

        public static string LessonId { get; private set; }
        public static string ExerciseId { get; private set; }
        public static bool Active => !string.IsNullOrEmpty(ExerciseId) && !string.IsNullOrEmpty(LessonId);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Clear();

        public static bool Open(string lessonId, string exerciseId)
        {
            if (string.IsNullOrEmpty(lessonId) || string.IsNullOrEmpty(exerciseId) || SceneTransition.IsLoading) return false;
            LessonId = lessonId;
            ExerciseId = exerciseId;
            SceneTransition.Push(SceneNames.Quiz);
            return true;
        }

        public static void Clear()
        {
            LessonId = null;
            ExerciseId = null;
        }

        public static string BuildArgs(ExerciseAnswer answer, string retryKey) =>
            "{\"p_exercise_id\":" + SupabaseDatabase.JsonString(answer.ExerciseId) +
            ",\"p_answer\":" + LessonProgressRepository.AnswerJson(answer) +
            ",\"p_retry_key\":" + SupabaseDatabase.JsonString(retryKey) + "}";

        public static async Task<SupabaseResult<MistakeRetryResult>> SubmitAsync(ExerciseAnswer answer, string retryKey)
        {
            if (answer == null || string.IsNullOrEmpty(answer.ExerciseId) || string.IsNullOrEmpty(retryKey))
                return SupabaseResult<MistakeRetryResult>.Fail(SupabaseErrorKind.InvalidInput, "Missing answer.");
            var client = SupabaseClient.Shared;
            if (client == null) return SupabaseResult<MistakeRetryResult>.Fail(SupabaseErrorKind.NotConfigured, "Accounts aren't connected.");
            var response = await client.Database.RpcAsync(Function, BuildArgs(answer, retryKey));
            if (!response.Success)
            {
                if (response.Error.Kind == SupabaseErrorKind.NotConfigured)
                    Debug.LogWarning("[MistakeRetry] retry_review_mistake isn't installed yet. Apply Supabase/migrations/20261125100000_review_mistake_retry.sql.");
                return SupabaseResult<MistakeRetryResult>.Fail(response.Error);
            }
            MistakeRetryResult dto = null;
            try { dto = JsonUtility.FromJson<MistakeRetryResult>(response.Value); }
            catch (ArgumentException e) { Debug.LogWarning("[MistakeRetry] Unexpected response: " + e.Message); }
            return dto != null && dto.exercise_id == answer.ExerciseId
                ? SupabaseResult<MistakeRetryResult>.Ok(dto)
                : SupabaseResult<MistakeRetryResult>.Fail(SupabaseErrorKind.Unknown, "Unexpected retry response.");
        }
    }

    [Serializable]
    public sealed class MistakeRetryResult
    {
        public string exercise_id;
        public bool is_correct;
        public bool resolved;
        public string status;
        public bool replayed;

        public bool IsFixed => status == "resolved";
    }
}
