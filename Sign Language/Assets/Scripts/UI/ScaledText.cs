using TMPro;
using UnityEngine;

namespace SawtakBeidak.UI
{
    [DisallowMultipleComponent]
    public class ScaledText : MonoBehaviour
    {
        [SerializeField] private float baseSize;
        [SerializeField] private float baseMax;

        public void Remember(TMP_Text text)
        {
            baseSize = text.fontSize;
            baseMax = text.fontSizeMax;
        }

        public void Apply(TMP_Text text, float scale)
        {
            if (text.enableAutoSizing) text.fontSizeMax = baseMax * scale;
            else text.fontSize = baseSize * scale;
        }
    }
}
