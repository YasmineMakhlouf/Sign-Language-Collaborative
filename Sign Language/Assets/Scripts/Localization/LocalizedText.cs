using System.Collections.Generic;
using SawtakBeidak.Games;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace SawtakBeidak.Localization
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_Text))]
    public class LocalizedText : MonoBehaviour
    {
        [SerializeField, Tooltip("Follow the reading direction: Left/Right alignment is swapped when the interface " +
                                 "language reads the other way than this label was designed for.")]
        private bool mirrorAlignment = true;

        [SerializeField, Tooltip("Off for user content (chat messages, names, bios): the text is only shaped, never translated.")]
        private bool translateText = true;

        [SerializeField, Tooltip("Font for Arabic text on this label. Empty = the Arabic font in Resources/Localization/LocalizationSettings.")]
        private TMP_FontAsset arabicFont;

        [SerializeField, Tooltip("Filled by Localization > Prepare App: the text when the label was prepared (report only).")]
        private string preparedFrom;

        private TMP_Text label;
        private bool ready, subscribed, designKnown, designRtl;
        private string source, appliedText;
        private object[] args;

        private TMP_FontAsset designFont, appliedFont;
        private Material designMaterial;
        private HorizontalAlignmentOptions designAlign, appliedAlign;
        private FontStyles designStyle, appliedStyle;
        private List<OTL_FeatureTag> designFeatures;

        public string PreparedFrom => preparedFrom;
        public string Source => source;

        public bool TranslateText
        {
            get => translateText;
            set { if (translateText == value) return; translateText = value; if (ready) Apply(); }
        }

        public static void Set(TMP_Text label, string source, params object[] args)
        {
            if (label == null) return;
            if (!Application.isPlaying)
            {
                label.text = args != null && args.Length > 0 ? SafeFormat(source, args) : source ?? string.Empty;
                return;
            }
            Ensure(label).SetSource(source, args);
        }

        public static LocalizedText Ensure(TMP_Text label)
        {
            var localized = label.GetComponent<LocalizedText>();
            return localized != null ? localized : label.gameObject.AddComponent<LocalizedText>();
        }

        public void SetSource(string text, object[] values)
        {
            Init();
            source = text ?? string.Empty;
            args = values != null && values.Length > 0 ? values : null;
            Apply();
        }

        private void Awake()
        {
            Init();
            if (source == null) source = label.text;
            Apply();
        }

        private static readonly List<LocalizedText> Active = new List<LocalizedText>();
        private int activeIndex = -1;

        private void OnEnable()
        {
            if (!subscribed) { Loc.Changed += Apply; subscribed = true; }
            if (activeIndex < 0) { activeIndex = Active.Count; Active.Add(this); }
            if (ready && source != null) { PickUpExternalText(); Apply(); }
        }

        private void OnDisable()
        {
            if (subscribed) { Loc.Changed -= Apply; subscribed = false; }
            if (activeIndex >= 0)
            {
                int last = Active.Count - 1;
                var moved = Active[last];
                Active[activeIndex] = moved;
                moved.activeIndex = activeIndex;
                Active.RemoveAt(last);
                activeIndex = -1;
            }
        }

        internal static void CheckAll()
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var t = Active[i];
                if (t == null || !t.ready || t.label == null) continue;
                if (!ReferenceEquals(t.label.text, t.appliedText)) { t.PickUpExternalText(); t.Apply(); }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Active.Clear();

        private void PickUpExternalText()
        {
            string current = label.text;
            if (ReferenceEquals(current, appliedText) || current == appliedText) return;
            source = current;
            args = null;
        }

        private void Init()
        {
            if (ready) return;
            label = GetComponent<TMP_Text>();
            designFont = appliedFont = label.font;
            designMaterial = label.fontSharedMaterial;
            designAlign = appliedAlign = label.horizontalAlignment;
            designStyle = appliedStyle = label.fontStyle;
            designFeatures = label.fontFeatures != null ? new List<OTL_FeatureTag>(label.fontFeatures) : null;
            if (gameObject.scene.name == "SignUniverse" || GetComponent("ArabicLabel") != null)
            {
                designRtl = true;
                designKnown = true;
            }
            ready = true;
        }

        private void Sync()
        {
            if (label.font != appliedFont)
            {
                designFont = label.font;
                designMaterial = label.fontSharedMaterial;
            }
            if (label.horizontalAlignment != appliedAlign) designAlign = label.horizontalAlignment;
            if (label.fontStyle != appliedStyle) designStyle = label.fontStyle;
        }

        public void Apply()
        {
            if (!ready || label == null || source == null) return;
            Sync();

            if (!designKnown && !string.IsNullOrWhiteSpace(source))
            {
                designRtl = ArabicShaper.ContainsArabic(source) && !HasLatinLetter(source) && !IsAppName(source);
                designKnown = true;
            }

            if (IsAlreadyShaped(source))
            {
                // A script shaped this Arabic itself (presentation forms): never reshape it; only the alignment follows.
                SetAlignment();
                EllipsisGlyph.Ensure(label);
                appliedText = label.text;
                return;
            }

            string text = translateText ? (args != null ? Loc.T(source, args) : Loc.T(source))
                        : (args != null ? SafeFormat(source, args) : source);
            bool arabic = ArabicShaper.ContainsArabic(text);

            var font = designFont;
            var style = designStyle;
            if (arabic && !HasArabic(designFont))
            {
                var settings = LocalizationSettings.Instance;
                var chosen = arabicFont != null ? arabicFont
                           : settings != null ? settings.ArabicFontFor(designFont, designStyle, label.fontWeight) : null;
                if (chosen != null)
                {
                    font = chosen;
                    style &= ~FontStyles.Bold;
                }
            }
            if (label.font != font)
            {
                label.font = font;
                if (font == designFont && designMaterial != null) label.fontSharedMaterial = designMaterial;
            }
            label.fontStyle = style;

            if (arabic) ArabicText.Apply(label, text, false);
            else
            {
                label.isRightToLeftText = false;
                if (designFeatures != null) label.fontFeatures = new List<OTL_FeatureTag>(designFeatures);
                label.text = text;
            }
            if (translateText) SetAlignment();
            EllipsisGlyph.Ensure(label);

            appliedText = label.text;
            appliedFont = label.font;
            appliedStyle = label.fontStyle;
        }

        private void SetAlignment()
        {
            bool mirror = mirrorAlignment && designKnown && Loc.IsRtl != designRtl;
            var align = mirror ? Mirror(designAlign) : designAlign;
            label.horizontalAlignment = align;
            appliedAlign = align;
        }

        /// <summary>True for text already converted to Arabic presentation forms (shaped by a script).</summary>
        public static bool IsAlreadyShaped(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text) if (c >= 'ﭐ' && c <= 'ﻼ') return true;
            return false;
        }

        private static bool HasLatinLetter(string text) => ArabicLayout.HasLatinLetter(text);

        private static bool IsAppName(string text)
        {
            return Loc.IsAppName(text);
        }

        private static bool HasArabic(TMP_FontAsset font) => font != null && font.HasCharacter('ب');

        public static HorizontalAlignmentOptions Mirror(HorizontalAlignmentOptions a) =>
            a == HorizontalAlignmentOptions.Left ? HorizontalAlignmentOptions.Right
            : a == HorizontalAlignmentOptions.Right ? HorizontalAlignmentOptions.Left
            : a;

        private static string SafeFormat(string pattern, object[] values)
        {
            try { return string.Format(System.Globalization.CultureInfo.InvariantCulture, pattern ?? string.Empty, values); }
            catch (System.FormatException) { return pattern ?? string.Empty; }
        }
    }

    internal static class EllipsisGlyph
    {
        private const uint Ellipsis = 0x2026;

        // TextMesh Pro looks up the overflow ellipsis with the label's weight and style but, unlike ordinary
        // characters, never retries with the regular face, so bold or italic labels lose the "…" when the font
        // has no separate bold/italic typeface. This maps that style's lookup key to the regular "…" glyph.
        public static void Ensure(TMP_Text label)
        {
            if (label == null || label.overflowMode != TextOverflowModes.Ellipsis) return;
            var font = label.font;
            if (font == null) return;

            FontStyles style = label.fontStyle;
            bool italic = (style & FontStyles.Italic) == FontStyles.Italic;
            FontWeight weight = (style & FontStyles.Bold) == FontStyles.Bold ? FontWeight.Bold : label.fontWeight;
            if (!italic && weight == FontWeight.Regular) return;

            uint key = ((0x80u | ((uint)style << 4) | ((uint)weight / 100)) << 24) | Ellipsis;
            var table = font.characterLookupTable;
            if (table == null || table.ContainsKey(key)) return;
            if (!table.TryGetValue(Ellipsis, out var character))
            {
                if (!font.HasCharacter((char)Ellipsis, false, true)) return;
                table = font.characterLookupTable;
                if (table == null || !table.TryGetValue(Ellipsis, out character)) return;
            }
            if (character != null && character.textAsset != null) table[key] = character;
        }
    }
}
