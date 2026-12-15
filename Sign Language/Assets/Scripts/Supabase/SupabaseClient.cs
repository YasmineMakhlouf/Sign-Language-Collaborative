using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Supabase.Storage;
using UnityEngine;
using UnityEngine.Networking;

namespace SawtakBeidak.Supabase
{
    /// <summary>Raw HTTP response. Body is never logged because it can contain tokens.</summary>
    internal readonly struct HttpResult
    {
        public long Status { get; }
        public string Body { get; }
        public byte[] Bytes { get; }
        public bool IsNetworkError { get; }
        public string TransportError { get; }
        public bool IsSuccess => !IsNetworkError && Status >= 200 && Status < 300;

        public HttpResult(long status, string body, bool isNetworkError, string transportError, byte[] bytes = null)
        {
            Status = status;
            Body = body;
            Bytes = bytes;
            IsNetworkError = isNetworkError;
            TransportError = transportError;
        }
    }

    /// <summary>
    /// Entry point for Supabase in the app: <see cref="Auth"/> for accounts/sessions and
    /// <see cref="Database"/> for table queries (which respect Row Level Security through the user's token).
    /// Talks to Supabase's REST APIs with UnityWebRequest, so it works on Android, iOS and in the Editor
    /// without extra packages. Created at startup by AuthBootstrap; access it via <see cref="Shared"/>.
    /// </summary>
    public sealed class SupabaseClient
    {
        private const int TimeoutSeconds = 20;

        public static SupabaseClient Shared { get; internal set; }

        public SupabaseSettings Settings { get; }
        public SupabaseAuth Auth { get; }
        public SupabaseDatabase Database { get; }
        public SupabaseStorage Storage { get; }

        internal string BaseUrl { get; }
        private readonly string publishableKey;

        public SupabaseClient(SupabaseSettings settings, ISecureStorage storage)
        {
            Settings = settings;
            BaseUrl = settings.ProjectUrl;
            publishableKey = settings.PublishableKey;
            Auth = new SupabaseAuth(this, storage);
            Database = new SupabaseDatabase(this);
            Storage = new SupabaseStorage(this);
        }

        /// <summary>
        /// Sends a JSON request. The publishable key always goes in the "apikey" header; the user's access token
        /// (when given) goes in "Authorization: Bearer", which is what makes RLS apply to that user.
        /// </summary>
        internal Task<HttpResult> SendAsync(string method, string path, string jsonBody = null,
            string accessToken = null, IDictionary<string, string> headers = null)
        {
            byte[] body = jsonBody != null ? Encoding.UTF8.GetBytes(jsonBody) : null;
            return SendRawAsync(method, path, body, jsonBody != null ? "application/json" : null, accessToken, headers);
        }

        internal async Task<HttpResult> SendRawAsync(string method, string path, byte[] body, string contentType,
            string accessToken = null, IDictionary<string, string> headers = null)
        {
            using (var request = new UnityWebRequest(BaseUrl + path, method))
            {
                request.downloadHandler = new DownloadHandlerBuffer();
                if (body != null)
                {
                    request.uploadHandler = new UploadHandlerRaw(body);
                    if (!string.IsNullOrEmpty(contentType)) request.SetRequestHeader("Content-Type", contentType);
                }

                request.SetRequestHeader("apikey", publishableKey);
                request.SetRequestHeader("Accept", "application/json");
                if (!string.IsNullOrEmpty(accessToken))
                    request.SetRequestHeader("Authorization", "Bearer " + accessToken);
                if (headers != null)
                    foreach (var pair in headers) request.SetRequestHeader(pair.Key, pair.Value);
                request.timeout = TimeoutSeconds;

                var done = new TaskCompletionSource<bool>();
                request.SendWebRequest().completed += _ => done.TrySetResult(true);
                await done.Task;

                bool networkError = request.result == UnityWebRequest.Result.ConnectionError;
                return new HttpResult(request.responseCode, request.downloadHandler?.text, networkError, request.error,
                    request.downloadHandler?.data);
            }
        }

        /// <summary>
        /// Calls a Supabase Edge Function (POST /functions/v1/{name}) with the given access token.
        /// The function, not the client, decides who the caller is (it verifies the token itself).
        /// </summary>
        internal Task<HttpResult> InvokeFunctionAsync(string name, string jsonBody, string accessToken) =>
            SendAsync("POST", "/functions/v1/" + Uri.EscapeDataString(name), jsonBody ?? "{}", accessToken);

        [Serializable]
        private class ArrayWrapper<T>
        {
            public T[] items;
        }

        internal static T[] FromJsonArray<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return Array.Empty<T>();
            var wrapper = JsonUtility.FromJson<ArrayWrapper<T>>("{\"items\":" + json + "}");
            return wrapper?.items ?? Array.Empty<T>();
        }
    }
}
