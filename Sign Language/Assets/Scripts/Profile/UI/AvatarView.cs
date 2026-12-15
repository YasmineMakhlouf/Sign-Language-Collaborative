using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    public class AvatarView : MonoBehaviour
    {
        [SerializeField] private Image image;
        [SerializeField] private GameObject placeholder;
        [SerializeField] private GameObject loadingIndicator;
        [SerializeField, Tooltip("Shown when there's no avatar. Empty = the catalog's default mascot, else the placeholder icon.")]
        private Sprite defaultSprite;

        private Sprite current;

        public Sprite Sprite => current;

        private void Awake()
        {
            if (image != null) Theming.ThemedGraphic.Exclude(image.gameObject);
            if (current == null) SetSprite(null);
        }

        public void SetSprite(Sprite sprite)
        {
            current = sprite;
            Sprite shown = sprite != null ? sprite : DefaultSprite();
            if (image != null)
            {
                image.sprite = shown;
                image.color = Color.white;
                image.preserveAspect = true;
                image.enabled = shown != null;
            }
            if (placeholder != null) placeholder.SetActive(shown == null);
        }

        public void SetLoading(bool loading)
        {
            if (loadingIndicator != null) loadingIndicator.SetActive(loading);
        }

        private Sprite DefaultSprite()
        {
            if (defaultSprite != null) return defaultSprite;
            var catalog = AvatarCatalog.Load();
            return catalog != null ? catalog.DefaultAvatar : null;
        }
    }
}
