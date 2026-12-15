using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class GameTimerView : MonoBehaviour, IThemeIgnore
    {
        [SerializeField] private TMP_Text label;
        [SerializeField, Tooltip("Optional: an Image set to Filled; it empties as time runs out.")] private Image fill;
        [SerializeField] private Graphic[] tinted;
        [SerializeField] private Color normalColor = new Color32(0xFF, 0xC9, 0x4A, 0xFF);
        [SerializeField] private Color warnColor = new Color32(0xFF, 0x7A, 0x8A, 0xFF);
        [SerializeField, Tooltip("Text while the camera or recognizer is getting ready.")] private string waitingText = "…";
        [SerializeField, Tooltip("Scale pulse in the warning seconds (0 = none).")] private float warnPulse = 0.06f;

        private float warnBelow = 5f;

        public void Show(float remaining, float total, float warnBelowSeconds)
        {
            warnBelow = warnBelowSeconds;
            gameObject.SetActive(true);
            int seconds = Mathf.CeilToInt(Mathf.Max(0f, remaining));
            if (label != null) label.text = Localization.Loc.T("{0} s", seconds);
            if (fill != null) fill.fillAmount = total > 0f ? Mathf.Clamp01(remaining / total) : 0f;
            bool warn = remaining <= warnBelow && remaining > 0f;
            var color = warn ? warnColor : normalColor;
            if (fill != null) fill.color = color;
            if (tinted != null) foreach (var g in tinted) if (g != null) g.color = color;
            float pulse = warn && warnPulse > 0f ? 1f + warnPulse * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f)) : 1f;
            transform.localScale = new Vector3(pulse, pulse, 1f);
        }

        public void ShowWaiting()
        {
            gameObject.SetActive(true);
            if (label != null) label.text = Localization.Loc.T(waitingText);
            if (fill != null) { fill.fillAmount = 1f; fill.color = normalColor; }
            transform.localScale = Vector3.one;
        }

        public void Hide()
        {
            transform.localScale = Vector3.one;
            gameObject.SetActive(false);
        }
    }
}
