using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SawtakBeidak.Supabase
{
    /// <summary>
    /// Supabase Storage with the signed-in user's token, so Storage policies apply (e.g. "own {uid}/ folder only").
    /// Private buckets are read with authenticated downloads; nothing is made public.
    /// </summary>
    public sealed class SupabaseStorage
    {
        private readonly SupabaseClient client;

        internal SupabaseStorage(SupabaseClient client) => this.client = client;

        public async Task<SupabaseResult<string>> UploadAsync(string bucket, string path, byte[] data, string contentType,
            bool upsert = true)
        {
            string token = await client.Auth.GetAccessTokenAsync();
            if (string.IsNullOrEmpty(token))
                return SupabaseResult<string>.Fail(SupabaseErrorKind.NotSignedIn, "Uploading requires a signed-in user.");

            var headers = new Dictionary<string, string>
            {
                ["x-upsert"] = upsert ? "true" : "false",
                ["cache-control"] = "3600",
            };
            var response = await client.SendRawAsync("POST", ObjectPath("object/", bucket, path), data, contentType, token, headers);
            return response.IsSuccess
                ? SupabaseResult<string>.Ok(path)
                : SupabaseResult<string>.Fail(SupabaseError.FromStorageResponse(response));
        }

        public async Task<SupabaseResult<byte[]>> DownloadAsync(string bucket, string path)
        {
            string token = await client.Auth.GetAccessTokenAsync();
            if (string.IsNullOrEmpty(token))
                return SupabaseResult<byte[]>.Fail(SupabaseErrorKind.NotSignedIn, "Downloading requires a signed-in user.");

            var response = await client.SendRawAsync("GET", ObjectPath("object/authenticated/", bucket, path), null, null, token);
            if (response.IsSuccess) return SupabaseResult<byte[]>.Ok(response.Bytes);
            if (response.Status == 404 || response.Status == 400 && (response.Body ?? "").Contains("not_found"))
                return SupabaseResult<byte[]>.Ok(null);
            return SupabaseResult<byte[]>.Fail(SupabaseError.FromStorageResponse(response));
        }

        private static string ObjectPath(string prefix, string bucket, string path)
        {
            var segments = path.Split('/');
            for (int i = 0; i < segments.Length; i++) segments[i] = Uri.EscapeDataString(segments[i]);
            return "/storage/v1/" + prefix + Uri.EscapeDataString(bucket) + "/" + string.Join("/", segments);
        }
    }
}
