using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Profile
{
    /// <summary>
    /// Avatars in the private Storage bucket (default "avatars"):
    ///  - Upload: a preset avatar's image is re-encoded as PNG (max 512 px) and stored at {user id}/avatar.png,
    ///    which the Storage policies only allow inside the user's own folder.
    ///  - Display: authenticated download with the user's token (no public URLs), cached in memory for the
    ///    app session so scene changes don't re-download.
    /// </summary>
    public sealed class AvatarService
    {
        public const int MaxUploadBytes = 2 * 1024 * 1024;
        private const int MaxImageSize = 512;

        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        private readonly SupabaseStorage storage;
        private readonly string bucket;

        public AvatarService(SupabaseStorage storage, string bucket)
        {
            this.storage = storage;
            this.bucket = bucket;
        }

        public static string PathFor(string userId) => userId + "/avatar.png";

        public static bool TryGetCached(string path, out Sprite sprite) =>
            Cache.TryGetValue(path ?? string.Empty, out sprite) && sprite != null;

        public static void ClearCache()
        {
            foreach (var sprite in Cache.Values)
            {
                if (sprite == null) continue;
                Object.Destroy(sprite.texture);
                Object.Destroy(sprite);
            }
            Cache.Clear();
        }

        public static async System.Threading.Tasks.Task<Sprite> LoadOwnAvatarAsync()
        {
            var client = SupabaseClient.Shared;
            var session = client?.Auth.CurrentSession;
            if (session == null) return null;

            var profiles = new Auth.UserProfileRepository(client.Database, client.Settings.ProfilesTable);
            var profile = await profiles.GetAsync(session.userId);
            if (!profile.Success || profile.Value == null || string.IsNullOrEmpty(profile.Value.avatar_path)) return null;

            var service = new AvatarService(client.Storage, client.Settings.AvatarsBucket);
            var avatar = await service.LoadAsync(profile.Value.avatar_path);
            return avatar.Success ? avatar.Value : null;
        }

        public async Task<SupabaseResult<Sprite>> LoadAsync(string path)
        {
            if (string.IsNullOrEmpty(path)) return SupabaseResult<Sprite>.Ok(null);
            if (TryGetCached(path, out var cached)) return SupabaseResult<Sprite>.Ok(cached);

            var download = await storage.DownloadAsync(bucket, path);
            if (!download.Success) return SupabaseResult<Sprite>.Fail(download.Error);
            if (download.Value == null || download.Value.Length == 0) return SupabaseResult<Sprite>.Ok(null);

            var sprite = SpriteFromBytes(download.Value);
            if (sprite == null) return SupabaseResult<Sprite>.Fail(SupabaseErrorKind.Unknown, "The avatar file isn't a valid image.");
            Cache[path] = sprite;
            return SupabaseResult<Sprite>.Ok(sprite);
        }

        public async Task<SupabaseResult<string>> UploadPresetAsync(string userId, Sprite preset)
        {
            byte[] png = EncodeSprite(preset, MaxImageSize);
            if (png == null) return SupabaseResult<string>.Fail(SupabaseErrorKind.Unknown, "Couldn't read the avatar image.");
            if (png.Length > MaxUploadBytes) return SupabaseResult<string>.Fail(SupabaseErrorKind.FileTooLarge, "Avatar is over 2 MB.");

            string path = PathFor(userId);
            var upload = await storage.UploadAsync(bucket, path, png, "image/png", upsert: true);
            if (!upload.Success) return SupabaseResult<string>.Fail(upload.Error);

            var sprite = SpriteFromBytes(png);
            if (sprite != null) Cache[path] = sprite;
            return SupabaseResult<string>.Ok(path);
        }

        private static Sprite SpriteFromBytes(byte[] bytes)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(bytes))
            {
                Object.Destroy(texture);
                return null;
            }
            texture.wrapMode = TextureWrapMode.Clamp;
            return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
        }

        public static byte[] EncodeSprite(Sprite sprite, int maxSize)
        {
            if (sprite == null || sprite.texture == null) return null;
            var source = sprite.texture;
            Rect area = sprite.textureRect;
            float scale = Mathf.Min(1f, maxSize / Mathf.Max(area.width, area.height));

            int fullWidth = Mathf.Max(1, Mathf.RoundToInt(source.width * scale));
            int fullHeight = Mathf.Max(1, Mathf.RoundToInt(source.height * scale));
            int width = Mathf.Max(1, Mathf.RoundToInt(area.width * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(area.height * scale));

            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(fullWidth, fullHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D result = null;
            try
            {
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                result = new Texture2D(width, height, TextureFormat.RGBA32, false);
                result.ReadPixels(new Rect(area.x * scale, area.y * scale, width, height), 0, 0);
                result.Apply();
                return result.EncodeToPNG();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                if (result != null) Object.Destroy(result);
            }
        }
    }
}
