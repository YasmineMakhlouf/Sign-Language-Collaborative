using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Profile;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Community.UI
{
    public static class CommunityAvatars
    {
        private static readonly Dictionary<string, Task<Sprite>> InFlight = new Dictionary<string, Task<Sprite>>();
        private static readonly Dictionary<AvatarView, string> Requested = new Dictionary<AvatarView, string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            InFlight.Clear();
            Requested.Clear();
        }

        public static async void Show(AvatarView view, string path)
        {
            if (view == null) return;
            Requested[view] = path;
            if (string.IsNullOrEmpty(path))
            {
                view.SetSprite(null);
                return;
            }
            if (AvatarService.TryGetCached(path, out var cached))
            {
                view.SetSprite(cached);
                return;
            }

            view.SetSprite(null);
            var sprite = await Load(path);
            if (view == null) return;
            if (Requested.TryGetValue(view, out var latest) && latest == path) view.SetSprite(sprite);
        }

        private static Task<Sprite> Load(string path)
        {
            if (InFlight.TryGetValue(path, out var task)) return task;
            task = Download(path);
            InFlight[path] = task;
            return task;
        }

        private static async Task<Sprite> Download(string path)
        {
            var client = SupabaseClient.Shared;
            if (client == null) return null;
            var result = await new AvatarService(client.Storage, client.Settings.AvatarsBucket).LoadAsync(path);
            InFlight.Remove(path);
            return result.Success ? result.Value : null;
        }
    }
}
