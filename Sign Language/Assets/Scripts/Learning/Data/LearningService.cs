using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Learning
{
    public sealed class LearningService
    {
        public LearningContentRepository Content { get; }
        public LessonProgressRepository Progress { get; }
        private readonly SupabaseClient client;

        private LearningService(SupabaseClient client)
        {
            this.client = client;
            Content = new LearningContentRepository(client.Database);
            Progress = new LessonProgressRepository(client.Database);
        }

        public static LearningService Create() => SupabaseClient.Shared != null ? new LearningService(SupabaseClient.Shared) : null;

        public async Task<string> GetUserIdAsync()
        {
            var auth = AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            return client.Auth.CurrentSession?.userId;
        }

        public async Task<SupabaseResult<RoadmapData>> LoadRoadmapAsync()
        {
            string userId = await GetUserIdAsync();
            if (userId == null) return SupabaseResult<RoadmapData>.Fail(SupabaseErrorKind.NotSignedIn);

            var unitsTask = Content.GetPublishedUnitsAsync();
            var lessonsTask = Content.GetPublishedLessonsAsync();
            var progressTask = Progress.GetProgressAsync(userId);
            await Task.WhenAll(unitsTask, lessonsTask, progressTask);

            if (!unitsTask.Result.Success) return SupabaseResult<RoadmapData>.Fail(unitsTask.Result.Error);
            if (!lessonsTask.Result.Success) return SupabaseResult<RoadmapData>.Fail(lessonsTask.Result.Error);

            var progress = progressTask.Result;
            if (!progress.Success) Debug.LogWarning($"[Roadmap] Couldn't load your progress: {progress.Error}");

            return SupabaseResult<RoadmapData>.Ok(RoadmapRules.Build(unitsTask.Result.Value, lessonsTask.Result.Value,
                progress.Success ? progress.Value : null));
        }
    }
}
