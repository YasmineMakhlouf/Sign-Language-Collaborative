using System;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Theming;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.ProgressPage
{
    public sealed class DetailRowData
    {
        public string Title;
        public string Subtitle;
        public string Value;
        public Sprite Icon;
        public ThemeRole IconRole = ThemeRole.Completed;
        public string Pill;
        public ThemeRole PillRole = ThemeRole.Accent;
        public int Stars = -1;
        public float Progress = -1f;
        public bool Chevron;
        public Action Clicked;
    }

    public class DetailRowView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Image iconCircle;
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text subtitleLabel;
        [SerializeField] private TMP_Text valueLabel;
        [SerializeField] private Image pill;
        [SerializeField] private TMP_Text pillLabel;
        [SerializeField] private StarRatingView stars;
        [SerializeField] private ProgressBarView bar;
        [SerializeField] private GameObject chevron;

        private Action clicked;

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => clicked?.Invoke());
        }

        public void Bind(DetailRowData data)
        {
            clicked = data.Clicked;
            if (button != null) button.interactable = data.Clicked != null;
            var palette = ThemeManager.Palette;

            if (titleLabel != null) titleLabel.text = data.Title ?? string.Empty;
            if (subtitleLabel != null)
            {
                subtitleLabel.gameObject.SetActive(!string.IsNullOrEmpty(data.Subtitle));
                subtitleLabel.text = data.Subtitle ?? string.Empty;
            }
            if (valueLabel != null)
            {
                valueLabel.gameObject.SetActive(!string.IsNullOrEmpty(data.Value));
                valueLabel.text = data.Value ?? string.Empty;
            }
            if (icon != null)
            {
                icon.gameObject.SetActive(data.Icon != null);
                if (data.Icon != null) icon.sprite = data.Icon;
            }
            if (iconCircle != null)
            {
                iconCircle.gameObject.SetActive(data.Icon != null);
                iconCircle.color = palette.Get(data.IconRole);
            }
            if (pill != null)
            {
                pill.gameObject.SetActive(!string.IsNullOrEmpty(data.Pill));
                pill.color = palette.Get(data.PillRole);
            }
            if (pillLabel != null) pillLabel.text = data.Pill ?? string.Empty;
            if (stars != null)
            {
                stars.gameObject.SetActive(data.Stars >= 0);
                if (data.Stars >= 0) stars.Set(data.Stars);
            }
            if (bar != null)
            {
                bar.gameObject.SetActive(data.Progress >= 0f);
                if (data.Progress >= 0f) bar.SetProgress(data.Progress);
            }
            if (chevron != null) chevron.SetActive(data.Chevron);
        }
    }
}
