using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Push
{
    public static class PushDeviceRepository
    {
        [Serializable]
        private class Response
        {
            public bool ok;
            public string error;
        }

        public static async Task<SupabaseResult<bool>> RegisterAsync(SupabaseClient client, string installationId, string token, string locale, string appVersion)
        {
            string body = SupabaseDatabase.BuildJsonObject(new List<KeyValuePair<string, object>>
            {
                new KeyValuePair<string, object>("p_installation_id", installationId),
                new KeyValuePair<string, object>("p_token", token),
                new KeyValuePair<string, object>("p_platform", "android"),
                new KeyValuePair<string, object>("p_locale", locale),
                new KeyValuePair<string, object>("p_app_version", appVersion),
            });
            var result = await client.Database.RpcAsync("register_push_device", body);
            if (!result.Success) return SupabaseResult<bool>.Fail(result.Error);
            Response parsed = null;
            try { parsed = JsonUtility.FromJson<Response>(result.Value); }
            catch (ArgumentException) { }
            if (parsed == null) return SupabaseResult<bool>.Fail(SupabaseErrorKind.Unknown, "Unexpected response.");
            if (!parsed.ok)
            {
                var kind = parsed.error == "not_signed_in" ? SupabaseErrorKind.NotSignedIn : SupabaseErrorKind.InvalidInput;
                return SupabaseResult<bool>.Fail(new SupabaseError(kind, 200, parsed.error, parsed.error));
            }
            return SupabaseResult<bool>.Ok(true);
        }

        public static async Task<bool> UnregisterAsync(SupabaseClient client, string installationId, string accessToken)
        {
            string body = SupabaseDatabase.BuildJsonObject(new List<KeyValuePair<string, object>>
            {
                new KeyValuePair<string, object>("p_installation_id", installationId),
            });
            var response = await client.SendAsync("POST", "/rest/v1/rpc/unregister_push_device", body, accessToken);
            return response.IsSuccess;
        }
    }
}
