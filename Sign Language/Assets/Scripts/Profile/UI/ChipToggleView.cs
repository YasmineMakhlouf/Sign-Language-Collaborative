using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    [RequireComponent(typeof(Toggle))]
    public class ChipToggleView : MonoBehaviour, Theming.IThemeable
    {
        [SerializeField] private string value;
        [SerializeField] private Image background;
        [SerializeField] private TMP_Text label;
        [SerializeField] private Color selectedBackground = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        [SerializeField] private Color normalBackground = new Color32(0x3A, 0x28, 0x60, 0xFF);
        [SerializeField] private Color selectedText = Color.white;
        [SerializeField] private Color normalText = new Color32(0xD7, 0xCC, 0xF0, 0xFF);

        public string Value => value;
        public Toggle Toggle { get; private set; }

        private void Awake()
        {
            Toggle = GetComponent<Toggle>();
            Toggle.onValueChanged.AddListener(_ => Apply());
            Apply();
        }

        public void SetIsOnWithoutNotify(bool on)
        {
            if (Toggle == null) Toggle = GetComponent<Toggle>();
            Toggle.SetIsOnWithoutNotify(on);
            Apply();
        }

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            selectedBackground = palette.Get(Theming.ThemeRole.Completed);
            normalBackground = palette.Get(Theming.ThemeRole.Surface);
            selectedText = palette.Get(Theming.ThemeRole.OnAccent);
            normalText = palette.Get(Theming.ThemeRole.TextSecondary);
            Apply();
        }

        private void Apply()
        {
            bool on = Toggle != null && Toggle.isOn;
            if (background != null) background.color = on ? selectedBackground : normalBackground;
            if (label != null) label.color = on ? selectedText : normalText;
        }
    }
}
