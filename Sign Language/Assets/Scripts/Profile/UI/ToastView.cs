using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.Profile.UI
{
    public class ToastView : MonoBehaviour, Theming.IThemeIgnore
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private Image background;
        [SerializeField] private TMP_Text label;
        [SerializeField] private float visibleSeconds = 2.6f;
        [SerializeField] private Color successColor = new Color32(0x2E, 0x6B, 0x4F, 0xF2);
        [SerializeField] private Color errorColor = new Color32(0x8A, 0x2E, 0x45, 0xF2);
        [SerializeField] private Color infoColor = new Color32(0x4A, 0x34, 0x80, 0xF2);

        public enum Kind { Info, Success, Error }

        private Coroutine routine;

        private void Awake() => SetVisible(0f);

        private void SetVisible(float alpha)
        {
            if (group == null) return;
            group.alpha = alpha;
            group.blocksRaycasts = false;
            group.interactable = false;
        }

        public void Show(string message, Kind kind = Kind.Info)
        {
            if (!isActiveAndEnabled) return;
            if (label != null) LocalizedText.Set(label, message);
            if (background != null)
                background.color = kind == Kind.Success ? successColor : kind == Kind.Error ? errorColor : infoColor;
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime * 6f) { SetVisible(t); yield return null; }
            SetVisible(1f);
            yield return new WaitForSecondsRealtime(visibleSeconds);
            for (float t = 1f; t > 0f; t -= Time.unscaledDeltaTime * 4f) { SetVisible(t); yield return null; }
            SetVisible(0f);
        }
    }
}
