using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace SawtakBeidak.Games
{
    public static class ArabicText
    {
        public static void Apply(TMP_Text label, string logical) => Apply(label, logical, true);

        public static void Apply(TMP_Text label, string logical, bool translate)
        {
            if (label == null) return;
            if (translate && Application.isPlaying) logical = Localization.Loc.T(logical);
            if (!ArabicShaper.ContainsArabic(logical))
            {
                label.isRightToLeftText = false;
                label.text = logical ?? string.Empty;
                return;
            }
            UseShapedArabicFeatures(label);
            UseRealBold(label);
            if (Application.isPlaying && !ArabicLayout.UseRightToLeft(logical, Localization.Loc.IsRtl))
            {
                label.isRightToLeftText = false;
                label.text = Learning.InlineArabic.Fix(logical, ArabicShaper.Shape);
                return;
            }
            label.isRightToLeftText = true;
            label.text = ArabicLayout.ShapeRightToLeft(logical);
        }

        public static void ApplyAuto(TMP_Text label, string text) => Apply(label, text, true);

        private static void UseRealBold(TMP_Text label)
        {
            if ((label.fontStyle & FontStyles.Bold) == 0) return;
            var settings = Localization.LocalizationSettings.Instance;
            var bold = settings != null ? settings.ArabicFontFor(label.font, FontStyles.Bold, FontWeight.Bold) : null;
            if (bold != null && bold != label.font && bold.HasCharacter('ب')) label.font = bold;
            label.fontStyle &= ~FontStyles.Bold;
        }

        /// <summary>
        /// Prepares a label for text that is already shaped into Arabic presentation forms. Almarai's pair kerning (all
        /// 262 pairs start with ر or ز) is written for right-to-left shaping engines and TextMesh Pro applies it to the
        /// wrong glyph, so ر / ز overlap the next letter. Its ligatures are matched against the same presentation forms,
        /// so names containing ريال or الله turn into the ﷼ or ﷲ symbol. Shaped text already has every contextual form
        /// and the lam-alef ligatures, so both features are switched off; mark positioning is kept.
        /// </summary>
        public static void UseShapedArabicFeatures(TMP_Text label)
        {
            var features = label.fontFeatures;
            if (features == null || features.Count == 0) return;
            bool changed = false;
            var kept = new List<OTL_FeatureTag>(features.Count);
            foreach (var f in features)
            {
                if (f == OTL_FeatureTag.kern || f == OTL_FeatureTag.liga || f == 0) { changed = true; continue; }
                kept.Add(f);
            }
            if (changed) label.fontFeatures = kept;
        }
    }
}
