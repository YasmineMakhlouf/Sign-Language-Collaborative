using SawtakBeidak.Games;
using TMPro;
using UnityEngine;

namespace SawtakBeidak.SignUniverse.UI
{
    [ExecuteAlways]
    [RequireComponent(typeof(TMP_Text))]
    public class ArabicLabel : MonoBehaviour
    {
        [SerializeField, TextArea(1, 4), Tooltip("The Arabic text as you would type it.")] private string text = "";

        private TMP_Text label;

        public string Text => text;

        public void SetText(string value)
        {
            text = value ?? string.Empty;
            Apply();
        }

        private void OnEnable()
        {
            Apply();
            if (Application.isPlaying) Localization.Loc.Changed += Apply;
        }

        private void OnDisable()
        {
            if (Application.isPlaying) Localization.Loc.Changed -= Apply;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (!isActiveAndEnabled) return;
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) Apply(); };
        }
#endif

        private void Apply()
        {
            if (label == null) label = GetComponent<TMP_Text>();
            if (label == null) return;
            ArabicText.ApplyAuto(label, text);
        }
    }
}
