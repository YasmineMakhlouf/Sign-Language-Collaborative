using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.SignUniverse
{
    [Serializable] public class UniverseRpcResult { public bool ok; public string error; }

    [Serializable]
    public class UniverseItem
    {
        public long seq;
        public string id;
        public string kind;
        public string user_id;
        public string name;
        public double lat;
        public double lon;
        public int tile;
        public bool me;
        public long change_seq;
        public bool visible;
        public string[] letters;
        public bool is_public;
        public string verified_at;
        public bool IsCurated => kind == "curated" || kind == "guest";
        public bool IsGuest => kind == "guest";
        public string Key => !string.IsNullOrEmpty(id) ? id : user_id;
        public bool IsEmpty => string.IsNullOrEmpty(Key);
    }

    [Serializable] public class TileCountDto { public int t; public int n; }
    [Serializable] public class UniverseOverview : UniverseRpcResult { public int total; public TileCountDto[] tiles; public UniverseItem mine; public long change_seq; }
    [Serializable] public class UniversePage : UniverseRpcResult { public UniverseItem[] items; public long next_after; public bool has_more; }
    [Serializable] public class UniverseEntryResult : UniverseRpcResult { public UniverseItem entry; }
    [Serializable] public class UniverseMineResult : UniverseRpcResult { public bool joined; public bool hidden_by_moderator; public bool can_manage_names; public UniverseItem entry; }

    [Serializable]
    public class AdminNameItem
    {
        public string id;
        public long seq;
        public string name;
        public string status;
        public bool verified;
        public string[] letters;
        public string created_at;
        public bool IsHidden => status == "hidden";
    }

    [Serializable] public class AdminNamesPage : UniverseRpcResult { public AdminNameItem[] items; public long next_after; public bool has_more; public int total; }
    [Serializable] public class AdminNameSaveResult : UniverseRpcResult { public UniverseItem entry; public string unsupported; public string suggestion; }
    [Serializable]
    public class UniverseStartResult : UniverseRpcResult
    {
        public string attempt_id;
        public string name;
        public string[] letters;
        public string model_key;
        public string model_version;
        public string unsupported;
        public string suggestion;
    }

    public readonly struct LetterEvidence
    {
        public readonly int Index;
        public readonly string Label;
        public readonly string ModelKey;
        public readonly string ModelVersion;
        public readonly float Confidence;
        public LetterEvidence(int index, string label, string modelKey, string modelVersion, float confidence)
        {
            Index = index; Label = label; ModelKey = modelKey; ModelVersion = modelVersion; Confidence = confidence;
        }
    }

    /// <summary>
    /// Calls the Sign Universe database functions (migration sign_universe) with the signed-in user's own token. The
    /// server owns every rule (ownership, which letters must be signed, model / confidence / timing checks, visibility,
    /// blocks, bans); this class only sends requests and parses JSON. Business errors come back as
    /// <see cref="SupabaseError.Code"/> = the server's code ("rate_limited", "unsupported_letters", …). Counts requests
    /// for the performance overlay.
    /// </summary>
    public sealed class SignUniverseRepository
    {
        private readonly SupabaseDatabase database;
        public int RequestCount { get; private set; }

        public SignUniverseRepository(SupabaseDatabase database) => this.database = database;

        public static SignUniverseRepository CreateDefault()
        {
            var client = SupabaseClient.Shared;
            return client == null ? null : new SignUniverseRepository(client.Database);
        }

        public Task<SupabaseResult<UniverseOverview>> OverviewAsync() => Call<UniverseOverview>("sign_universe_overview", "{}");

        public Task<SupabaseResult<UniversePage>> ListAsync(long afterSeq, int limit, IReadOnlyList<int> tiles = null)
        {
            var json = new StringBuilder("{\"p_after_seq\":").Append(afterSeq.ToString(CultureInfo.InvariantCulture))
                .Append(",\"p_limit\":").Append(limit.ToString(CultureInfo.InvariantCulture));
            if (tiles != null && tiles.Count > 0)
            {
                json.Append(",\"p_tiles\":[");
                for (int i = 0; i < tiles.Count; i++) json.Append(i > 0 ? "," : "").Append(tiles[i].ToString(CultureInfo.InvariantCulture));
                json.Append(']');
            }
            return Call<UniversePage>("sign_universe_list", json.Append('}').ToString());
        }

        public Task<SupabaseResult<UniversePage>> ChangesAsync(long afterChange) =>
            Call<UniversePage>("sign_universe_changes", "{\"p_after_change\":" + afterChange.ToString(CultureInfo.InvariantCulture) + ",\"p_limit\":200}");

        public Task<SupabaseResult<UniverseEntryResult>> GetAsync(string userId) =>
            Call<UniverseEntryResult>("sign_universe_get", "{\"p_user\":" + SupabaseDatabase.JsonString(userId) + "}");

        public Task<SupabaseResult<UniverseEntryResult>> GetCuratedAsync(string id) =>
            Call<UniverseEntryResult>("sign_universe_get_curated", "{\"p_id\":" + SupabaseDatabase.JsonString(id) + "}");

        public Task<SupabaseResult<AdminNamesPage>> AdminNamesAsync(long afterSeq = 0, int limit = 200) =>
            Call<AdminNamesPage>("admin_sign_universe_names",
                "{\"p_after_seq\":" + afterSeq.ToString(CultureInfo.InvariantCulture) + ",\"p_limit\":" + limit.ToString(CultureInfo.InvariantCulture) + "}");

        public async Task<SupabaseResult<AdminNameSaveResult>> AdminSaveNameAsync(string id, string displayName)
        {
            string args = "{\"p_id\":" + (string.IsNullOrEmpty(id) ? "null" : SupabaseDatabase.JsonString(id)) +
                          ",\"p_display_name\":" + SupabaseDatabase.JsonString(displayName) + "}";
            var raw = await Raw("admin_sign_universe_name_save", args);
            if (!raw.Success) return SupabaseResult<AdminNameSaveResult>.Fail(raw.Error);
            var parsed = Parse<AdminNameSaveResult>("admin_sign_universe_name_save", raw.Value);
            return parsed == null ? SupabaseResult<AdminNameSaveResult>.Fail(SupabaseErrorKind.Unknown, "Unexpected response.")
                                  : SupabaseResult<AdminNameSaveResult>.Ok(parsed);
        }

        public Task<SupabaseResult<UniverseRpcResult>> AdminSetHiddenAsync(string id, bool hidden) =>
            Call<UniverseRpcResult>("admin_sign_universe_name_set_hidden",
                "{\"p_id\":" + SupabaseDatabase.JsonString(id) + ",\"p_hidden\":" + (hidden ? "true" : "false") + "}");

        public Task<SupabaseResult<UniverseRpcResult>> AdminRemoveAsync(string id) =>
            Call<UniverseRpcResult>("admin_sign_universe_name_remove", "{\"p_id\":" + SupabaseDatabase.JsonString(id) + "}");

        public Task<SupabaseResult<UniverseMineResult>> MineAsync() => Call<UniverseMineResult>("sign_universe_mine", "{}");

        public Task<SupabaseResult<UniverseStartResult>> StartAsync(string displayName, bool isPublic) =>
            StartCall("sign_universe_start",
                "{\"p_display_name\":" + SupabaseDatabase.JsonString(displayName) + ",\"p_public\":" + (isPublic ? "true" : "false") + "}");

        public Task<SupabaseResult<UniverseStartResult>> GuestStartAsync(string displayName, string editingId) =>
            StartCall("admin_sign_universe_guest_start",
                "{\"p_display_name\":" + SupabaseDatabase.JsonString(displayName) +
                ",\"p_id\":" + (string.IsNullOrEmpty(editingId) ? "null" : SupabaseDatabase.JsonString(editingId)) + "}");

        private async Task<SupabaseResult<UniverseStartResult>> StartCall(string function, string args)
        {
            var raw = await Raw(function, args);
            if (!raw.Success) return SupabaseResult<UniverseStartResult>.Fail(raw.Error);
            var parsed = Parse<UniverseStartResult>(function, raw.Value);
            return parsed == null ? SupabaseResult<UniverseStartResult>.Fail(SupabaseErrorKind.Unknown, "Unexpected response.")
                                  : SupabaseResult<UniverseStartResult>.Ok(parsed);
        }

        public Task<SupabaseResult<UniverseEntryResult>> SubmitAsync(string attemptId, IReadOnlyList<LetterEvidence> letters) =>
            Call<UniverseEntryResult>("sign_universe_submit", EvidenceJson(attemptId, letters));

        public Task<SupabaseResult<UniverseEntryResult>> GuestSubmitAsync(string attemptId, IReadOnlyList<LetterEvidence> letters) =>
            Call<UniverseEntryResult>("admin_sign_universe_guest_submit", EvidenceJson(attemptId, letters));

        private static string EvidenceJson(string attemptId, IReadOnlyList<LetterEvidence> letters)
        {
            var json = new StringBuilder("{\"p_attempt\":").Append(SupabaseDatabase.JsonString(attemptId)).Append(",\"p_results\":[");
            for (int i = 0; i < letters.Count; i++)
            {
                var l = letters[i];
                if (i > 0) json.Append(',');
                json.Append("{\"i\":").Append(l.Index.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"label\":").Append(SupabaseDatabase.JsonString(l.Label))
                    .Append(",\"model_key\":").Append(SupabaseDatabase.JsonString(l.ModelKey))
                    .Append(",\"model_version\":").Append(SupabaseDatabase.JsonString(l.ModelVersion))
                    .Append(",\"confidence\":").Append(Math.Round(l.Confidence, 4).ToString("0.####", CultureInfo.InvariantCulture))
                    .Append('}');
            }
            return json.Append("]}").ToString();
        }

        public Task<SupabaseResult<UniverseRpcResult>> SetPublicAsync(bool isPublic) =>
            Call<UniverseRpcResult>("sign_universe_set_public", "{\"p_public\":" + (isPublic ? "true" : "false") + "}");

        public Task<SupabaseResult<UniverseRpcResult>> RemoveAsync() => Call<UniverseRpcResult>("sign_universe_remove", "{}");

        private async Task<SupabaseResult<string>> Raw(string function, string args)
        {
            RequestCount++;
            return await database.RpcAsync(function, args);
        }

        private async Task<SupabaseResult<T>> Call<T>(string function, string args) where T : UniverseRpcResult
        {
            var result = await Raw(function, args);
            if (!result.Success) return SupabaseResult<T>.Fail(result.Error);
            var parsed = Parse<T>(function, result.Value);
            if (parsed == null) return SupabaseResult<T>.Fail(SupabaseErrorKind.Unknown, "Unexpected response.");
            if (!parsed.ok) return SupabaseResult<T>.Fail(new SupabaseError(SupabaseErrorKind.InvalidInput, 200, parsed.error, parsed.error));
            return SupabaseResult<T>.Ok(parsed);
        }

        private static T Parse<T>(string function, string json) where T : class
        {
            try { return JsonUtility.FromJson<T>(json); }
            catch (Exception e)
            {
                Debug.LogWarning($"[Sign Universe] {function}: unexpected response ({e.Message}).");
                return null;
            }
        }
    }
}
