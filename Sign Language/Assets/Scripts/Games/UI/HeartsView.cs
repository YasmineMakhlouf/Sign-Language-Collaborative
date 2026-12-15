using SawtakBeidak.Theming;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class HeartsView : MonoBehaviour, IThemeable
    {
        [SerializeField] private Image[] hearts = new Image[3];
        [SerializeField] private Sprite fullHeart;
        [SerializeField] private Sprite brokenHeart;

        private Color fullColor = new Color32(0xFF, 0x6B, 0x8A, 0xFF);
        private Color brokenColor = new Color32(0x7C, 0x6F, 0x99, 0xFF);
        private int left;
        private int max;

        public void Set(int heartsLeft, int maxHearts)
        {
            left = heartsLeft;
            max = maxHearts;
            gameObject.SetActive(maxHearts > 0);
            Paint();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            fullColor = palette.Get(ThemeRole.Error);
            brokenColor = palette.Get(ThemeRole.StarOff);
            Paint();
        }

        private void Paint()
        {
            for (int i = 0; i < hearts.Length; i++)
            {
                if (hearts[i] == null) continue;
                hearts[i].gameObject.SetActive(i < max);
                bool alive = i < left;
                hearts[i].sprite = alive ? fullHeart : brokenHeart;
                hearts[i].color = alive ? fullColor : brokenColor;
            }
        }
    }
}
