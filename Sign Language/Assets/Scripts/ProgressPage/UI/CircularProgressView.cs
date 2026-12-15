using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.ProgressPage
{
    public class CircularProgressView : MonoBehaviour
    {
        [SerializeField] private Image fill;
        [SerializeField] private TMP_Text percentLabel;
        [SerializeField] private float animationSpeed = 1.5f;

        private float target;

        public void SetProgress(float fraction)
        {
            target = Mathf.Clamp01(fraction);
            if (percentLabel != null) percentLabel.text = Mathf.RoundToInt(target * 100f) + "%";
        }

        public void SetEmpty(string text = "–")
        {
            target = 0f;
            if (percentLabel != null) percentLabel.text = text;
        }

        private void Update()
        {
            if (fill == null || Mathf.Approximately(fill.fillAmount, target)) return;
            fill.fillAmount = Mathf.MoveTowards(fill.fillAmount, target, Time.unscaledDeltaTime * animationSpeed);
        }
    }
}
