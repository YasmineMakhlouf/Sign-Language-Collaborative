using TMPro;
using UnityEngine;

namespace SawtakBeidak.UI
{
    [CreateAssetMenu(menuName = "Idak Sawtak/App UI Style", fileName = "AppUiStyle")]
    public class AppUiStyle : ScriptableObject
    {
        public const string ResourcePath = "UI/AppUiStyle";

        public TMP_FontAsset headingFont;
        public TMP_FontAsset bodyFont;
        [Tooltip("9-sliced rounded rectangle (buttons, cards).")] public Sprite roundedRect;
        public Sprite circle;
        public Sprite softGlow;
        public Sprite spinnerArc;
        [Tooltip("Icon for destructive rows such as Delete Account.")] public Sprite deleteIcon;
        public Sprite chevronLeft;

        private static AppUiStyle cached;

        public static AppUiStyle Load()
        {
            if (cached == null) cached = Resources.Load<AppUiStyle>(ResourcePath);
            if (cached == null) cached = CreateInstance<AppUiStyle>();
            return cached;
        }
    }
}
