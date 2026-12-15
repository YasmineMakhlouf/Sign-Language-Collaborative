using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Roadmap
{
    [DisallowMultipleComponent]
    public class DecorationView : MonoBehaviour
    {
        [SerializeField, Tooltip("Your final artwork. Leave empty to show the placeholder.")]
        private Sprite replacementSprite;
        [SerializeField] private bool preserveAspect = true;

        [Header("Parts")]
        [SerializeField] private Image spriteImage;
        [SerializeField] private GameObject placeholder;

        private void Awake() => Apply();

        public void SetSprite(Sprite sprite)
        {
            replacementSprite = sprite;
            Apply();
        }

        public void Apply()
        {
            bool hasSprite = replacementSprite != null;
            if (spriteImage != null)
            {
                spriteImage.sprite = replacementSprite;
                spriteImage.preserveAspect = preserveAspect;
                spriteImage.raycastTarget = false;
                spriteImage.enabled = hasSprite;
            }
            if (placeholder != null) placeholder.SetActive(!hasSprite);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) Apply(); };
        }
#endif
    }
}
