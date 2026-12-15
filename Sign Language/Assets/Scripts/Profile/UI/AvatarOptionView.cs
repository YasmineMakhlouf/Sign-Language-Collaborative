using System;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    [RequireComponent(typeof(Button))]
    public class AvatarOptionView : MonoBehaviour
    {
        [SerializeField] private Image image;
        [SerializeField] private GameObject selectedRing;
        [SerializeField, Tooltip("Scale of the selected avatar.")] private float selectedScale = 1.08f;
        [SerializeField] private float animationSpeed = 10f;

        private float targetScale = 1f;

        public event Action<AvatarOptionView> Clicked;
        public AvatarCatalog.AvatarOption Option { get; private set; }

        private void Awake()
        {
            GetComponent<Button>().onClick.AddListener(() => Clicked?.Invoke(this));
            if (image != null) Theming.ThemedGraphic.Exclude(image.gameObject);
        }

        public void Bind(AvatarCatalog.AvatarOption option)
        {
            Option = option;
            if (image != null)
            {
                image.sprite = option.sprite;
                image.color = Color.white;
                image.preserveAspect = true;
            }
            SetSelected(false);
            transform.localScale = Vector3.one;
        }

        public void SetSelected(bool selected)
        {
            if (selectedRing != null) selectedRing.SetActive(selected);
            targetScale = selected ? selectedScale : 1f;
        }

        private void Update()
        {
            float current = transform.localScale.x;
            if (Mathf.Approximately(current, targetScale)) return;
            float next = Mathf.MoveTowards(current, targetScale, Time.unscaledDeltaTime * animationSpeed * 0.5f);
            transform.localScale = new Vector3(next, next, 1f);
        }
    }
}
