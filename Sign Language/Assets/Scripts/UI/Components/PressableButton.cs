using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SawtakBeidak.UI
{
    [RequireComponent(typeof(Button))]
    public class PressableButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private RectTransform face;
        [SerializeField] private float pressDepth = 14f;
        [SerializeField, Range(0f, 1f)] private float disabledAlpha = 0.5f;

        private Button button;
        private CanvasGroup canvasGroup;
        private Vector2 restPosition;
        private bool isPressed;
        private bool lastInteractable = true;

        private void Awake()
        {
            button = GetComponent<Button>();
            canvasGroup = GetComponent<CanvasGroup>();
            if (face != null) restPosition = face.anchoredPosition;
            ApplyInteractable(button.interactable);
        }

        private void Update()
        {
            if (button.interactable != lastInteractable) ApplyInteractable(button.interactable);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (button.interactable && eventData.button == PointerEventData.InputButton.Left) SetPressed(true);
        }

        public void OnPointerUp(PointerEventData eventData) => SetPressed(false);
        public void OnPointerExit(PointerEventData eventData) => SetPressed(false);

        private void OnDisable() => SetPressed(false);

        private void SetPressed(bool pressed)
        {
            if (face == null || isPressed == pressed) return;
            isPressed = pressed;
            face.anchoredPosition = pressed ? restPosition + Vector2.down * pressDepth : restPosition;
        }

        private void ApplyInteractable(bool interactable)
        {
            lastInteractable = interactable;
            if (canvasGroup != null) canvasGroup.alpha = interactable ? 1f : disabledAlpha;
            if (!interactable) SetPressed(false);
        }
    }
}
