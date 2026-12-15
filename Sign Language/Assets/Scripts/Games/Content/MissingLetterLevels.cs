using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Games
{
    [Serializable]
    public class MissingLetterItemDto
    {
        public string id;
        public string word;
        public string english;
        public string image_key;
        public int hidden_index;
        public string missing_char;
        public string model_key;
        public string expected_label;
    }

    [Serializable]
    public class MissingLetterLevelDto
    {
        public string id;
        public int level;
        public string title;
        public string description;
        public string cover_image_key;
        public string status;
        public int best_correct;
        public bool unlocked;
        public MissingLetterItemDto[] items;

        public bool Completed => status == "completed";
    }

    [Serializable] public class MissingLetterLevelsResult { public bool ok; public string error; public MissingLetterLevelDto[] levels; }

    [Serializable]
    public class GameLevelSubmitResult
    {
        public bool ok;
        public string status;
        public bool passed;
        public int correct;
        public int total;
        public int mistakes;
        public bool first_completion;
        public bool next_level_unlocked;
        public int xp_awarded;
        public int current_streak;
        public EarnedAchievementDto[] achievements;
    }

    public struct GameItemAnswer
    {
        public string ItemId;
        public bool Skipped;
        public string ModelKey, ModelVersion, Label;
        public float Confidence;
    }

    public sealed class MissingLetterLevelRepository
    {
        private readonly SupabaseDatabase database;

        public MissingLetterLevelRepository(SupabaseDatabase database) => this.database = database;

        public static MissingLetterLevelRepository CreateDefault()
        {
            var client = SupabaseClient.Shared;
            return client != null && client.Auth.IsSignedIn ? new MissingLetterLevelRepository(client.Database) : null;
        }

        public async Task<SupabaseResult<MissingLetterLevelDto[]>> GetLevelsAsync()
        {
            var result = await database.RpcAsync("get_missing_letter_levels", "{}");
            if (!result.Success) return SupabaseResult<MissingLetterLevelDto[]>.Fail(result.Error);
            try
            {
                var parsed = JsonUtility.FromJson<MissingLetterLevelsResult>(result.Value);
                if (parsed == null || !parsed.ok)
                    return SupabaseResult<MissingLetterLevelDto[]>.Fail(SupabaseErrorKind.Unknown, parsed?.error ?? "invalid response");
                return SupabaseResult<MissingLetterLevelDto[]>.Ok(parsed.levels ?? Array.Empty<MissingLetterLevelDto>());
            }
            catch (Exception e)
            {
                return SupabaseResult<MissingLetterLevelDto[]>.Fail(SupabaseErrorKind.Unknown, e.Message);
            }
        }

        public async Task<SupabaseResult<GameLevelSubmitResult>> SubmitAsync(string levelId, IReadOnlyList<GameItemAnswer> answers)
        {
            // p_results is jsonb: sent as a JSON array (ids are UUIDs, labels and keys are ASCII identifiers).
            var body = new StringBuilder("{\"p_level_id\":\"").Append(levelId).Append("\",\"p_results\":[");
            for (int i = 0; i < answers.Count; i++)
            {
                var a = answers[i];
                if (i > 0) body.Append(',');
                body.Append("{\"item_id\":\"").Append(a.ItemId).Append('"');
                if (a.Skipped) body.Append(",\"result\":\"skipped\"}");
                else
                    body.Append(",\"result\":\"recognized\",\"model_key\":\"").Append(a.ModelKey)
                        .Append("\",\"model_version\":\"").Append(a.ModelVersion)
                        .Append("\",\"label\":\"").Append(a.Label)
                        .Append("\",\"confidence\":").Append(a.Confidence.ToString("0.####", CultureInfo.InvariantCulture)).Append('}');
            }
            body.Append("]}");
            var result = await database.RpcAsync("submit_game_level", body.ToString());
            if (!result.Success) return SupabaseResult<GameLevelSubmitResult>.Fail(result.Error);
            try { return SupabaseResult<GameLevelSubmitResult>.Ok(JsonUtility.FromJson<GameLevelSubmitResult>(result.Value)); }
            catch (Exception e) { return SupabaseResult<GameLevelSubmitResult>.Fail(SupabaseErrorKind.Unknown, e.Message); }
        }

        public static List<(MissingLetterItemDto item, MissingLetterQuestion question)> Questions(MissingLetterLevelDto level)
        {
            var list = new List<(MissingLetterItemDto, MissingLetterQuestion)>();
            if (level?.items == null) return list;
            foreach (var item in level.items)
            {
                var q = MissingLetterQuestion.FromItem(item.word, item.hidden_index, item.missing_char, item.expected_label, out string problem);
                if (q != null) list.Add((item, q));
                else Debug.LogWarning($"[Missing Letter] Level {level.level} item '{item.english}' skipped: {problem}");
            }
            return list;
        }
    }
}
