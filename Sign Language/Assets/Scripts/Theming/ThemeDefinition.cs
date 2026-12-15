using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Theming
{
    [CreateAssetMenu(menuName = "Idak Sawtak/Theme Definition", fileName = "Theme")]
    public class ThemeDefinition : ScriptableObject
    {
        [Serializable]
        public class RoleColor
        {
            public ThemeRole role;
            public Color color = Color.white;
        }

        [SerializeField] private ThemeMode mode;
        [SerializeField] private List<RoleColor> colors = new List<RoleColor>();

        public ThemeMode Mode => mode;

        public ThemePalette ToPalette()
        {
            var resolved = mode == ThemeMode.Light ? ThemeDefaults.Light() : ThemeDefaults.Dark();
            foreach (var entry in colors)
                if (entry != null && entry.role != ThemeRole.None) resolved[entry.role] = entry.color;
            return new ThemePalette(mode, resolved);
        }

        public void ResetToDefaults(ThemeMode themeMode)
        {
            mode = themeMode;
            colors.Clear();
            foreach (var pair in themeMode == ThemeMode.Light ? ThemeDefaults.Light() : ThemeDefaults.Dark())
                colors.Add(new RoleColor { role = pair.Key, color = pair.Value });
        }
    }
}
