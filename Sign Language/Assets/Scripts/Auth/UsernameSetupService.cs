using System;
using System.Threading.Tasks;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Auth
{
    public static class UsernameSetupService
    {
        public enum Status { Done, Required, Unknown }

        [Serializable] private class StatusDto { public bool ok; public bool needs_username; public string username; }
        [Serializable] private class ChooseDto { public bool ok; public string error; public string username; }

        public static async Task<Status> CheckAsync()
        {
            var client = SupabaseClient.Shared;
            if (client?.Auth.CurrentSession == null) return Status.Unknown;
            var result = await client.Database.RpcAsync("get_my_account_status", "{}");
            if (!result.Success) return Status.Unknown;
            try
            {
                var dto = JsonUtility.FromJson<StatusDto>(result.Value);
                if (dto == null || !dto.ok) return Status.Unknown;
                return dto.needs_username ? Status.Required : Status.Done;
            }
            catch (Exception)
            {
                return Status.Unknown;
            }
        }

        public static async Task<string> CheckAvailabilityAsync(string username)
        {
            var client = SupabaseClient.Shared;
            if (client == null) return null;
            var result = await client.Database.RpcAsync("check_username_available",
                SupabaseDatabase.BuildJsonObject(new[] { new System.Collections.Generic.KeyValuePair<string, string>("p_username", username) }));
            return result.Success ? (result.Value ?? string.Empty).Trim().Trim('"') : null;
        }

        public static async Task<string> ChooseAsync(string username)
        {
            var client = SupabaseClient.Shared;
            if (client?.Auth.CurrentSession == null) return "Please log in again.";
            var result = await client.Database.RpcAsync("choose_username",
                SupabaseDatabase.BuildJsonObject(new[] { new System.Collections.Generic.KeyValuePair<string, string>("p_username", username) }));
            if (!result.Success)
                return result.Error.Kind == SupabaseErrorKind.Network ? "You're offline. Check your connection and try again."
                    : "Couldn't save your username. Please try again.";
            var dto = JsonUtility.FromJson<ChooseDto>(result.Value);
            if (dto != null && dto.ok) return null;
            return Message(dto?.error);
        }

        public static string Message(string code)
        {
            switch (code)
            {
                case "available": return "Available";
                case "taken": return "That username is already taken (upper / lower case doesn't matter).";
                case "reserved": return "That username is reserved. Please choose another one.";
                case "invalid": return "Use 3–20 letters, numbers or _, starting with a letter.";
                case "yours": return "That's the temporary name we gave you. Please choose your own.";
                default: return "Couldn't check that username. Please try again.";
            }
        }
    }
}
