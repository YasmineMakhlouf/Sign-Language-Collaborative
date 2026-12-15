using System.Collections;
using SawtakBeidak.Theming;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.UI
{
    public class StarRatingView : MonoBehaviour, IThemeable
    {
        [SerializeField] private Image[] stars = new Image[3];
        [SerializeField] private Color earnedColor = new Color32(0xFF, 0xC9, 0x4A, 0xFF);
        [SerializeField] private Color emptyColor = new Color32(0x7C, 0x6F, 0x99, 0xFF);
        [SerializeField, Range(0f, 1f)] private float emptyAlpha = 0.55f;
        [SerializeField] private bool animate = true;

        private int earned;

        public void Set(int count)
        {
            earned = Mathf.Clamp(count, 0, stars != null ? stars.Length : 0);
            Apply();
            if (animate && isActiveAndEnabled)
            {
                StopAllCoroutines();
                StartCoroutine(Pop());
            }
        }

        public void ApplyTheme(ThemePalette palette)
        {
            emptyColor = palette.Get(ThemeRole.StarOff);
            Apply();
        }

        private void Apply()
        {
            if (stars == null) return;
            for (int i = 0; i < stars.Length; i++)
            {
                if (stars[i] == null) continue;
                var color = i < earned ? earnedColor : emptyColor;
                if (i >= earned) color.a *= emptyAlpha;
                stars[i].color = color;
                stars[i].rectTransform.localScale = Vector3.one;
            }
        }

        private IEnumerator Pop()
        {
            for (int i = 0; i < earned && i < stars.Length; i++)
            {
                var star = stars[i];
                if (star == null) continue;
                float t = 0f;
                while (t < 1f)
                {
                    t += Time.unscaledDeltaTime / 0.22f;
                    float s = 1f + Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * 0.25f;
                    star.rectTransform.localScale = new Vector3(s, s, 1f);
                    yield return null;
                }
                star.rectTransform.localScale = Vector3.one;
            }
        }
    }
}
