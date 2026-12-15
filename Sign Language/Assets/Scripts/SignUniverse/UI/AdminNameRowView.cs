using System;
using SawtakBeidak.Games;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.SignUniverse.UI
{
    public class AdminNameRowView : MonoBehaviour
    {
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private GameObject hiddenTag;
        [SerializeField, Tooltip("Shown for an older name that was added without signing.")] private GameObject unsignedTag;
        [SerializeField] private Button editButton;
        [SerializeField] private Button hideButton;
        [SerializeField] private TMP_Text hideLabel;
        [SerializeField] private Button removeButton;
        [SerializeField] private Button focusButton;

        private const float DefaultWidth = 960f;
        private const float EdgeMargin = 20f;
        private const float Gap = 16f;
        private const float MinHeight = 130f;
        private const float TagHeight = 46f;
        private const float BlockWidth = 520f;
        private static readonly float[] ButtonOffsets = { 480f, 365f, 225f, 85f };

        private RectTransform rect;
        private LayoutElement layoutElement;
        private float lastWidth = -1f;
        private bool lastRtl;

        public AdminNameItem Item { get; private set; }
        public event Action<AdminNameRowView> EditRequested, HideToggled, RemoveRequested, FocusRequested;

        private void Awake()
        {
            if (editButton != null) editButton.onClick.AddListener(() => EditRequested?.Invoke(this));
            if (hideButton != null) hideButton.onClick.AddListener(() => HideToggled?.Invoke(this));
            if (removeButton != null) removeButton.onClick.AddListener(() => RemoveRequested?.Invoke(this));
            if (focusButton != null) focusButton.onClick.AddListener(() => FocusRequested?.Invoke(this));
        }

        private void OnEnable()
        {
            Loc.Changed += OnLanguageChanged;
            ApplyLayout(true);
        }

        private void OnDisable() => Loc.Changed -= OnLanguageChanged;

        private void OnLanguageChanged() => ApplyLayout(true);

        private void OnRectTransformDimensionsChange()
        {
            if (isActiveAndEnabled) ApplyLayout(false);
        }

        public void Bind(AdminNameItem item)
        {
            Item = item;
            if (nameLabel != null) ArabicText.ApplyAuto(nameLabel, item.name);
            if (hiddenTag != null) hiddenTag.SetActive(item.IsHidden);
            if (unsignedTag != null) unsignedTag.SetActive(!item.verified);
            if (hideLabel != null) ArabicText.Apply(hideLabel, item.IsHidden ? UniverseText.Show : UniverseText.Hide);
            if (nameLabel != null) nameLabel.alpha = item.IsHidden ? 0.5f : 1f;
            ApplyLayout(true);
        }

        private void ApplyLayout(bool force)
        {
            if (nameLabel == null) return;
            if (rect == null) rect = transform as RectTransform;
            if (layoutElement == null) layoutElement = GetComponent<LayoutElement>();
            float width = rect.rect.width > 1f ? rect.rect.width : DefaultWidth;
            bool rtl = Loc.IsRtl;
            if (!force && Mathf.Approximately(width, lastWidth) && rtl == lastRtl) return;
            lastWidth = width;
            lastRtl = rtl;

            float side = rtl ? 0f : 1f;
            float sign = rtl ? -1f : 1f;
            PlaceButton(focusButton, side, sign, ButtonOffsets[0]);
            PlaceButton(editButton, side, sign, ButtonOffsets[1]);
            PlaceButton(hideButton, side, sign, ButtonOffsets[2]);
            PlaceButton(removeButton, side, sign, ButtonOffsets[3]);

            bool tagged = (hiddenTag != null && hiddenTag.activeSelf) || (unsignedTag != null && unsignedTag.activeSelf);
            PlaceTag(hiddenTag, rtl, 0f);
            PlaceTag(unsignedTag, rtl, 120f);

            var name = nameLabel.rectTransform;
            float top = tagged ? TagHeight : 0f;
            name.anchorMin = Vector2.zero;
            name.anchorMax = Vector2.one;
            name.pivot = new Vector2(0.5f, 0.5f);
            float near = EdgeMargin;
            float far = BlockWidth + Gap + EdgeMargin;
            name.offsetMin = new Vector2(rtl ? far : near, 0f);
            name.offsetMax = new Vector2(rtl ? -near : -far, -top);
            nameLabel.alignment = rtl ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
            nameLabel.textWrappingMode = TextWrappingModes.Normal;
            nameLabel.overflowMode = TextOverflowModes.Overflow;

            if (layoutElement != null)
            {
                float textWidth = Mathf.Max(80f, width - near - far);
                bool auto = nameLabel.enableAutoSizing;
                float size = nameLabel.fontSize;
                nameLabel.enableAutoSizing = false;
                nameLabel.fontSize = nameLabel.fontSizeMin;
                float needed = nameLabel.GetPreferredValues(nameLabel.text, textWidth, 0f).y + top + 30f;
                nameLabel.fontSize = size;
                nameLabel.enableAutoSizing = auto;
                float height = Mathf.Max(MinHeight, needed);
                layoutElement.minHeight = height;
                layoutElement.preferredHeight = height;
            }
        }

        private static void PlaceButton(Button button, float side, float sign, float offset)
        {
            if (button == null) return;
            var r = (RectTransform)button.transform;
            r.anchorMin = r.anchorMax = new Vector2(side, 0.5f);
            r.anchoredPosition = new Vector2(-sign * offset, 0f);
        }

        private void PlaceTag(GameObject tag, bool rtl, float inset)
        {
            if (tag == null) return;
            var r = (RectTransform)tag.transform;
            float side = rtl ? 1f : 0f;
            r.anchorMin = r.anchorMax = new Vector2(side, 1f);
            float half = r.sizeDelta.x * 0.5f;
            r.anchoredPosition = new Vector2((rtl ? -1f : 1f) * (EdgeMargin + half + inset), -26f);
        }

        public void SetInteractable(bool on)
        {
            foreach (var b in new[] { editButton, hideButton, removeButton, focusButton })
                if (b != null) b.interactable = on;
        }
    }
}
