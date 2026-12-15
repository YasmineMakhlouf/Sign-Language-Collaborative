using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    [RequireComponent(typeof(Button))]
    public class ChoiceButtonView : MonoBehaviour, IThemeable
    {
        public enum State { Normal, Correct, Wrong, Dimmed }

        [SerializeField] private Image background;
        [SerializeField] private TMP_Text label;

        private Color normal = new Color32(0x3A, 0x28, 0x60, 0xFF);
        private Color correct = new Color32(0x2E, 0x9B, 0x6A, 0xFF);
        private Color wrong = new Color32(0xD9, 0x48, 0x5F, 0xFF);
        private Color text = Color.white;
        private Color onAccent = Color.white;
        private State state;

        public Button Button { get; private set; }

        private void Awake() => Button = GetComponent<Button>();

        public void SetText(string value) => ArabicText.ApplyAuto(label, value);

        public void SetState(State newState)
        {
            state = newState;
            Paint();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            normal = palette.Get(ThemeRole.Surface);
            correct = palette.Get(ThemeRole.Success);
            wrong = palette.Get(ThemeRole.Error);
            text = palette.Get(ThemeRole.TextPrimary);
            onAccent = palette.Get(ThemeRole.OnAccent);
            Paint();
        }

        private void Paint()
        {
            if (background != null)
                background.color = state == State.Correct ? correct : state == State.Wrong ? wrong : normal;
            if (label != null)
                label.color = state == State.Correct || state == State.Wrong ? onAccent : text;
            if (background != null)
            {
                var c = background.color;
                background.color = new Color(c.r, c.g, c.b, state == State.Dimmed ? 0.5f : 1f);
            }
        }
    }
}
