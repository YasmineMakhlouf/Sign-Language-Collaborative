using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.Roadmap
{
    [RequireComponent(typeof(Button))]
    [DisallowMultipleComponent]
    public class NavButtonView : MonoBehaviour, Theming.IThemeable
    {
        [SerializeField] private string label = "Learn";
        [SerializeField] private Sprite icon;
        [SerializeField] private bool selected;

        [Header("Parts")]
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text labelText;
        [SerializeField] private GameObject selectedBackground;

        [Header("Colors")]
        [SerializeField] private Color selectedColor = RoadmapTheme.NavSelected;
        [SerializeField] private Color normalColor = RoadmapTheme.NavNormal;

        public event Action<NavButtonView> Clicked;
        public string Label => label;
        public bool Selected => selected;
        public RectTransform Indicator => selectedBackground != null ? selectedBackground.transform as RectTransform : null;

        private void Awake()
        {
            GetComponent<Button>().onClick.AddListener(() => Clicked?.Invoke(this));
            Apply();
        }

        public void SetSelected(bool value)
        {
            selected = value;
            Apply();
        }

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            selectedColor = palette.Get(Theming.ThemeRole.NavSelected);
            normalColor = palette.Get(Theming.ThemeRole.NavNormal);
            Apply();
        }

        public void Apply()
        {
            Color color = selected ? selectedColor : normalColor;
            if (labelText != null)
            {
                labelText.color = color;
                labelText.fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
                LocalizedText.Set(labelText, label);
            }
            if (iconImage != null)
            {
                iconImage.sprite = icon;
                iconImage.color = color;
            }
            if (selectedBackground != null) selectedBackground.SetActive(selected);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) Apply(); };
        }
#endif
    }
}
