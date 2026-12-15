using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.UI
{
    public class FormField : MonoBehaviour, Theming.IThemeable
    {
        [SerializeField] private TMP_InputField input;
        [SerializeField] private Image border;
        [SerializeField] private TMP_Text errorLabel;

        private bool hasError;
        private bool isFocused;

        private Color normalBorder = UITheme.SurfaceBorder;
        private Color focusBorder = UITheme.FocusBorder;
        private Color errorBorder = UITheme.Error;

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            normalBorder = palette.Get(Theming.ThemeRole.Border);
            focusBorder = palette.Get(Theming.ThemeRole.AccentSoft);
            errorBorder = palette.Get(Theming.ThemeRole.Error);
            if (errorLabel != null) errorLabel.color = errorBorder;
            RefreshBorder();
        }

        public TMP_InputField Input => input;
        public string Value => input.text;
        public string TrimmedValue => input.text.Trim();

        private void Awake()
        {
            input.onSelect.AddListener(_ => { isFocused = true; RefreshBorder(); });
            input.onDeselect.AddListener(_ => { isFocused = false; RefreshBorder(); });
            input.onValueChanged.AddListener(_ => { if (hasError) ClearError(); });
            ClearError();
        }

        public void SetError(string message)
        {
            hasError = !string.IsNullOrEmpty(message);
            LocalizedText.Set(errorLabel, message ?? string.Empty);
            errorLabel.gameObject.SetActive(hasError);
            RefreshBorder();
        }

        public void ClearError() => SetError(null);

        public bool Apply(string errorOrNull)
        {
            SetError(errorOrNull);
            return errorOrNull == null;
        }

        public void Focus()
        {
            input.Select();
            input.ActivateInputField();
        }

        public void SetInteractable(bool interactable) => input.interactable = interactable;

        private void RefreshBorder()
        {
            if (border == null) return;
            border.color = hasError ? errorBorder
                : isFocused ? focusBorder
                : normalBorder;
        }
    }
}
