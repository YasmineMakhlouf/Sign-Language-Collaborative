using SawtakBeidak.Games;
using TMPro;
using UnityEngine;

namespace SawtakBeidak.SignUniverse
{
    public class UniverseNameLabel : MonoBehaviour
    {
        [SerializeField] private TMP_Text text;
        [SerializeField] private SpriteRenderer marker;
        [SerializeField] private Color textColor = new Color(0.93f, 0.9f, 1f, 1f);
        [SerializeField] private Color highlightColor = new Color(0.55f, 1f, 1f, 1f);
        [SerializeField] private Color myColor = new Color(1f, 0.92f, 0.55f, 1f);
        [SerializeField] private Color markerColor = new Color(0.6f, 0.45f, 1f, 1f);
        [SerializeField, Tooltip("Names added by an administrator (not a user's own name).")] private Color curatedColor = new Color(0.72f, 0.95f, 0.88f, 1f);

        public int Slot { get; private set; } = -1;
        public int Generation { get; private set; }
        public float Appear { get; set; }
        public bool Releasing { get; set; }

        private float lastAlpha = -1f;
        private bool highlighted, isMine, isCurated;

        public void Assign(int slot, int generation, string shapedName, bool mine, bool curated = false)
        {
            isCurated = curated;
            Slot = slot;
            Generation = generation;
            Releasing = false;
            Appear = 0f;
            isMine = mine;
            if (text != null)
            {
                ArabicText.UseShapedArabicFeatures(text);
                text.isRightToLeftText = true;
                text.text = shapedName ?? string.Empty;
            }
            highlighted = false;
            ApplyColors();
            lastAlpha = -1f;
            gameObject.SetActive(true);
        }

        public void Release()
        {
            Slot = -1;
            Releasing = false;
            gameObject.SetActive(false);
        }

        public void SetHighlighted(bool on)
        {
            if (highlighted == on) return;
            highlighted = on;
            ApplyColors();
            lastAlpha = -1f;
        }

        public void SetAlpha(float alpha)
        {
            if (Mathf.Abs(alpha - lastAlpha) < 0.02f) return;
            lastAlpha = alpha;
            if (text != null) text.alpha = alpha;
            if (marker != null)
            {
                var c = marker.color;
                c.a = alpha;
                marker.color = c;
            }
        }

        private void ApplyColors()
        {
            if (text != null) text.color = highlighted ? highlightColor : isMine ? myColor : isCurated ? curatedColor : textColor;
            if (marker != null) marker.color = highlighted || isMine ? (isMine ? myColor : highlightColor) : markerColor;
        }
    }
}
