using System;
using System.Collections;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Gamification
{
    [DefaultExecutionOrder(-100)]
    public class AchievementPopupView : MonoBehaviour, IBackHandler
    {
        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform card;
        [SerializeField] private RectTransform burst;
        [SerializeField] private Image iconCircle;
        [SerializeField] private Image icon;
        [SerializeField] private TMP_Text headerLabel;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text descriptionLabel;
        [SerializeField] private GameObject xpPill;
        [SerializeField] private TMP_Text xpLabel;
        [SerializeField] private Button closeButton;
        [SerializeField] private Button backdropButton;
        [SerializeField, Min(0.1f)] private float minimumShowSeconds = 0.6f;

        private Action onClosed;
        private float shownAt;
        private bool closing;

        private void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (backdropButton != null) backdropButton.onClick.AddListener(Close);
        }

        public void Show(string title, string description, string iconKey, int xp, Action closed) => Show(title, description, iconKey, xp, 0, closed);

        public void Show(string title, string description, string iconKey, int xp, int gems, Action closed)
        {
            onClosed = closed;
            if (titleLabel != null) titleLabel.text = title;
            if (descriptionLabel != null) descriptionLabel.text = description ?? string.Empty;
            if (xpPill != null) xpPill.SetActive(xp > 0 || gems > 0);
            if (xpLabel != null)
                xpLabel.text = gems > 0
                    ? Localization.Loc.T("+{0} Gems", gems) + (xp > 0 ? "  ·  " + Localization.Loc.T("+{0} XP", xp) : string.Empty)
                    : Localization.Loc.T("+{0} bonus XP", xp);
            var (sprite, color) = AchievementIconSet.For(iconKey, icon != null ? icon.sprite : null);
            if (icon != null)
            {
                if (sprite != null) icon.sprite = sprite;
                icon.color = color;
            }
            var rect = (RectTransform)transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            shownAt = Time.unscaledTime;
            SoundManager.Play(Sfx.Achievement);
            StartCoroutine(Enter());
        }

        private void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;
            SceneTransition.MarkBackHandled();
            Close();
        }

        public bool HandleBack()
        {
            Close();
            return true;
        }

        public void Close()
        {
            if (closing || Time.unscaledTime - shownAt < minimumShowSeconds) return;
            closing = true;
            StopAllCoroutines();
            StartCoroutine(Exit());
        }

        private IEnumerator Enter()
        {
            if (group != null) group.alpha = 0f;
            if (card != null) card.localScale = Vector3.one * 0.7f;
            yield return UIMotion.Tween(0.45f, t =>
            {
                if (group != null) group.alpha = Ease.OutCubic(t);
                if (card != null) card.localScale = Vector3.one * Mathf.LerpUnclamped(0.7f, 1f, Ease.OutBack(t, 1.6f));
            });
            if (burst == null) yield break;
            while (!closing)
            {
                burst.Rotate(0f, 0f, -18f * Time.unscaledDeltaTime);
                float pulse = 1f + 0.04f * Mathf.Sin((Time.unscaledTime - shownAt) * 3f);
                burst.localScale = Vector3.one * pulse;
                yield return null;
            }
        }

        private IEnumerator Exit()
        {
            float from = group != null ? group.alpha : 1f;
            yield return UIMotion.Tween(0.2f, t =>
            {
                if (group != null) group.alpha = from * (1f - t);
                if (card != null) card.localScale = Vector3.one * Mathf.Lerp(1f, 0.92f, t);
            });
            var callback = onClosed;
            onClosed = null;
            Destroy(gameObject);
            callback?.Invoke();
        }
    }
}
