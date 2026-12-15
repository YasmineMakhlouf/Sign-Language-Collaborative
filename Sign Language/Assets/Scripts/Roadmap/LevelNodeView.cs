using System;
using System.Collections;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Roadmap
{
    public enum LevelNodeState
    {
        Locked,
        Current,
        Completed,
    }

    [DisallowMultipleComponent]
    public class LevelNodeView : MonoBehaviour, Theming.IThemeable
    {
        [Header("Placeholder progress data")]
        [SerializeField] private int unitNumber = 1;
        [SerializeField] private int levelNumber = 1;
        [SerializeField] private LevelNodeState state = LevelNodeState.Locked;
        [SerializeField, Range(0, 3)] private int stars;
        [SerializeField, Tooltip("A final quiz (hearts and a score) rather than a learning level: shows the trophy badge.")]
        private bool isQuiz;

        [Header("Parts")]
        [SerializeField, Tooltip("Small trophy badge marking a final quiz (optional).")]
        private GameObject quizBadge;
        [SerializeField] private Button button;
        [SerializeField] private Image face;
        [SerializeField] private Image shadow;
        [SerializeField] private Image glow;
        [SerializeField] private TMP_Text numberLabel;
        [SerializeField] private GameObject playIcon;
        [SerializeField] private GameObject lockIcon;
        [SerializeField] private GameObject starsGroup;
        [SerializeField] private Image[] starImages = new Image[3];

        [Header("Colors")]
        [SerializeField] private Color completedFace = RoadmapTheme.CompletedFace;
        [SerializeField] private Color completedShadow = RoadmapTheme.CompletedShadow;
        [SerializeField] private Color currentFace = RoadmapTheme.CurrentFace;
        [SerializeField] private Color currentShadow = RoadmapTheme.CurrentShadow;
        [SerializeField] private Color lockedFace = RoadmapTheme.LockedFace;
        [SerializeField] private Color lockedShadow = RoadmapTheme.LockedShadow;
        [SerializeField] private Color starOn = RoadmapTheme.StarOn;
        [SerializeField] private Color starOff = RoadmapTheme.StarOff;

        [Header("Current-level glow pulse")]
        [SerializeField] private float pulseSpeed = 2.2f;
        [SerializeField] private float pulseScale = 0.08f;

        public event Action<LevelNodeView> Clicked;

        private bool lockedLook;
        public bool Animating { get; private set; }

        public int UnitNumber => unitNumber;
        public int LevelNumber => levelNumber;
        public LevelNodeState State => state;
        public int Stars => stars;
        public bool IsQuiz => isQuiz;

        public void SetQuiz(bool quiz)
        {
            isQuiz = quiz;
            Apply();
        }

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
            Apply();
        }

        public void SetData(int unit, int level, LevelNodeState newState, int earnedStars)
        {
            unitNumber = unit;
            levelNumber = level;
            state = newState;
            stars = Mathf.Clamp(earnedStars, 0, 3);
            Apply();
        }

        public void Apply()
        {
            var shown = lockedLook ? LevelNodeState.Locked : state;
            bool completed = shown == LevelNodeState.Completed;
            bool current = shown == LevelNodeState.Current;
            bool locked = shown == LevelNodeState.Locked;

            if (face != null) face.color = completed ? completedFace : current ? currentFace : lockedFace;
            if (shadow != null) shadow.color = completed ? completedShadow : current ? currentShadow : lockedShadow;
            if (glow != null) glow.gameObject.SetActive(current);

            if (numberLabel != null)
            {
                numberLabel.text = levelNumber.ToString();
                numberLabel.gameObject.SetActive(completed);
            }
            if (playIcon != null) playIcon.SetActive(current);
            if (quizBadge != null) quizBadge.SetActive(isQuiz);
            if (lockIcon != null) lockIcon.SetActive(locked);

            if (starsGroup != null) starsGroup.SetActive(completed && isQuiz);
            if (starImages != null)
                for (int i = 0; i < starImages.Length; i++)
                    if (starImages[i] != null) starImages[i].color = i < stars ? starOn : starOff;
        }

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            completedFace = palette.Get(Theming.ThemeRole.Completed);
            completedShadow = palette.Get(Theming.ThemeRole.CompletedShadow);
            currentFace = palette.Get(Theming.ThemeRole.Current);
            currentShadow = palette.Get(Theming.ThemeRole.CurrentShadow);
            lockedFace = palette.Get(Theming.ThemeRole.Locked);
            lockedShadow = palette.Get(Theming.ThemeRole.LockedShadow);
            starOff = palette.Get(Theming.ThemeRole.StarOff);
            Apply();
        }

        public IEnumerator PlayUnlock()
        {
            Animating = true;
            lockedLook = true;
            Apply();
            var root = (RectTransform)transform;
            Vector3 baseScale = root.localScale;
            SoundManager.Play(Sfx.LevelUnlock);

            Color glowColor = glow != null ? glow.color : Color.white;
            if (glow != null)
            {
                glow.gameObject.SetActive(true);
                yield return UIMotion.Tween(0.35f, t =>
                {
                    float k = Ease.OutCubic(t);
                    glow.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.25f, k);
                    glow.color = new Color(glowColor.r, glowColor.g, glowColor.b, glowColor.a * k);
                });
            }

            if (lockIcon != null)
            {
                var lockRect = (RectTransform)lockIcon.transform;
                Vector3 lockScale = lockRect.localScale;
                yield return UIMotion.Tween(0.28f, t =>
                {
                    float grow = t < 0.35f ? Mathf.Lerp(1f, 1.25f, t / 0.35f) : Mathf.Lerp(1.25f, 0f, (t - 0.35f) / 0.65f);
                    lockRect.localScale = lockScale * grow;
                    lockRect.localRotation = Quaternion.Euler(0f, 0f, -35f * t);
                });
                lockRect.localScale = lockScale;
                lockRect.localRotation = Quaternion.identity;
            }

            lockedLook = false;
            Apply();
            Burst();
            yield return UIMotion.Tween(0.55f, t => root.localScale = baseScale * (t < 0.4f
                ? Mathf.Lerp(1f, 1.22f, Ease.OutCubic(t / 0.4f))
                : Mathf.LerpUnclamped(1.22f, 1f, Ease.OutBack((t - 0.4f) / 0.6f, 2f))));
            root.localScale = baseScale;
            if (glow != null) glow.color = glowColor;
            Animating = false;
        }

        private void Burst()
        {
            if (glow != null)
            {
                var ring = Instantiate(glow, glow.transform.parent, false);
                ring.name = "UnlockRing";
                ring.raycastTarget = false;
                ring.transform.SetSiblingIndex(glow.transform.GetSiblingIndex());
                StartCoroutine(FadeOut(ring, 0.6f, 1f, 2.2f, Vector2.zero));
            }
            var sparkle = starImages != null && starImages.Length > 0 ? starImages[0] : null;
            if (sparkle == null) return;
            var parent = (RectTransform)transform;
            Color tint = Color.Lerp(currentFace, Color.white, 0.55f);
            for (int i = 0; i < 6; i++)
            {
                var copy = Instantiate(sparkle, parent, false);
                copy.name = "UnlockSparkle";
                copy.raycastTarget = false;
                copy.gameObject.SetActive(true);
                copy.color = tint;
                copy.rectTransform.anchorMin = copy.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                copy.rectTransform.anchoredPosition = Vector2.zero;
                float angle = (i / 6f) * Mathf.PI * 2f + 0.3f;
                StartCoroutine(FadeOut(copy, 0.65f, 0.6f, 1.1f, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 150f));
            }
        }

        private static IEnumerator FadeOut(Image image, float duration, float fromScale, float toScale, Vector2 travel)
        {
            Color start = image.color;
            var rect = image.rectTransform;
            Vector2 origin = rect.anchoredPosition;
            yield return UIMotion.Tween(duration, t =>
            {
                if (image == null) return;
                float k = Ease.OutCubic(t);
                rect.localScale = Vector3.one * Mathf.Lerp(fromScale, toScale, k);
                rect.anchoredPosition = origin + travel * k;
                image.color = new Color(start.r, start.g, start.b, start.a * (1f - t));
            });
            if (image != null) Destroy(image.gameObject);
        }

        private void Update()
        {
            if (Animating || state != LevelNodeState.Current || glow == null) return;
            float pulse = 1f + Mathf.Sin(Time.unscaledTime * pulseSpeed) * pulseScale;
            glow.rectTransform.localScale = new Vector3(pulse, pulse, 1f);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            stars = Mathf.Clamp(stars, 0, 3);
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) Apply(); };
        }
#endif
    }
}
