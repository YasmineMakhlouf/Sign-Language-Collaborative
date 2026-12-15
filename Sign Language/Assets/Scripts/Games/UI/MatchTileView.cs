using System;
using System.Collections;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    [RequireComponent(typeof(Button))]
    public class MatchTileView : MonoBehaviour, IThemeable
    {
        public enum State { Normal, Selected, Matched }

        [SerializeField] private Image background;
        [SerializeField] private Image picture;
        [SerializeField] private TMP_Text label;

        private Color normal = new Color32(0x3A, 0x28, 0x60, 0xFF);
        private Color selected = new Color32(0xA9, 0x7D, 0xFF, 0xFF);
        private Color matched = new Color32(0x2E, 0x9B, 0x6A, 0xFF);
        private Color wrong = new Color32(0xD9, 0x48, 0x5F, 0xFF);
        private Color text = Color.white;
        private Color onAccent = Color.white;
        private State state;

        public int PairId { get; private set; }
        public event Action<MatchTileView> Clicked;

        private void Awake()
        {
            GetComponent<Button>().onClick.AddListener(() => { if (state != State.Matched) Clicked?.Invoke(this); });
            if (picture != null) ThemedGraphic.Exclude(picture.gameObject);
        }

        public void BindPicture(int pairId, Sprite sprite)
        {
            StopAllCoroutines();
            PairId = pairId;
            gameObject.SetActive(true);
            if (picture != null) { picture.sprite = sprite; picture.preserveAspect = true; picture.color = Color.white; picture.gameObject.SetActive(true); }
            if (label != null) label.gameObject.SetActive(false);
            SetState(State.Normal);
        }

        public void BindText(int pairId, string meaning)
        {
            StopAllCoroutines();
            PairId = pairId;
            gameObject.SetActive(true);
            if (picture != null) picture.gameObject.SetActive(false);
            if (label != null) { label.gameObject.SetActive(true); ArabicText.ApplyAuto(label, meaning); }
            SetState(State.Normal);
        }

        public void SetState(State newState)
        {
            state = newState;
            GetComponent<Button>().interactable = state != State.Matched;
            Paint(state == State.Selected ? selected : state == State.Matched ? matched : normal);
        }

        public void FlashWrong()
        {
            SetState(State.Normal);
            if (isActiveAndEnabled) StartCoroutine(Flash());
        }

        public void ApplyTheme(ThemePalette palette)
        {
            normal = palette.Get(ThemeRole.Surface);
            selected = palette.Get(ThemeRole.Current);
            matched = palette.Get(ThemeRole.Success);
            wrong = palette.Get(ThemeRole.Error);
            text = palette.Get(ThemeRole.TextPrimary);
            onAccent = palette.Get(ThemeRole.OnAccent);
            SetState(state);
        }

        private IEnumerator Flash()
        {
            Paint(wrong);
            yield return new WaitForSecondsRealtime(0.45f);
            if (state == State.Normal) Paint(normal);
        }

        private void Paint(Color color)
        {
            if (background != null) background.color = color;
            if (label != null) label.color = color == normal ? text : onAccent;
        }
    }
}
