using System;
using SawtakBeidak.Profile;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.ProgressPage
{
    public class UnitProgressCardView : MonoBehaviour, IThemeable
    {
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text countLabel;
        [SerializeField] private TMP_Text percentLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Image statusPill;
        [SerializeField] private Image icon;
        [SerializeField] private Image iconCircle;
        [SerializeField] private ProgressBarView bar;
        [SerializeField] private Button button;
        [SerializeField] private Sprite completedIcon;
        [SerializeField] private Sprite inProgressIcon;

        private Color completedColor = new Color32(0x7E, 0xE2, 0xA8, 0xFF);
        private Color activeColor = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        private Color idleColor = new Color32(0x4B, 0x43, 0x63, 0xFF);
        private Color onAccent = Color.white;
        private Color secondaryText = new Color32(0xD7, 0xCC, 0xF0, 0xFF);

        private UnitCompletion data;

        public event Action<UnitCompletion> Clicked;

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => { if (data != null) Clicked?.Invoke(data); });
        }

        public void Bind(UnitCompletion unit)
        {
            data = unit;
            if (titleLabel != null) titleLabel.text = string.IsNullOrWhiteSpace(unit.Unit.Title) ? "Unit" : unit.Unit.Title;
            if (countLabel != null)
                countLabel.text = unit.PublishedLessons == 0 ? "No lessons published yet"
                    : $"{unit.CompletedLessons} / {unit.PublishedLessons} lessons";
            if (percentLabel != null)
                percentLabel.text = unit.PublishedLessons == 0 ? "–" : Mathf.RoundToInt(unit.Fraction * 100f) + "%";
            if (bar != null) bar.SetProgress(unit.Fraction);
            Paint();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            completedColor = palette.Get(ThemeRole.Success);
            activeColor = palette.Get(ThemeRole.Completed);
            idleColor = palette.Get(ThemeRole.LockedShadow);
            onAccent = palette.Get(ThemeRole.OnAccent);
            secondaryText = palette.Get(ThemeRole.TextSecondary);
            Paint();
        }

        private void Paint()
        {
            if (data == null) return;
            bool done = data.IsCompleted;
            bool started = data.CompletedLessons > 0;
            Color stateColor = done ? completedColor : started ? activeColor : idleColor;

            if (statusLabel != null)
            {
                statusLabel.text = done ? "Completed" : started ? "In progress" : data.PublishedLessons == 0 ? "Coming soon" : "Not started";
                statusLabel.color = onAccent;
            }
            if (statusPill != null) statusPill.color = stateColor;
            if (iconCircle != null) iconCircle.color = stateColor;
            if (icon != null)
            {
                icon.sprite = done ? completedIcon : inProgressIcon;
                icon.color = onAccent;
            }
            if (countLabel != null) countLabel.color = secondaryText;
        }
    }
}
