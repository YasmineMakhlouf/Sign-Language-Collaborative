using System;
using System.Collections.Generic;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AdminTextCardView : MonoBehaviour, IThemeable
    {
        [SerializeField] private TMP_Text headerLabel;
        [SerializeField] private TMP_Text bodyLabel;
        [SerializeField] private Image background;
        [SerializeField] private Color normalColor = new Color32(0x3A, 0x28, 0x60, 0xF0);
        [SerializeField] private Color highlightColor = new Color32(0x6A, 0x2E, 0x4A, 0xF0);

        private bool highlighted;

        private void Awake() { if (bodyLabel != null) bodyLabel.richText = false; }

        public void Set(string header, string body, bool highlight = false)
        {
            headerLabel.text = header ?? string.Empty;
            headerLabel.gameObject.SetActive(!string.IsNullOrEmpty(header));
            bodyLabel.richText = false;
            bodyLabel.text = body ?? string.Empty;
            highlighted = highlight;
            if (background != null) background.color = highlight ? highlightColor : normalColor;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            normalColor = palette.Get(ThemeRole.Surface);
            if (background != null) background.color = highlighted ? highlightColor : normalColor;
        }
    }
}
