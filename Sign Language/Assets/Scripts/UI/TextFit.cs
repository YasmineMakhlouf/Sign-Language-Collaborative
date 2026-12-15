using TMPro;
using UnityEngine;

namespace SawtakBeidak.UI
{
    public static class TextFit
    {
        public static void Wrap(TMP_Text label, float minSize = 24f)
        {
            if (label == null) return;
            label.textWrappingMode = TextWrappingModes.Normal;
            label.overflowMode = TextOverflowModes.Overflow;
            if (!label.enableAutoSizing)
            {
                label.fontSizeMax = label.fontSize;
                label.enableAutoSizing = true;
            }
            label.fontSizeMin = Mathf.Min(Mathf.Max(label.fontSizeMin, minSize), label.fontSizeMax);
        }
    }
}
