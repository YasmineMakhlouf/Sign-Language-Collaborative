using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Core
{
    public static class ProgressEvents
    {
        private static readonly HashSet<string> AwardingFunctions = new HashSet<string>(StringComparer.Ordinal)
        {
            "submit_lesson", "submit_game_session", "submit_game_level", "sync_achievements",
        };

        public static int Version { get; private set; }

        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Version = 0;
            Changed = null;
        }

        public static bool AwardsXp(string rpcFunction) => rpcFunction != null && AwardingFunctions.Contains(rpcFunction);

        public static void NotifyChanged()
        {
            Version++;
            Changed?.Invoke();
        }
    }
}
