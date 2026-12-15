using System;
using System.Collections.Generic;
using System.Globalization;
using SawtakBeidak.Localization;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.ProgressPage
{
    public class WeeklyActivityChart : MonoBehaviour, IThemeable
    {
        [Header("Bars (index 0 = oldest day)")]
        [SerializeField] private RectTransform[] barFills = new RectTransform[7];
        [SerializeField] private Image[] barImages = new Image[7];
        [SerializeField] private TMP_Text[] dayLabels = new TMP_Text[7];
        [SerializeField] private Button[] barButtons = new Button[7];

        [Header("Labels and navigation")]
        [SerializeField] private TMP_Text rangeLabel;
        [SerializeField] private TMP_Text totalLabel;
        [SerializeField] private TMP_Text selectedLabel;
        [SerializeField] private Button previousButton;
        [SerializeField] private Button nextButton;
        [SerializeField, Tooltip("Arrow icons mirrored in Arabic (right-to-left). Empty = the Icon inside the Previous and Next buttons.")]
        private RectTransform[] flipInRightToLeft;
        [SerializeField] private float animationSpeed = 6f;

        [Header("Texts (English; translated in Arabic). Each bar = XP earned that local day.")]
        [SerializeField] private string recentRangeFormat = "Last 7 days · {0}";
        [SerializeField] private string olderRangeFormat = "{0}";
        [SerializeField] private string totalFormat = "{0} XP in these 7 days";
        [SerializeField] private string dayFormat = "{0}: {1} XP";
        [SerializeField] private string emptyDayFormat = "{0}: no XP earned";
        [SerializeField] private string beforeHistoryFormat = "{0}: before your first XP";
        [SerializeField] private string unavailableText = "XP history unavailable";
        [SerializeField, Tooltip("Second line of the date range on the oldest page (why Previous is off). Empty = hidden.")]
        private string historyStartFormat = "Your XP history starts on {0}";
        [SerializeField, Range(0.3f, 1f)] private float historyStartSize = 0.7f;

#if UNITY_EDITOR
        [Header("Editor only")]
        [SerializeField, Min(0), Tooltip("Play mode in the Unity Editor only: adds this many weeks of sample XP before your real history " +
                                         "so Previous / Next can be tried. Never saved and ignored in phone builds.")]
        private int previewSampleWeeks;
#endif
        [SerializeField] private string todayText = "Today";

        private static readonly string[] DayNames = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };
        private static readonly string[] MonthNames = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };
        private bool hasData;

        private Color barColor = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        private Color todayColor = new Color32(0xB4, 0x8C, 0xFF, 0xFF);
        private Color selectedColor = new Color32(0xA9, 0x7D, 0xFF, 0xFF);
        private Color labelColor = new Color32(0xD7, 0xCC, 0xF0, 0xFF);
        private Color todayLabelColor = new Color32(0xC9, 0xB2, 0xFF, 0xFF);

        private Dictionary<DateTime, long> daily = new Dictionary<DateTime, long>();
        private DateTime today = DateTime.Today;
        private DateTime? firstActivity;
        private int weekOffset;
        private int selectedIndex = 6;
        private readonly float[] targetHeights = new float[7];
        private readonly float[] currentHeights = new float[7];

        private void Awake()
        {
            for (int i = 0; i < barButtons.Length; i++)
            {
                int index = i;
                if (barButtons[i] != null) barButtons[i].onClick.AddListener(() => Select(index));
            }
            if (previousButton != null) previousButton.onClick.AddListener(() => ChangeWeek(+1));
            if (nextButton != null) nextButton.onClick.AddListener(() => ChangeWeek(-1));
            if (flipInRightToLeft == null || flipInRightToLeft.Length == 0)
                flipInRightToLeft = new[] { ArrowOf(previousButton), ArrowOf(nextButton) };
            Loc.Changed += OnLanguageChanged;
        }

        private static RectTransform ArrowOf(Button button) => button != null ? button.transform.Find("Icon") as RectTransform : null;

        private void FlipArrows()
        {
            if (flipInRightToLeft == null) return;
            foreach (var arrow in flipInRightToLeft)
            {
                if (arrow == null) continue;
                var scale = arrow.localScale;
                arrow.localScale = new Vector3(Loc.IsRtl ? -Mathf.Abs(scale.x) : Mathf.Abs(scale.x), scale.y, scale.z);
            }
        }

        private int OldestWeekOffset => XpHistoryPages.OldestPage(today, firstActivity);

        private void OnDestroy() => Loc.Changed -= OnLanguageChanged;

        private void OnLanguageChanged()
        {
            if (hasData) Render();
        }

        private static string DayName(DateTime day) => Loc.T(DayNames[(int)day.DayOfWeek]);

        private static string Date(DateTime day) => Loc.IsArabic
            ? day.Day.ToString(CultureInfo.InvariantCulture) + " " + Loc.T(MonthNames[day.Month - 1])
            : Loc.T(MonthNames[day.Month - 1]) + " " + day.Day.ToString(CultureInfo.InvariantCulture);

        public void SetData(Dictionary<DateTime, long> dailyXp, DateTime todayDate, DateTime? firstActivityDate)
        {
            daily = dailyXp ?? new Dictionary<DateTime, long>();
            today = todayDate.Date;
            firstActivity = firstActivityDate;
#if UNITY_EDITOR
            AddPreviewSamples();
#endif
            weekOffset = 0;
            selectedIndex = 6;
            hasData = true;
            Render();
        }

        public void SetUnavailable(string message)
        {
            hasData = false;
            for (int i = 0; i < 7; i++) targetHeights[i] = 0f;
            if (rangeLabel != null) rangeLabel.text = Loc.T(unavailableText);
            if (totalLabel != null) totalLabel.text = "–";
            if (selectedLabel != null) selectedLabel.text = message;
            if (previousButton != null) previousButton.interactable = false;
            if (nextButton != null) nextButton.interactable = false;
        }

        public void ApplyTheme(ThemePalette palette)
        {
            barColor = palette.Get(ThemeRole.Completed);
            todayColor = palette.Get(ThemeRole.AccentSoft);
            selectedColor = palette.Get(ThemeRole.Current);
            labelColor = palette.Get(ThemeRole.TextSecondary);
            todayLabelColor = palette.Get(ThemeRole.Accent);
            PaintBars();
        }

        private DateTime DayAt(int index) => XpHistoryPages.DayAt(today, weekOffset, index);

        private void ChangeWeek(int delta)
        {
            weekOffset = XpHistoryPages.Clamp(weekOffset + delta, today, firstActivity);
            selectedIndex = 6;
            Render();
        }

        private void Select(int index)
        {
            selectedIndex = index;
            PaintBars();
            UpdateSelectedLabel();
        }

        private void Render()
        {
            long max = 1, total = 0;
            for (int i = 0; i < 7; i++)
            {
                long xp = XpOn(DayAt(i));
                total += xp;
                if (xp > max) max = xp;
            }
            for (int i = 0; i < 7; i++)
            {
                long xp = XpOn(DayAt(i));
                targetHeights[i] = xp > 0 ? Mathf.Clamp01(xp / (float)max) : 0f;
                if (dayLabels[i] != null) dayLabels[i].text = DayName(DayAt(i));
            }

            var first = DayAt(0);
            var last = DayAt(6);
            string range = Date(first) + " – " + Date(last);
            string rangeText = Loc.T(weekOffset == 0 ? recentRangeFormat : olderRangeFormat, range);
            if (weekOffset >= OldestWeekOffset && firstActivity.HasValue && !string.IsNullOrEmpty(historyStartFormat))
                rangeText += "\n<size=" + Mathf.RoundToInt(historyStartSize * 100f) + "%>" + Loc.T(historyStartFormat, Date(firstActivity.Value)) + "</size>";
            if (rangeLabel != null) rangeLabel.text = rangeText;
            if (totalLabel != null) totalLabel.text = Loc.T(totalFormat, StatCardView.Format(total));

            if (nextButton != null) nextButton.interactable = weekOffset > 0;
            if (previousButton != null) previousButton.interactable = weekOffset < OldestWeekOffset;
            FlipArrows();

            PaintBars();
            UpdateSelectedLabel();
        }

        private void PaintBars()
        {
            for (int i = 0; i < 7; i++)
            {
                bool isToday = DayAt(i) == today;
                if (barImages[i] != null)
                    barImages[i].color = i == selectedIndex ? selectedColor : isToday ? todayColor : barColor;
                if (dayLabels[i] != null)
                {
                    dayLabels[i].color = isToday ? todayLabelColor : labelColor;
                    dayLabels[i].fontStyle = isToday || i == selectedIndex ? FontStyles.Bold : FontStyles.Normal;
                }
            }
        }

        private void UpdateSelectedLabel()
        {
            if (selectedLabel == null) return;
            var day = DayAt(selectedIndex);
            long xp = XpOn(day);
            string name = day == today ? Loc.T(todayText) : DayName(day) + "، " + Date(day);
            if (!Loc.IsArabic && day != today) name = DayName(day) + ", " + Date(day);
            bool beforeHistory = XpHistoryPages.BeforeHistory(day, firstActivity);
            selectedLabel.text = xp > 0 ? Loc.T(dayFormat, name, StatCardView.Format(xp))
                               : Loc.T(beforeHistory ? beforeHistoryFormat : emptyDayFormat, name);
        }

        private long XpOn(DateTime day) => XpHistoryPages.XpOn(daily, day);

#if UNITY_EDITOR
        private void AddPreviewSamples()
        {
            if (previewSampleWeeks <= 0 || !Application.isPlaying) return;
            var start = (firstActivity ?? today).Date;
            var copy = new Dictionary<DateTime, long>(daily);
            var random = new System.Random(previewSampleWeeks);
            for (int d = 1; d <= previewSampleWeeks * 7; d++)
                if (random.Next(3) > 0) copy[start.AddDays(-d)] = 10 * random.Next(1, 7);
            daily = copy;
            firstActivity = start.AddDays(-previewSampleWeeks * 7);
            Debug.Log($"[Progress] Showing {previewSampleWeeks} weeks of SAMPLE XP before {start:yyyy-MM-dd} (Editor preview, not real data).");
        }
#endif

        private void Update()
        {
            for (int i = 0; i < 7; i++)
            {
                if (barFills[i] == null) continue;
                if (Mathf.Approximately(currentHeights[i], targetHeights[i])) continue;
                currentHeights[i] = Mathf.MoveTowards(currentHeights[i], targetHeights[i], Time.unscaledDeltaTime * animationSpeed * 0.5f);
                barFills[i].anchorMin = new Vector2(0f, 0f);
                barFills[i].anchorMax = new Vector2(1f, currentHeights[i]);
                barFills[i].offsetMin = barFills[i].offsetMax = Vector2.zero;
                barFills[i].gameObject.SetActive(currentHeights[i] > 0.001f);
            }
        }
    }
}
