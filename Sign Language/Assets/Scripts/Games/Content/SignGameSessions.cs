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
    public class SignQuestionDto
    {
        public string target;
        public string category;
        public string model_key;
        public string[] options;
    }

    [Serializable]
    public class MemoryCardDto
    {
        public string label;
        public bool sign;
    }

    [Serializable]
    public class SignGameSessionDto
    {
        public bool ok;
        public string error;
        public string session_id;
        public string game;
        public string deck;
        public string difficulty;
        public string mode;
        public string model_key;
        public int question_seconds;
        public int round_seconds;
        public SignQuestionDto[] questions;
        public MemoryCardDto[] cards;
    }

    [Serializable]
    public class EarnedAchievementDto
    {
        public string code;
        public string title;
        public int xp_reward;
    }

    [Serializable]
    public class SignGameResultDto
    {
        public bool ok;
        public string error;
        public bool completed;
        public bool timed_out;
        public string variant;
        public int correct;
        public int mistakes;
        public int answered;
        public int total;
        public int moves;
        public int score;
        public int duration_ms;
        public int xp_awarded;
        public bool xp_capped;
        public bool new_best;
        public int best_score;
        public int best_moves;
        public EarnedAchievementDto[] achievements;
    }

    [Serializable]
    public class SignGameStatDto
    {
        public string game;
        public string variant;
        public int plays;
        public int completions;
        public int best_score;
        public int best_moves;
        public int best_time_ms;
        public int xp_today;
    }

    [Serializable]
    public class SignGameStatsDto
    {
        public bool ok;
        public int daily_xp_cap;
        public SignGameStatDto[] stats;
    }

    public static class SignGameNames
    {
        public static string Of(GameId game)
        {
            switch (game)
            {
                case GameId.GuessTheSign: return "guess_sign";
                case GameId.MatchTheSigns: return "match_signs";
                case GameId.CameraChallenge: return "camera_challenge";
                case GameId.SpeedChallenge: return "speed_challenge";
                case GameId.MemoryGame: return "memory";
                default: return null;
            }
        }
    }

    public sealed class SignGameRepository
    {
        private readonly SupabaseDatabase database;

        public SignGameRepository(SupabaseDatabase database) => this.database = database;

        public static SignGameRepository CreateDefault()
        {
            var client = SupabaseClient.Shared;
            return client != null && client.Auth.IsSignedIn ? new SignGameRepository(client.Database) : null;
        }

        public async Task<SupabaseResult<SignGameSessionDto>> StartAsync(GameId game, SignDeckKind deck, string difficulty, string mode, string settingsJson)
        {
            var body = new StringBuilder("{\"p_game\":\"").Append(SignGameNames.Of(game))
                .Append("\",\"p_deck\":\"").Append(SignDeck.ServerName(deck))
                .Append("\",\"p_difficulty\":").Append(Quoted(difficulty))
                .Append(",\"p_mode\":").Append(Quoted(mode))
                .Append(",\"p_settings\":").Append(string.IsNullOrEmpty(settingsJson) ? "{}" : settingsJson).Append('}');
            var result = await database.RpcAsync("start_game_session", body.ToString());
            if (!result.Success) return SupabaseResult<SignGameSessionDto>.Fail(result.Error);
            try
            {
                var parsed = JsonUtility.FromJson<SignGameSessionDto>(result.Value);
                if (parsed == null || !parsed.ok || string.IsNullOrEmpty(parsed.session_id) || parsed.questions == null)
                    return SupabaseResult<SignGameSessionDto>.Fail(SupabaseErrorKind.Unknown, parsed?.error ?? "invalid response");
                return SupabaseResult<SignGameSessionDto>.Ok(parsed);
            }
            catch (Exception e) { return SupabaseResult<SignGameSessionDto>.Fail(SupabaseErrorKind.Unknown, e.Message); }
        }

        private static string Quoted(string value) => value == null ? "null" : "\"" + value + "\"";

        public async Task<SupabaseResult<SignGameResultDto>> SubmitAsync(string sessionId, string answersJson)
        {
            string body = "{\"p_session\":\"" + sessionId + "\",\"p_answers\":" + answersJson + "}";
            var result = await database.RpcAsync("submit_game_session", body);
            if (!result.Success) return SupabaseResult<SignGameResultDto>.Fail(result.Error);
            try
            {
                var parsed = JsonUtility.FromJson<SignGameResultDto>(result.Value);
                if (parsed == null || !parsed.ok) return SupabaseResult<SignGameResultDto>.Fail(SupabaseErrorKind.Unknown, parsed?.error ?? "invalid response");
                return SupabaseResult<SignGameResultDto>.Ok(parsed);
            }
            catch (Exception e) { return SupabaseResult<SignGameResultDto>.Fail(SupabaseErrorKind.Unknown, e.Message); }
        }

        public async Task<SupabaseResult<SignGameStatsDto>> GetStatsAsync()
        {
            var result = await database.RpcAsync("get_game_stats", "{}");
            if (!result.Success) return SupabaseResult<SignGameStatsDto>.Fail(result.Error);
            try { return SupabaseResult<SignGameStatsDto>.Ok(JsonUtility.FromJson<SignGameStatsDto>(result.Value)); }
            catch (Exception e) { return SupabaseResult<SignGameStatsDto>.Fail(SupabaseErrorKind.Unknown, e.Message); }
        }
    }

    public static class SignGameText
    {
        public static string Error(SupabaseError error)
        {
            string m = error?.Message ?? string.Empty;
            if (error != null && error.Kind == SupabaseErrorKind.Network) return "Can't reach the server. Check your connection and try again.";
            if (m.Contains("too_many_sessions")) return "You've started a lot of rounds. Take a short break and try again.";
            if (m.Contains("session_expired") || m.Contains("session_closed")) return "This round has ended. Start a new one.";
            if (m.Contains("not_authenticated")) return "Please log in to play.";
            if (m.Contains("deck_unavailable")) return "These signs aren't available right now. Please try again later.";
            if (m.Contains("Could not find the function") || m.Contains("PGRST202")) return "The game server needs an update. Please try again later.";
            return "Something went wrong. Please try again.";
        }
    }
}
