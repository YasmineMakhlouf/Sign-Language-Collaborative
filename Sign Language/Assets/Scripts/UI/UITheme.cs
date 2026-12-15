using UnityEngine;

namespace SawtakBeidak.UI
{
    public static class UITheme
    {
        public static readonly Color Background = Hex("#251B30");
        public static readonly Color Surface = Hex("#33263F");
        public static readonly Color SurfaceBorder = Hex("#4B3A5E");

        public static readonly Color Primary = Hex("#9B6BF2");
        public static readonly Color PrimaryShadow = Hex("#6A43B5");
        public static readonly Color SecondaryFace = Hex("#33263F");
        public static readonly Color SecondaryShadow = Hex("#1A1222");
        public static readonly Color Accent = Hex("#E9A6C2");
        public static readonly Color AccentSoft = Hex("#C9B2FF");

        public static readonly Color TextPrimary = Color.white;
        public static readonly Color TextSecondary = Hex("#BFB2D1");
        public static readonly Color Placeholder = Hex("#8A7C9C");

        public static readonly Color FocusBorder = Hex("#B48CFF");
        public static readonly Color Error = Hex("#FF7A8A");
        public static readonly Color Info = Hex("#C9B2FF");
        public static readonly Color Success = Hex("#7EE2A8");

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }
    }
}
