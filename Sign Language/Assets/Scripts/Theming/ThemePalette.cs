using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Theming
{
    public enum ThemeMode
    {
        Dark,
        Light,
    }

    public enum ThemeRole
    {
        None = 0,
        Background,
        Bar,
        Pill,
        Surface,
        SurfaceElevated,
        Border,
        InputFill,
        Placeholder,
        TextPrimary,
        TextSecondary,
        OnAccent,
        Accent,
        AccentSoft,
        Completed,
        CompletedShadow,
        Current,
        CurrentShadow,
        Locked,
        LockedShadow,
        LockedIcon,
        StarOff,
        RoadEdge,
        RoadSurface,
        RoadDashes,
        NavSelectedBackground,
        NavSelected,
        NavNormal,
        Track,
        ToggleOff,
        SecondaryShadow,
        GroundPatch,
        Error,
        Success,
    }

    public sealed class ThemePalette
    {
        private readonly Dictionary<ThemeRole, Color> colors;

        public ThemeMode Mode { get; }

        public ThemePalette(ThemeMode mode, Dictionary<ThemeRole, Color> colors)
        {
            Mode = mode;
            this.colors = colors;
        }

        public Color Get(ThemeRole role) => colors.TryGetValue(role, out var c) ? c : Color.magenta;

        public Color this[ThemeRole role] => Get(role);
    }

    public static class ThemeDefaults
    {
        public static Dictionary<ThemeRole, Color> Dark() => new Dictionary<ThemeRole, Color>
        {
            [ThemeRole.Background] = Hex("#2A1B45"),
            [ThemeRole.Bar] = Hex("#2C1E4D"),
            [ThemeRole.Pill] = Hex("#3A2A5C"),
            [ThemeRole.Surface] = Hex("#3A2860"),
            [ThemeRole.SurfaceElevated] = Hex("#2F2150"),
            [ThemeRole.Border] = Hex("#6C55A6"),
            [ThemeRole.InputFill] = Hex("#33263F"),
            [ThemeRole.Placeholder] = Hex("#8A7C9C"),
            [ThemeRole.TextPrimary] = Hex("#FFFFFF"),
            [ThemeRole.TextSecondary] = Hex("#D7CCF0"),
            [ThemeRole.OnAccent] = Hex("#FFFFFF"),
            [ThemeRole.Accent] = Hex("#C9B2FF"),
            [ThemeRole.AccentSoft] = Hex("#B48CFF"),
            [ThemeRole.Completed] = Hex("#9B6BF2"),
            [ThemeRole.CompletedShadow] = Hex("#6A43B5"),
            [ThemeRole.Current] = Hex("#A97DFF"),
            [ThemeRole.CurrentShadow] = Hex("#7048C2"),
            [ThemeRole.Locked] = Hex("#6F6587"),
            [ThemeRole.LockedShadow] = Hex("#4B4363"),
            [ThemeRole.LockedIcon] = Hex("#D9D2E8"),
            [ThemeRole.StarOff] = Hex("#7C6F99"),
            [ThemeRole.RoadEdge] = Hex("#3B2868"),
            [ThemeRole.RoadSurface] = Hex("#5A3E98"),
            [ThemeRole.RoadDashes] = Hex("#9C82E0"),
            [ThemeRole.NavSelectedBackground] = Hex("#4A3480"),
            [ThemeRole.NavSelected] = Hex("#D2BCFF"),
            [ThemeRole.NavNormal] = Hex("#CFC6E3"),
            [ThemeRole.Track] = Hex("#4A3A6E"),
            [ThemeRole.ToggleOff] = Hex("#4B3F66"),
            [ThemeRole.SecondaryShadow] = Hex("#1A1222"),
            [ThemeRole.GroundPatch] = Hex("#34245E"),
            [ThemeRole.Error] = Hex("#FF7A8A"),
            [ThemeRole.Success] = Hex("#7EE2A8"),
        };

        public static Dictionary<ThemeRole, Color> Light() => new Dictionary<ThemeRole, Color>
        {
            [ThemeRole.Background] = Hex("#F4EFFC"),
            [ThemeRole.Bar] = Hex("#FFFFFF"),
            [ThemeRole.Pill] = Hex("#ECE4FA"),
            [ThemeRole.Surface] = Hex("#FFFFFF"),
            [ThemeRole.SurfaceElevated] = Hex("#FBF8FF"),
            [ThemeRole.Border] = Hex("#D9CCF2"),
            [ThemeRole.InputFill] = Hex("#F7F3FD"),
            [ThemeRole.Placeholder] = Hex("#9C90B3"),
            [ThemeRole.TextPrimary] = Hex("#2B1A4A"),
            [ThemeRole.TextSecondary] = Hex("#6B5C86"),
            [ThemeRole.OnAccent] = Hex("#FFFFFF"),
            [ThemeRole.Accent] = Hex("#7A4FD6"),
            [ThemeRole.AccentSoft] = Hex("#B48CFF"),
            [ThemeRole.Completed] = Hex("#9B6BF2"),
            [ThemeRole.CompletedShadow] = Hex("#6A43B5"),
            [ThemeRole.Current] = Hex("#A97DFF"),
            [ThemeRole.CurrentShadow] = Hex("#7048C2"),
            [ThemeRole.Locked] = Hex("#CFC7DE"),
            [ThemeRole.LockedShadow] = Hex("#ADA3C2"),
            [ThemeRole.LockedIcon] = Hex("#6F6587"),
            [ThemeRole.StarOff] = Hex("#D6CEE6"),
            [ThemeRole.RoadEdge] = Hex("#D9CCF2"),
            [ThemeRole.RoadSurface] = Hex("#C6B2EF"),
            [ThemeRole.RoadDashes] = Hex("#FFFFFF"),
            [ThemeRole.NavSelectedBackground] = Hex("#EBE0FF"),
            [ThemeRole.NavSelected] = Hex("#6A43B5"),
            [ThemeRole.NavNormal] = Hex("#8E81A8"),
            [ThemeRole.Track] = Hex("#E6DDF7"),
            [ThemeRole.ToggleOff] = Hex("#D7CDEB"),
            [ThemeRole.SecondaryShadow] = Hex("#CBBFE3"),
            [ThemeRole.GroundPatch] = Hex("#E4D9F7"),
            [ThemeRole.Error] = Hex("#D9485F"),
            [ThemeRole.Success] = Hex("#2E9B6A"),
        };

        public static bool TryMatchDark(Color color, out ThemeRole role)
        {
            foreach (var pair in DarkLookup)
            {
                if (pair.Key == ThemeRole.TextPrimary || pair.Key == ThemeRole.OnAccent) continue;
                Color c = pair.Value;
                if (Mathf.Abs(c.r - color.r) < 0.006f && Mathf.Abs(c.g - color.g) < 0.006f && Mathf.Abs(c.b - color.b) < 0.006f)
                {
                    role = pair.Key;
                    return true;
                }
            }
            role = ThemeRole.None;
            return false;
        }

        private static readonly Dictionary<ThemeRole, Color> DarkLookup = Dark();

        private static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }
    }
}
