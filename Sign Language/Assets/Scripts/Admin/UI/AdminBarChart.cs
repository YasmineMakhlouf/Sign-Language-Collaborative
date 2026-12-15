using System;
using System.Collections.Generic;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AdminBarChart : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text totalLabel;
        [SerializeField] private RectTransform barsRoot;
        [SerializeField] private RectTransform barTemplate;
        [SerializeField] private TMP_Text maxLabel;
        [SerializeField] private TMP_Text startLabel;
        [SerializeField] private TMP_Text endLabel;
        [SerializeField] private TMP_Text emptyLabel;
        [SerializeField] private float minBarHeight = 4f;

        private readonly List<RectTransform> bars = new List<RectTransform>();

        public void SetSeries(string title, SeriesPoint[] points, string unit)
        {
            if (titleLabel != null && title != null) titleLabel.text = title;
            points = points ?? Array.Empty<SeriesPoint>();
            int total = 0, max = 0;
            foreach (var p in points) { total += p.value; max = Mathf.Max(max, p.value); }
            totalLabel.text = total + " " + unit;
            maxLabel.text = "max " + max + "/day";
            startLabel.text = points.Length > 0 ? ShortDay(points[0].day) : string.Empty;
            endLabel.text = points.Length > 0 ? ShortDay(points[points.Length - 1].day) : string.Empty;
            emptyLabel.gameObject.SetActive(total == 0);

            barTemplate.gameObject.SetActive(false);
            while (bars.Count < points.Length)
            {
                var bar = Instantiate(barTemplate, barsRoot);
                bar.name = "Bar";
                bars.Add(bar);
            }
            float height = barsRoot.rect.height;
            for (int i = 0; i < bars.Count; i++)
            {
                bool used = i < points.Length;
                bars[i].gameObject.SetActive(used);
                if (!used) continue;
                var element = bars[i].GetComponent<LayoutElement>();
                float h = max == 0 ? minBarHeight : Mathf.Max(minBarHeight, height * points[i].value / max);
                if (element != null) element.preferredHeight = h;
                bars[i].sizeDelta = new Vector2(bars[i].sizeDelta.x, h);
            }
        }

        private static string ShortDay(string day) =>
            DateTime.TryParse(day, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)
                ? d.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture) : day;
    }
}
