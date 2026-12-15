using UnityEngine;

namespace SawtakBeidak.UI
{
    public class AccessibleLabel : MonoBehaviour
    {
        [SerializeField, Tooltip("Spoken label. Empty = use the visible text.")]
        private string label;
        [SerializeField, Tooltip("Optional extra hint, e.g. \"Opens your notifications\".")]
        private string hint;
        [SerializeField, Tooltip("Skip this object (decorative).")]
        private bool ignore;

        public string Text
        {
            get => label;
            set => label = value;
        }

        public string Hint => hint;
        public bool Ignore => ignore;
    }
}
