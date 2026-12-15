using System;
using System.Collections;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    [RequireComponent(typeof(Button))]
    public class MemoryCardView : MonoBehaviour, IThemeable
    {
        [SerializeField] private GameObject back;
        [SerializeField] private GameObject front;
        [SerializeField] private Image frontBackground;
        [SerializeField] private Image picture;
        [SerializeField] private TMP_Text label;
        [SerializeField] private float flipDuration = 0.22f;

        private Color frontColor = new Color32(0x3A, 0x28, 0x60, 0xFF);
        private Color matchedColor = new Color32(0x2E, 0x9B, 0x6A, 0xFF);
        private Color text = Color.white;
        private bool matched;
        private bool faceUp;

        public int Index { get; private set; }
        public event Action<MemoryCardView> Clicked;

        private void Awake()
        {
            GetComponent<Button>().onClick.AddListener(() => Clicked?.Invoke(this));
            if (picture != null) ThemedGraphic.Exclude(picture.gameObject);
        }

        public void Bind(int index, Sprite sprite, string meaning)
        {
            StopAllCoroutines();
            Index = index;
            matched = false;
            faceUp = false;
            gameObject.SetActive(true);
            bool isPicture = sprite != null;
            if (picture != null) { picture.sprite = sprite; picture.preserveAspect = true; picture.color = Color.white; picture.gameObject.SetActive(isPicture); }
            if (label != null) { label.gameObject.SetActive(!isPicture); ArabicText.ApplyAuto(label, meaning); }
            transform.localScale = Vector3.one;
            ShowFace(false);
            Paint();
        }

        public void Flip(bool toFaceUp)
        {
            if (faceUp == toFaceUp) return;
            faceUp = toFaceUp;
            StopAllCoroutines();
            if (isActiveAndEnabled) StartCoroutine(FlipRoutine(toFaceUp));
            else
            {
                transform.localScale = Vector3.one;
                ShowFace(toFaceUp);
            }
        }

        private void OnDisable()
        {
            transform.localScale = Vector3.one;
            ShowFace(faceUp);
        }

        public void SetMatched()
        {
            matched = true;
            GetComponent<Button>().interactable = false;
            Paint();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            frontColor = palette.Get(ThemeRole.Surface);
            matchedColor = palette.Get(ThemeRole.Success);
            text = palette.Get(ThemeRole.TextPrimary);
            Paint();
        }

        private IEnumerator FlipRoutine(bool toFaceUp)
        {
            float half = flipDuration / 2f;
            float start = Mathf.Clamp01(transform.localScale.x);
            for (float t = (1f - start) * half; t < half; t += Time.unscaledDeltaTime)
            {
                transform.localScale = new Vector3(1f - t / half, 1f, 1f);
                yield return null;
            }
            ShowFace(toFaceUp);
            for (float t = 0; t < half; t += Time.unscaledDeltaTime)
            {
                transform.localScale = new Vector3(t / half, 1f, 1f);
                yield return null;
            }
            transform.localScale = Vector3.one;
        }

        private void ShowFace(bool up)
        {
            if (back != null) back.SetActive(!up);
            if (front != null) front.SetActive(up);
            GetComponent<Button>().interactable = !up && !matched;
        }

        private void Paint()
        {
            if (frontBackground != null) frontBackground.color = matched ? matchedColor : frontColor;
            if (label != null) label.color = matched ? Color.white : text;
        }
    }
}
