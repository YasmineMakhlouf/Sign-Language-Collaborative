using System.Collections;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class FeedbackView : MonoBehaviour, IThemeable
    {
        [SerializeField] private Image background;
        [SerializeField] private TMP_Text label;
        [SerializeField] private CanvasGroup group;

        private Color success = new Color32(0x2E, 0x9B, 0x6A, 0xFF);
        private Color error = new Color32(0xD9, 0x48, 0x5F, 0xFF);
        private Color onAccent = Color.white;
        private bool lastWasCorrect;
        private Coroutine pop;

        public void ShowCorrect(string message) => Show(message, true);
        public void ShowWrong(string message) => Show(message, false);

        public void ShowMixed(string message, bool correct)
        {
            lastWasCorrect = correct;
            SawtakBeidak.Core.SoundManager.Play(correct ? SawtakBeidak.Core.Sfx.Correct : SawtakBeidak.Core.Sfx.Incorrect);
            gameObject.SetActive(true);
            if (label != null)
            {
                label.isRightToLeftText = false;
                ArabicText.UseShapedArabicFeatures(label);
                label.text = Learning.InlineArabic.Fix(message, ArabicShaper.Shape);
            }
            Paint();
            if (pop != null) StopCoroutine(pop);
            pop = StartCoroutine(Pop());
        }

        public void Hide()
        {
            SawtakBeidak.Core.SoundManager.Stop(SawtakBeidak.Core.Sfx.Correct);
            if (pop != null) StopCoroutine(pop);
            gameObject.SetActive(false);
        }

        public void ApplyTheme(ThemePalette palette)
        {
            success = palette.Get(ThemeRole.Success);
            error = palette.Get(ThemeRole.Error);
            onAccent = palette.Get(ThemeRole.OnAccent);
            Paint();
        }

        private void Show(string message, bool correct)
        {
            lastWasCorrect = correct;
            SawtakBeidak.Core.SoundManager.Play(correct ? SawtakBeidak.Core.Sfx.Correct : SawtakBeidak.Core.Sfx.Incorrect);
            gameObject.SetActive(true);
            ArabicText.ApplyAuto(label, message);
            Paint();
            if (pop != null) StopCoroutine(pop);
            pop = StartCoroutine(Pop());
        }

        private void Paint()
        {
            if (background != null) background.color = lastWasCorrect ? success : error;
            if (label != null) label.color = onAccent;
        }

        private IEnumerator Pop()
        {
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime * 6f)
            {
                float scale = 0.85f + 0.15f * Mathf.Sin(t * Mathf.PI * 0.5f) + 0.05f * Mathf.Sin(t * Mathf.PI);
                transform.localScale = new Vector3(scale, scale, 1f);
                if (group != null) group.alpha = t;
                yield return null;
            }
            transform.localScale = Vector3.one;
            if (group != null) group.alpha = 1f;
        }
    }
}
