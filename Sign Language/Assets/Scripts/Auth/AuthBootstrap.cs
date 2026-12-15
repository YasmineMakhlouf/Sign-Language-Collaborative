using SawtakBeidak.Supabase;
using SawtakBeidak.Supabase.Storage;
using UnityEngine;

namespace SawtakBeidak.Auth
{
    internal static class AuthBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            AuthServices.Current = null;
            SupabaseClient.Shared = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            var settings = SupabaseSettings.Load();
            if (settings == null)
            {
                Debug.LogWarning("[Auth] Supabase isn't configured: Resources/SupabaseSettings.asset not found. " +
                                 "Create it with Idak Sawtak > Supabase Settings.");
                return;
            }

            if (!settings.TryValidate(out string problem))
            {
                Debug.LogError("[Auth] Supabase settings are invalid: " + problem);
                return;
            }

            var storage = SecureStorage.CreateDefault();
            if (!storage.IsHardwareBacked && !Application.isEditor)
                Debug.LogWarning("[Auth] This platform has no secure storage; sessions are development-grade only.");

            var client = new SupabaseClient(settings, storage);
            SupabaseClient.Shared = client;
            var profiles = new UserProfileRepository(client.Database, settings.ProfilesTable);
            AuthServices.Current = new SupabaseAuthService(client, profiles);
        }
    }
}
