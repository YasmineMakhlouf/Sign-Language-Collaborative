using System;
using System.Collections;
using System.Collections.Generic;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AdminChipGroup : MonoBehaviour, IThemeable
    {
        [SerializeField] private Button[] buttons;
        [SerializeField] private Image[] backgrounds;
        [SerializeField] private TMP_Text[] labels;
        [SerializeField] private string[] values;
        [SerializeField] private int selectedIndex;
        [SerializeField] private Color selectedColor = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        [SerializeField] private Color normalColor = new Color32(0x3A, 0x2A, 0x5C, 0xFF);
        [SerializeField] private Color selectedText = Color.white;
        [SerializeField] private Color normalText = new Color32(0xD7, 0xCC, 0xF0, 0xFF);

        public string Value => values != null && selectedIndex >= 0 && selectedIndex < values.Length ? values[selectedIndex] : null;
        public int Count => values != null ? values.Length : 0;
        public int SelectedIndex => selectedIndex;
        public event Action<string> Changed;

        private ScrollRect scroll;
        private Coroutine reveal;

        private void Awake()
        {
            scroll = GetComponent<ScrollRect>();
            if (scroll != null)
            {
                scroll.inertia = true;
                scroll.decelerationRate = 0.135f;
                scroll.scrollSensitivity = 30f;
                if (scroll.movementType == ScrollRect.MovementType.Clamped) scroll.movementType = ScrollRect.MovementType.Elastic;
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                buttons[i].onClick.AddListener(() => Select(index, true));
            }
            Apply();
        }

        public void Select(string value, bool notify = false)
        {
            int index = Array.IndexOf(values, value);
            if (index >= 0) Select(index, notify);
        }

        public void SelectIndex(int index, bool notify)
        {
            if (values == null || index < 0 || index >= values.Length) return;
            Select(index, notify);
        }

        private void Select(int index, bool notify)
        {
            bool changed = index != selectedIndex;
            selectedIndex = index;
            Apply();
            Reveal(index);
            if (notify && changed) Changed?.Invoke(Value);
        }

        private void Reveal(int index)
        {
            if (scroll == null || scroll.content == null || scroll.viewport == null || !isActiveAndEnabled) return;
            if (index < 0 || index >= buttons.Length || buttons[index] == null) return;
            if (reveal != null) StopCoroutine(reveal);
            reveal = StartCoroutine(RevealRoutine((RectTransform)buttons[index].transform));
        }

        private IEnumerator RevealRoutine(RectTransform item)
        {
            yield return null;
            var content = scroll.content;
            float contentWidth = content.rect.width, viewWidth = scroll.viewport.rect.width;
            if (contentWidth <= viewWidth + 1f) { reveal = null; yield break; }
            float fromLeft = item.localPosition.x + item.rect.center.x - content.rect.xMin;
            float target = Mathf.Clamp01((fromLeft - viewWidth * 0.5f) / (contentWidth - viewWidth));
            float start = scroll.horizontalNormalizedPosition;
            scroll.StopMovement();
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.25f)
            {
                scroll.horizontalNormalizedPosition = Mathf.Lerp(start, target, 1f - (1f - t) * (1f - t));
                yield return null;
            }
            scroll.horizontalNormalizedPosition = target;
            reveal = null;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            selectedColor = palette.Get(ThemeRole.Completed);
            normalColor = palette.Get(ThemeRole.Pill);
            selectedText = palette.Get(ThemeRole.OnAccent);
            normalText = palette.Get(ThemeRole.TextSecondary);
            Apply();
        }

        private void Apply()
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                bool on = i == selectedIndex;
                if (i < backgrounds.Length && backgrounds[i] != null) backgrounds[i].color = on ? selectedColor : normalColor;
                if (i < labels.Length && labels[i] != null) labels[i].color = on ? selectedText : normalText;
            }
        }
    }
}
