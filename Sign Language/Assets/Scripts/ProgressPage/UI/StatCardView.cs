using System.Collections;
using System.Globalization;
using TMPro;
using UnityEngine;

namespace SawtakBeidak.ProgressPage
{
    public class StatCardView : MonoBehaviour
    {
        [SerializeField] private TMP_Text valueLabel;
        [SerializeField] private TMP_Text captionLabel;
        [SerializeField] private float countDuration = 0.6f;

        private Coroutine counting;

        public void SetCaption(string caption)
        {
            if (captionLabel != null) captionLabel.text = caption;
        }

        public void SetText(string text)
        {
            if (counting != null) StopCoroutine(counting);
            if (valueLabel != null) valueLabel.text = text;
        }

        public void SetNumber(long value)
        {
            if (counting != null) StopCoroutine(counting);
            if (!isActiveAndEnabled || value <= 0) { SetText(Format(value)); return; }
            counting = StartCoroutine(CountUp(value));
        }

        private IEnumerator CountUp(long target)
        {
            for (float t = 0; t < countDuration; t += Time.unscaledDeltaTime)
            {
                float eased = 1f - Mathf.Pow(1f - t / countDuration, 3f);
                valueLabel.text = Format((long)Mathf.Round(target * eased));
                yield return null;
            }
            valueLabel.text = Format(target);
        }

        public static string Format(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
    }
}
