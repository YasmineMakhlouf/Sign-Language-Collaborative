using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SawtakBeidak.Push
{
    public sealed class PushMessage
    {
        public PushMessage(IReadOnlyDictionary<string, string> data, bool opened)
        {
            Data = data ?? new Dictionary<string, string>();
            Opened = opened;
        }

        public IReadOnlyDictionary<string, string> Data { get; }

        public bool Opened { get; }
    }

    public interface IPushMessagingProvider
    {
        event Action<string> TokenReceived;

        event Action<PushMessage> MessageReceived;

        Task<bool> InitializeAsync();

        Task<string> GetTokenAsync();

        Task DeleteTokenAsync();
    }

    public static class PushMessagingProviders
    {
        private static Func<IPushMessagingProvider> factory;

        public static bool IsAvailable => factory != null;

        public static void Register(Func<IPushMessagingProvider> create) => factory = create;

        public static void Reset() => factory = null;

        public static IPushMessagingProvider Create() => factory?.Invoke();
    }
}
