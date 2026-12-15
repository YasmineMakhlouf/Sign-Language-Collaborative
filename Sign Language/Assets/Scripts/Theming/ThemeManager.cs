using System;
using System.Collections.Generic;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SawtakBeidak.Theming
{
    public static class ThemeManager
    {
        public const string PrefsKey = "sawtak.theme";

        private static readonly HashSet<string> ThemedScenes = new HashSet<string>
        {
            SceneNames.Roadmap, SceneNames.Profile, SceneNames.Settings, SceneNames.Progress, SceneNames.Games, SceneNames.Lesson, SceneNames.Quiz,
            SceneNames.Community, SceneNames.AdminDashboard, SceneNames.AccountNotice, SceneNames.Leaderboard, SceneNames.Notifications,
            SceneNames.NotificationSettings, SceneNames.DetailedProgress,
        };

        private static ThemePalette dark;
        private static ThemePalette light;

        public static ThemeMode Mode { get; private set; } = ThemeMode.Dark;
        public static ThemePalette Palette => Mode == ThemeMode.Light ? Light : Dark;
        public static ThemePalette Dark => dark ?? (dark = LoadPalette("Themes/DarkTheme", ThemeMode.Dark));
        public static ThemePalette Light => light ?? (light = LoadPalette("Themes/LightTheme", ThemeMode.Light));

        public static event Action<ThemeMode> Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            dark = light = null;
            Changed = null;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            Mode = PlayerPrefs.GetInt(PrefsKey, (int)ThemeMode.Dark) == (int)ThemeMode.Light ? ThemeMode.Light : ThemeMode.Dark;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        public static bool IsThemedScene(string sceneName) => ThemedScenes.Contains(sceneName);

        public static void SetMode(ThemeMode mode)
        {
            if (mode == Mode) return;
            Mode = mode;
            PlayerPrefs.SetInt(PrefsKey, (int)mode);
            PlayerPrefs.Save();

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded && IsThemedScene(scene.name)) ApplyToScene(scene);
            }
            Changed?.Invoke(mode);
        }

        public static void ApplyTo(GameObject root)
        {
            if (root != null && IsThemedScene(root.scene.name)) ThemeApplier.Apply(root, Palette);
            UI.TextScaler.Apply(root);
            Localization.LocalizationRuntime.Prepare(root);
        }

        public static void ApplyPreview(GameObject root, ThemeMode mode)
        {
            if (root == null) return;
            ThemeApplier.Apply(root, LoadPalette(mode == ThemeMode.Light ? "Themes/LightTheme" : "Themes/DarkTheme", mode));
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (IsThemedScene(scene.name)) ApplyToScene(scene);
        }

        private static void ApplyToScene(Scene scene)
        {
            var palette = Palette;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var cam in root.GetComponentsInChildren<Camera>(true))
                    cam.backgroundColor = palette.Get(ThemeRole.Background);
                ThemeApplier.Apply(root, palette);
            }
        }

        private static ThemePalette LoadPalette(string resourcePath, ThemeMode mode)
        {
            var definition = Resources.Load<ThemeDefinition>(resourcePath);
            if (definition != null) return definition.ToPalette();
            return new ThemePalette(mode, mode == ThemeMode.Light ? ThemeDefaults.Light() : ThemeDefaults.Dark());
        }
    }

    internal static class ThemeApplier
    {
        private static readonly List<Graphic> Graphics = new List<Graphic>();
        private static readonly List<IThemeable> Themeables = new List<IThemeable>();

        public static void Apply(GameObject root, ThemePalette palette)
        {
            Graphics.Clear();
            root.GetComponentsInChildren(true, Graphics);
            foreach (var graphic in Graphics)
            {
                if (graphic.GetComponentInParent<IThemeIgnore>(true) != null) continue;
                var themed = graphic.GetComponent<ThemedGraphic>();
                if (themed == null)
                {
                    themed = graphic.gameObject.AddComponent<ThemedGraphic>();
                    themed.Configure(InferRole(graphic), true);
                }
                themed.Apply(graphic, palette);
            }

            Themeables.Clear();
            root.GetComponentsInChildren(true, Themeables);
            foreach (var themeable in Themeables) themeable.ApplyTheme(palette);
        }

        private static ThemeRole InferRole(Graphic graphic)
        {
            Color c = graphic.color;
            bool white = c.r > 0.98f && c.g > 0.98f && c.b > 0.98f;
            if (!white) return ThemeDefaults.TryMatchDark(c, out var role) ? role : ThemeRole.None;

            bool isText = graphic is TMP_Text;
            bool isIcon = graphic is Image image && image.sprite != null && image.sprite.name.StartsWith("Icon", StringComparison.Ordinal);
            if (!isText && !isIcon) return ThemeRole.None;
            return SitsOnAccent(graphic.transform) ? ThemeRole.OnAccent : ThemeRole.TextPrimary;
        }

        private static bool SitsOnAccent(Transform t)
        {
            while (t.parent != null)
            {
                var parent = t.parent;
                for (int i = t.GetSiblingIndex() - 1; i >= 0; i--)
                {
                    var sibling = parent.GetChild(i);
                    if (sibling.name != "Fill" && sibling.name != "Face" && sibling.name != "Inner") continue;
                    var siblingImage = sibling.GetComponent<Image>();
                    if (siblingImage != null && TryGetRole(siblingImage, out var siblingRole)) return IsAccent(siblingRole);
                }

                var parentImage = parent.GetComponent<Image>();
                if (parentImage != null && parentImage.enabled && parentImage.color.a > 0.3f && TryGetRole(parentImage, out var parentRole))
                    return IsAccent(parentRole);
                t = parent;
            }
            return false;
        }

        private static bool TryGetRole(Graphic graphic, out ThemeRole role)
        {
            var themed = graphic.GetComponent<ThemedGraphic>();
            if (themed != null) role = themed.Role;
            else ThemeDefaults.TryMatchDark(graphic.color, out role);
            return role != ThemeRole.None;
        }

        private static bool IsAccent(ThemeRole role)
        {
            switch (role)
            {
                case ThemeRole.Completed:
                case ThemeRole.CompletedShadow:
                case ThemeRole.Current:
                case ThemeRole.CurrentShadow:
                case ThemeRole.Locked:
                case ThemeRole.LockedShadow:
                case ThemeRole.AccentSoft:
                case ThemeRole.Error:
                    return true;
                default:
                    return false;
            }
        }
    }
}
