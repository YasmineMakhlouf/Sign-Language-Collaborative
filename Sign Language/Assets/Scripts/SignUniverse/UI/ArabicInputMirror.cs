using SawtakBeidak.Games;
using TMPro;
using UnityEngine;

namespace SawtakBeidak.SignUniverse.UI
{
    /// <summary>
    /// TextMesh Pro's input field doesn't shape Arabic while you type (letters would show disconnected and in the wrong
    /// order). This keeps the real input field (keyboard, selection, the phone's own text box) but makes its text
    /// invisible, and shows what was typed — shaped and right to left — in <see cref="display"/> at the same place.
    /// When empty, <see cref="display"/> shows the placeholder in a dimmer colour. The typed text itself is never changed.
    /// </summary>
    [RequireComponent(typeof(TMP_InputField))]
    public class ArabicInputMirror : MonoBehaviour
    {
        [SerializeField] private TMP_Text display;
        [SerializeField] private string placeholder = "مثلاً: نور";
        [SerializeField] private Color textColor = Color.white;
        [SerializeField] private Color placeholderColor = new Color(1f, 1f, 1f, 0.45f);

        private TMP_InputField input;

        public TMP_InputField Input => input != null ? input : input = GetComponent<TMP_InputField>();

        private void Awake()
        {
            var field = Input;
            if (field.textComponent != null) field.textComponent.color = new Color(1f, 1f, 1f, 0f);
            if (field.placeholder != null) field.placeholder.enabled = false;
            field.customCaretColor = true;
            field.caretColor = new Color(1f, 1f, 1f, 0f);
            field.selectionColor = new Color(1f, 1f, 1f, 0.15f);
            field.onValueChanged.AddListener(_ => Refresh());
            Refresh();
        }

        public void SetAlignment(TextAlignmentOptions alignment)
        {
            if (display != null) display.alignment = alignment;
            var field = Input;
            if (field != null && field.textComponent != null) field.textComponent.alignment = alignment;
        }

        public void SetText(string value)
        {
            Input.text = value ?? string.Empty;
            Refresh();
        }

        public void Refresh()
        {
            if (display == null) return;
            string value = Input.text;
            bool empty = string.IsNullOrEmpty(value);
            display.color = empty ? placeholderColor : textColor;
            ArabicText.ApplyAuto(display, empty ? placeholder : value);
        }
    }
}
