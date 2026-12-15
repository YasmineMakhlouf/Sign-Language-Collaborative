using UnityEngine;

namespace SawtakBeidak.Learning.Recognition
{
    public static class RecognitionDiagnostics
    {
        public const string PrefKey = "SawtakBeidak.RecognitionDiagnostics";

        public static bool Enabled
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return PlayerPrefs.GetInt(PrefKey, 0) == 1;
#else
                return false;
#endif
            }
        }

        public const string UnavailableMessage = "Sign checking isn't available on this device right now.";
    }
}
