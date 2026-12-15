using SawtakBeidak.Games;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;

namespace SawtakBeidak.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(TMP_InputField))]
    public class ArabicInputDisplay : MonoBehaviour
    {
        private TMP_InputField input;
        private TMP_Text display;
        private Color textColor;
        private Color caretColor;
        private bool customCaret;
        private bool showingArabic;
        private string shownValue;

        public static void AttachTo(TMP_InputField field)
        {
            if (field == null || field.textComponent == null) return;
            if (field.contentType == TMP_InputField.ContentType.Password || field.inputType == TMP_InputField.InputType.Password) return;
            if (field.GetComponent<ArabicInputDisplay>() != null) return;
            if (field.GetComponent("ArabicInputMirror") != null) return;
            field.gameObject.AddComponent<ArabicInputDisplay>();
        }

        private void Awake()
        {
            input = GetComponent<TMP_InputField>();
            input.onValueChanged.AddListener(_ => Refresh());
        }

        private void OnEnable() => Refresh();

        private void LateUpdate()
        {
            if (input != null && input.text != shownValue) Refresh();
        }

        private void EnsureDisplay()
        {
            if (display != null || input.textComponent == null) return;
            var source = input.textComponent;
            var go = new GameObject("ArabicDisplay", typeof(RectTransform));
            go.layer = source.gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(source.transform.parent, false);
            var from = source.rectTransform;
            rect.anchorMin = from.anchorMin;
            rect.anchorMax = from.anchorMax;
            rect.pivot = from.pivot;
            rect.offsetMin = from.offsetMin;
            rect.offsetMax = from.offsetMax;
            rect.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
            var label = go.AddComponent<TextMeshProUGUI>();
            label.raycastTarget = false;
            label.font = source.font;
            label.fontSharedMaterial = source.fontSharedMaterial;
            label.fontSize = source.fontSize;
            label.enableAutoSizing = source.enableAutoSizing;
            label.fontSizeMin = source.fontSizeMin;
            label.fontSizeMax = source.fontSizeMax;
            label.fontStyle = source.fontStyle;
            label.margin = source.margin;
            label.verticalAlignment = source.verticalAlignment;
            label.textWrappingMode = input.lineType == TMP_InputField.LineType.SingleLine ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Masking;
            label.richText = false;
            var localized = go.AddComponent<LocalizedText>();
            localized.TranslateText = false;
            display = label;
            textColor = source.color;
            customCaret = input.customCaretColor;
            caretColor = input.caretColor;
        }

        public void Refresh()
        {
            if (input == null) return;
            string value = input.text ?? string.Empty;
            shownValue = value;
            bool arabic = ArabicShaper.ContainsArabic(value);
            if (!arabic)
            {
                if (showingArabic) ShowNative();
                return;
            }
            EnsureDisplay();
            if (display == null) return;
            if (!showingArabic)
            {
                textColor = input.textComponent.color;
                customCaret = input.customCaretColor;
                caretColor = input.caretColor;
            }
            showingArabic = true;
            var color = textColor;
            input.textComponent.color = new Color(color.r, color.g, color.b, 0f);
            input.customCaretColor = true;
            input.caretColor = new Color(caretColor.r, caretColor.g, caretColor.b, 0f);
            display.color = color;
            display.horizontalAlignment = StartsWithArabic(value) ? HorizontalAlignmentOptions.Right : HorizontalAlignmentOptions.Left;
            display.gameObject.SetActive(true);
            LocalizedText.Set(display, value);
        }

        private void ShowNative()
        {
            showingArabic = false;
            if (input.textComponent != null) input.textComponent.color = textColor;
            input.customCaretColor = customCaret;
            input.caretColor = caretColor;
            if (display != null) display.gameObject.SetActive(false);
        }

        private static bool StartsWithArabic(string text)
        {
            foreach (char c in text)
            {
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return false;
                if (ArabicShaper.ContainsArabic(c.ToString())) return true;
            }
            return false;
        }

        private void OnDestroy()
        {
            if (display != null) Destroy(display.gameObject);
        }
    }
}
