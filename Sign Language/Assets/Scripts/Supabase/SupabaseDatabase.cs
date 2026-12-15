using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace SawtakBeidak.Supabase
{
    /// <summary>
    /// Minimal access to Supabase tables (PostgREST). Requests carry the signed-in user's access token,
    /// so Row Level Security policies decide what each user can read or write. Without a session, requests
    /// run as the anonymous role (only useful for tables with public read policies).
    /// Typed methods use [Serializable] classes whose field names match the column names.
    /// Filters use PostgREST syntax, e.g. "id=eq.&lt;uuid&gt;" or "order=created_at.desc&amp;limit=10".
    /// </summary>
    public sealed class SupabaseDatabase
    {
        private const string SingleObject = "application/vnd.pgrst.object+json";

        private readonly SupabaseClient client;

        internal SupabaseDatabase(SupabaseClient client) => this.client = client;

        public async Task<SupabaseResult<T[]>> SelectAsync<T>(string table, string columns = "*", string filter = null)
        {
            var response = await SendAsync("GET", table, SelectQuery(columns, filter), null, null);
            return ParseRows<T>(response);
        }

        public async Task<SupabaseResult<T[]>> InsertAsync<T>(string table, object row)
        {
            var headers = new Dictionary<string, string> { ["Prefer"] = "return=representation" };
            var response = await SendAsync("POST", table, null, JsonUtility.ToJson(row), headers);
            return ParseRows<T>(response);
        }

        public async Task<SupabaseResult<T[]>> UpdateAsync<T>(string table, string filter, object changes)
        {
            if (string.IsNullOrEmpty(filter))
                throw new ArgumentException("UpdateAsync requires a filter so it never touches every row.", nameof(filter));
            var headers = new Dictionary<string, string> { ["Prefer"] = "return=representation" };
            var response = await SendAsync("PATCH", table, filter, JsonUtility.ToJson(changes), headers);
            return ParseRows<T>(response);
        }

        public async Task<SupabaseResult<string>> SelectSingleJsonAsync(string table, string columns, string filter)
        {
            var headers = new Dictionary<string, string> { ["Accept"] = SingleObject };
            var response = await SendAsync("GET", table, SelectQuery(columns, filter), null, headers);

            if (response.IsSuccess) return SupabaseResult<string>.Ok(response.Body);
            if (response.Status == 406) return SupabaseResult<string>.Ok(null);
            return SupabaseResult<string>.Fail(SupabaseError.FromRestResponse(response));
        }

        public async Task<SupabaseResult<string>> InsertSingleJsonAsync(string table, string rowJson)
        {
            var headers = new Dictionary<string, string>
            {
                ["Prefer"] = "return=representation",
                ["Accept"] = SingleObject,
            };
            var response = await SendAsync("POST", table, null, rowJson, headers);
            return response.IsSuccess
                ? SupabaseResult<string>.Ok(response.Body)
                : SupabaseResult<string>.Fail(SupabaseError.FromRestResponse(response));
        }

        public async Task<SupabaseResult<string>> UpdateSingleJsonAsync(string table, string filter, string changesJson)
        {
            if (string.IsNullOrEmpty(filter))
                throw new ArgumentException("UpdateSingleJsonAsync requires a filter.", nameof(filter));
            var headers = new Dictionary<string, string>
            {
                ["Prefer"] = "return=representation",
                ["Accept"] = SingleObject,
            };
            var response = await SendAsync("PATCH", table, filter, changesJson, headers);

            if (response.IsSuccess) return SupabaseResult<string>.Ok(response.Body);
            if (response.Status == 406) return SupabaseResult<string>.Ok(null);
            return SupabaseResult<string>.Fail(SupabaseError.FromRestResponse(response));
        }

        /// <summary>
        /// Calls a Postgres function (POST /rest/v1/rpc/{function}) with named arguments given as a JSON object,
        /// and returns the function's JSON result. Runs with the user's token, so the function sees auth.uid().
        /// A function that isn't installed fails with <see cref="SupabaseErrorKind.NotConfigured"/>.
        /// </summary>
        public async Task<SupabaseResult<string>> RpcAsync(string function, string argsJson)
        {
            if (string.IsNullOrEmpty(function)) throw new ArgumentException("Function name is required.", nameof(function));
            var response = await SendPathAsync("POST", "/rest/v1/rpc/" + Uri.EscapeDataString(function), argsJson ?? "{}", null);
            if (Core.ProgressEvents.AwardsXp(function)) Core.ProgressEvents.NotifyChanged();
            return response.IsSuccess
                ? SupabaseResult<string>.Ok(response.Body)
                : SupabaseResult<string>.Fail(SupabaseError.FromRestResponse(response));
        }

        public async Task<SupabaseResult<List<T>>> SelectAllAsync<T>(string table, string columns, string filter,
            string order, int pageSize = 1000)
        {
            var all = new List<T>();
            for (int offset = 0; ; offset += pageSize)
            {
                string query = $"{(string.IsNullOrEmpty(filter) ? "" : filter + "&")}order={order}&limit={pageSize}&offset={offset}";
                var page = await SelectAsync<T>(table, columns, query);
                if (!page.Success) return SupabaseResult<List<T>>.Fail(page.Error);
                all.AddRange(page.Value);
                if (page.Value.Length < pageSize) return SupabaseResult<List<T>>.Ok(all);
            }
        }

        public static string BuildJsonObject(IEnumerable<KeyValuePair<string, object>> columns)
        {
            var json = new StringBuilder("{");
            bool first = true;
            foreach (var pair in columns)
            {
                if (!first) json.Append(',');
                first = false;
                AppendJsonString(json, pair.Key);
                json.Append(':');
                switch (pair.Value)
                {
                    case null: json.Append("null"); break;
                    case bool b: json.Append(b ? "true" : "false"); break;
                    case int i: json.Append(i.ToString(System.Globalization.CultureInfo.InvariantCulture)); break;
                    case long l: json.Append(l.ToString(System.Globalization.CultureInfo.InvariantCulture)); break;
                    case IEnumerable<KeyValuePair<string, object>> nested: json.Append(BuildJsonObject(nested)); break;
                    case IEnumerable<string> list:
                        json.Append('[');
                        bool firstItem = true;
                        foreach (var item in list)
                        {
                            if (!firstItem) json.Append(',');
                            firstItem = false;
                            if (item == null) json.Append("null"); else AppendJsonString(json, item);
                        }
                        json.Append(']');
                        break;
                    default: AppendJsonString(json, pair.Value.ToString()); break;
                }
            }
            return json.Append('}').ToString();
        }

        public static string BuildJsonObject(IEnumerable<KeyValuePair<string, string>> columns)
        {
            var json = new StringBuilder("{");
            bool first = true;
            foreach (var pair in columns)
            {
                if (!first) json.Append(',');
                first = false;
                AppendJsonString(json, pair.Key);
                json.Append(':');
                if (pair.Value == null) json.Append("null");
                else AppendJsonString(json, pair.Value);
            }
            return json.Append('}').ToString();
        }

        public static string JsonString(string value)
        {
            var json = new StringBuilder();
            AppendJsonString(json, value ?? string.Empty);
            return json.ToString();
        }

        private static string SelectQuery(string columns, string filter) =>
            "select=" + Uri.EscapeDataString(string.IsNullOrEmpty(columns) ? "*" : columns) +
            (string.IsNullOrEmpty(filter) ? "" : "&" + filter);

        private async Task<HttpResult> SendAsync(string method, string table, string query, string body,
            IDictionary<string, string> headers)
        {
            string path = "/rest/v1/" + Uri.EscapeDataString(table) + (string.IsNullOrEmpty(query) ? "" : "?" + query);
            return await SendPathAsync(method, path, body, headers);
        }

        private async Task<HttpResult> SendPathAsync(string method, string path, string body, IDictionary<string, string> headers)
        {
            string token = await client.Auth.GetAccessTokenAsync();
            var response = await client.SendAsync(method, path, body, token, headers);

            // Token rejected (e.g. expired while the app was in the background): refresh once and retry.
            if (response.Status == 401 && token != null)
            {
                var refreshed = await client.Auth.RefreshSessionAsync();
                if (refreshed.Success)
                    response = await client.SendAsync(method, path, body, refreshed.Value.accessToken, headers);
            }
            return response;
        }

        private static SupabaseResult<T[]> ParseRows<T>(HttpResult response)
        {
            if (!response.IsSuccess)
                return SupabaseResult<T[]>.Fail(SupabaseError.FromRestResponse(response));
            try
            {
                return SupabaseResult<T[]>.Ok(SupabaseClient.FromJsonArray<T>(response.Body));
            }
            catch (ArgumentException e)
            {
                return SupabaseResult<T[]>.Fail(SupabaseErrorKind.Unknown, "Couldn't read response: " + e.Message);
            }
        }

        private static void AppendJsonString(StringBuilder json, string value)
        {
            json.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': json.Append("\\\""); break;
                    case '\\': json.Append("\\\\"); break;
                    case '\n': json.Append("\\n"); break;
                    case '\r': json.Append("\\r"); break;
                    case '\t': json.Append("\\t"); break;
                    default:
                        if (c < 0x20) json.Append("\\u").Append(((int)c).ToString("x4"));
                        else json.Append(c);
                        break;
                }
            }
            json.Append('"');
        }
    }
}
