using UnityEngine;

namespace SawtakBeidak.Roadmap
{
    public static class RoadmapTheme
    {
        public static readonly Color Background = Hex("#2A1B45");
        public static readonly Color BarBackground = Hex("#2C1E4D");
        public static readonly Color PillBackground = Hex("#3A2A5C");

        public static readonly Color RoadEdge = Hex("#3B2868");
        public static readonly Color RoadSurface = Hex("#5A3E98");
        public static readonly Color RoadDashes = Hex("#9C82E0");

        public static readonly Color CompletedFace = Hex("#9B6BF2");
        public static readonly Color CompletedShadow = Hex("#6A43B5");
        public static readonly Color CurrentFace = Hex("#A97DFF");
        public static readonly Color CurrentShadow = Hex("#7048C2");
        public static readonly Color CurrentGlow = Hex("#B48CFF");
        public static readonly Color LockedFace = Hex("#6F6587");
        public static readonly Color LockedShadow = Hex("#4B4363");
        public static readonly Color LockedIcon = Hex("#D9D2E8");

        public static readonly Color StarOn = Hex("#FFC94A");
        public static readonly Color StarOff = Hex("#7C6F99");
        public static readonly Color Gold = Hex("#FFC94A");

        public static readonly Color CardFill = Hex("#3A2860");
        public static readonly Color CardBorder = Hex("#6C55A6");
        public static readonly Color CardIconCircle = Hex("#B48CFF");
        public static readonly Color TextPrimary = Color.white;
        public static readonly Color TextSecondary = Hex("#D7CCF0");
        public static readonly Color Accent = Hex("#C9B2FF");

        public static readonly Color NavSelectedBackground = Hex("#4A3480");
        public static readonly Color NavSelected = Hex("#D2BCFF");
        public static readonly Color NavNormal = Hex("#CFC6E3");

        public static readonly Color Flame = Hex("#FF8A3D");
        public static readonly Color FlameInner = Hex("#FFD25E");
        public static readonly Color Gem = Hex("#B07CFF");

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }
    }
}
