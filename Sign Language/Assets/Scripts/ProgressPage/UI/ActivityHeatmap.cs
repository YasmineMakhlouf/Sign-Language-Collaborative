using System;
using System.Collections.Generic;
using System.Globalization;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.ProgressPage
{
    public class ActivityHeatmap : MonoBehaviour, IThemeable
    {
        public const int Days = 28;

        [SerializeField] private Image[] cells = new Image[Days];
        [SerializeField] private Button[] cellButtons = new Button[Days];
        [SerializeField] private TMP_Text[] weekdayLabels = new TMP_Text[7];
        [SerializeField] private GameObject todayMarker;
        [SerializeField] private TMP_Text selectedLabel;
        [SerializeField] private TMP_Text summaryLabel;

        private Color empty = new Color32(0x4A, 0x3A, 0x6E, 0xFF);
        private Color low = new Color32(0xB4, 0x8C, 0xFF, 0x70);
        private Color high = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        private Color selectedText = Color.white;

        private Dictionary<DateTime, long> daily = new Dictionary<DateTime, long>();
        private DateTime today = DateTime.Today;
        private long max;
        private bool hasData;

        private DateTime Start => today.AddDays(-(Days - 1));

        private void Awake()
        {
            for (int i = 0; i < cellButtons.Length; i++)
            {
                int index = i;
                if (cellButtons[i] != null) cellButtons[i].onClick.AddListener(() => Select(index));
            }
        }

        public void SetData(Dictionary<DateTime, long> dailyXp, DateTime todayDate)
        {
            daily = dailyXp ?? new Dictionary<DateTime, long>();
            today = todayDate.Date;
            hasData = true;

            max = 0;
            int activeDays = 0;
            for (int i = 0; i < Days; i++)
            {
                long xp = XpOn(Start.AddDays(i));
                if (xp > 0) activeDays++;
                if (xp > max) max = xp;
            }
            for (int c = 0; c < weekdayLabels.Length; c++)
                if (weekdayLabels[c] != null) weekdayLabels[c].text = Localization.Loc.WeekdayInitial(Start.AddDays(c));

            if (summaryLabel != null)
                summaryLabel.text = activeDays == 0
                    ? "No learning activity in the last 4 weeks yet. Finish a lesson to light up your first day!"
                    : $"Active on {activeDays} of the last {Days} days";

            Paint();
            Select(Days - 1);
        }

        public void SetUnavailable(string message)
        {
            hasData = false;
            if (summaryLabel != null) summaryLabel.text = message;
            if (selectedLabel != null) selectedLabel.text = string.Empty;
            Paint();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            empty = palette.Get(ThemeRole.Track);
            var soft = palette.Get(ThemeRole.AccentSoft);
            low = new Color(soft.r, soft.g, soft.b, 0.45f);
            high = palette.Get(ThemeRole.Completed);
            selectedText = palette.Get(ThemeRole.TextPrimary);
            Paint();
        }

        private Color ColorFor(long xp)
        {
            if (!hasData || xp <= 0 || max <= 0) return empty;
            int level = Mathf.Clamp(Mathf.CeilToInt(xp / (float)max * 4f), 1, 4);
            return Color.Lerp(low, high, (level - 1) / 3f);
        }

        private void Paint()
        {
            for (int i = 0; i < cells.Length; i++)
                if (cells[i] != null) cells[i].color = ColorFor(hasData ? XpOn(Start.AddDays(i)) : 0);
        }

        private void Select(int index)
        {
            if (!hasData || selectedLabel == null) return;
            var day = Start.AddDays(index);
            long xp = XpOn(day);
            string name = day == today ? Localization.Loc.T("Today")
                : Localization.Loc.IsArabic ? Localization.Loc.Weekday(day) + "، " + Localization.Loc.ShortDate(day)
                : day.ToString("ddd, MMM d", CultureInfo.InvariantCulture);
            selectedLabel.text = xp == 0 ? Localization.Loc.T("{0}: no XP earned", name) : Localization.Loc.T("{0}: {1} XP", name, StatCardView.Format(xp));
            selectedLabel.color = selectedText;
            if (todayMarker != null && cells[index] != null)
            {
                todayMarker.transform.SetParent(cells[index].transform, false);
                todayMarker.SetActive(true);
            }
        }

        private long XpOn(DateTime day) => daily.TryGetValue(day.Date, out var xp) ? xp : 0;
    }
}
