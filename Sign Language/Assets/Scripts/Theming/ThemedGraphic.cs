using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Theming
{
    [DisallowMultipleComponent]
    public class ThemedGraphic : MonoBehaviour
    {
        [SerializeField] private ThemeRole role = ThemeRole.None;
        [SerializeField, Tooltip("Off = use Role as set here. On = role was detected from the designed color.")]
        private bool autoDetect;

        private bool alphaCaptured;
        private float sourceAlpha = 1f;

        public ThemeRole Role => role;
        public bool AutoDetect => autoDetect;

        internal void Configure(ThemeRole newRole, bool detected)
        {
            role = newRole;
            autoDetect = detected;
        }

        public static void Exclude(GameObject go)
        {
            var themed = go.GetComponent<ThemedGraphic>();
            if (themed == null) themed = go.AddComponent<ThemedGraphic>();
            themed.Configure(ThemeRole.None, false);
        }

        internal void Apply(Graphic graphic, ThemePalette palette)
        {
            if (!alphaCaptured)
            {
                sourceAlpha = graphic.color.a;
                alphaCaptured = true;
            }
            if (role == ThemeRole.None) return;
            Color c = palette.Get(role);
            c.a *= sourceAlpha;
            graphic.color = c;
        }
    }

    public interface IThemeable
    {
        void ApplyTheme(ThemePalette palette);
    }

    public interface IThemeIgnore
    {
    }
}
