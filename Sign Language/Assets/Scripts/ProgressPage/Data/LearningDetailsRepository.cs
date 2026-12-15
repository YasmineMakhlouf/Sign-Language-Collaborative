using System;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.ProgressPage
{
    public sealed class LearningDetailsRepository
    {
        [Serializable] private class MistakeList { public ReviewMistakeDto[] items = new ReviewMistakeDto[0]; }
        [Serializable] private class AnswerList { public AttemptAnswerDto[] items = new AttemptAnswerDto[0]; }

        private readonly SupabaseDatabase database;

        public LearningDetailsRepository(SupabaseDatabase database) => this.database = database;

        public static LearningDetailsRepository Create() =>
            SupabaseClient.Shared != null ? new LearningDetailsRepository(SupabaseClient.Shared.Database) : null;

        public async Task<SupabaseResult<LearningDetailsDto>> LoadAsync()
        {
            var response = await database.RpcAsync("get_learning_details", "{}");
            if (!response.Success) return SupabaseResult<LearningDetailsDto>.Fail(Explain(response.Error));
            var dto = Parse<LearningDetailsDto>(response.Value);
            return dto != null
                ? SupabaseResult<LearningDetailsDto>.Ok(dto)
                : SupabaseResult<LearningDetailsDto>.Fail(SupabaseErrorKind.Unknown, "Unexpected progress data.");
        }

        public async Task<SupabaseResult<ReviewMistakeDto[]>> LoadMistakesAsync(bool includeResolved)
        {
            var response = await database.RpcAsync("get_review_mistakes", "{\"p_include_resolved\":" + (includeResolved ? "true" : "false") + "}");
            if (!response.Success) return SupabaseResult<ReviewMistakeDto[]>.Fail(Explain(response.Error));
            var list = Parse<MistakeList>(Wrap(response.Value));
            return list != null
                ? SupabaseResult<ReviewMistakeDto[]>.Ok(list.items ?? new ReviewMistakeDto[0])
                : SupabaseResult<ReviewMistakeDto[]>.Fail(SupabaseErrorKind.Unknown, "Unexpected mistakes data.");
        }

        public async Task<SupabaseResult<AttemptAnswerDto[]>> LoadAttemptAsync(string sessionId)
        {
            if (string.IsNullOrEmpty(sessionId)) return SupabaseResult<AttemptAnswerDto[]>.Fail(SupabaseErrorKind.InvalidInput, "Missing attempt.");
            var response = await database.RpcAsync("get_attempt_answers", "{\"p_session_id\":" + SupabaseDatabase.JsonString(sessionId) + "}");
            if (!response.Success) return SupabaseResult<AttemptAnswerDto[]>.Fail(Explain(response.Error));
            var list = Parse<AnswerList>(Wrap(response.Value));
            return list != null
                ? SupabaseResult<AttemptAnswerDto[]>.Ok(list.items ?? new AttemptAnswerDto[0])
                : SupabaseResult<AttemptAnswerDto[]>.Fail(SupabaseErrorKind.Unknown, "Unexpected attempt data.");
        }

        private static string Wrap(string array) => "{\"items\":" + (string.IsNullOrWhiteSpace(array) ? "[]" : array) + "}";

        private static T Parse<T>(string json) where T : class
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try { return JsonUtility.FromJson<T>(json); }
            catch (ArgumentException e)
            {
                Debug.LogWarning("[DetailedProgress] Couldn't read the server response: " + e.Message);
                return null;
            }
        }

        private static SupabaseError Explain(SupabaseError error)
        {
            if (error.Kind == SupabaseErrorKind.NotConfigured)
                Debug.LogWarning("[DetailedProgress] The Detailed Progress database functions aren't installed yet. " +
                                 "Apply Supabase/migrations/20261124100000_learning_details_review_mistakes.sql.");
            return error;
        }
    }
}
