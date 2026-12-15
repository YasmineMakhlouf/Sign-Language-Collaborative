using System;
using TMPro;
using UnityEngine;

namespace SawtakBeidak.Localization
{
    public class LocalizationSettings : ScriptableObject
    {
        public const string ResourcePath = "Localization/LocalizationSettings";

        [SerializeField] private TMP_FontAsset arabicRegular;
        [SerializeField] private TMP_FontAsset arabicBold;

        private static LocalizationSettings cached;
        private static bool loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            cached = null;
            loaded = false;
        }

        public static LocalizationSettings Instance
        {
            get
            {
                if (!loaded)
                {
                    cached = Resources.Load<LocalizationSettings>(ResourcePath);
                    loaded = true;
                }
                return cached;
            }
        }

        public TMP_FontAsset ArabicFontFor(TMP_FontAsset designFont, FontStyles style, FontWeight weight)
        {
            bool bold = (style & FontStyles.Bold) != 0 || weight >= FontWeight.SemiBold
                        || (designFont != null && designFont.name.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0);
            if (bold && arabicBold != null) return arabicBold;
            return arabicRegular != null ? arabicRegular : arabicBold;
        }

        public void Configure(TMP_FontAsset regular, TMP_FontAsset bold)
        {
            arabicRegular = regular;
            arabicBold = bold;
        }

        public bool IsConfigured => arabicRegular != null || arabicBold != null;
    }
}
