using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    [DisallowMultipleComponent]
    public sealed class ChatSendButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        [SerializeField] private Graphic targetGraphic;
        [SerializeField] private ColorBlock colors = default;

        public event Action Clicked;
        public bool Interactable
        {
            get => interactable;
            set
            {
                if (interactable == value) return;
                interactable = value;
                ApplyColor(!interactable ? colors.disabledColor : pointerInside ? colors.highlightedColor : colors.normalColor);
            }
        }

        private bool pointerInside;
        private bool interactable = true;

        public void Configure(Graphic graphic, ColorBlock colorBlock)
        {
            targetGraphic = graphic;
            colors = colorBlock;
            ApplyColor(Interactable ? colors.normalColor : colors.disabledColor);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            pointerInside = true;
            if (Interactable) ApplyColor(colors.highlightedColor);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            pointerInside = false;
            if (Interactable) ApplyColor(colors.normalColor);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            LogPointer("pointer-down", eventData);
            if (!Interactable || eventData.button != PointerEventData.InputButton.Left) return;
            ApplyColor(colors.pressedColor);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            LogPointer("pointer-up", eventData);
            if (!Interactable || eventData.button != PointerEventData.InputButton.Left) return;
            ApplyColor(pointerInside ? colors.highlightedColor : colors.normalColor);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!Interactable || eventData.button != PointerEventData.InputButton.Left) return;
            LogPointer("click", eventData);
            Clicked?.Invoke();
        }

        private void OnEnable()
        {
            ApplyColor(Interactable ? colors.normalColor : colors.disabledColor);
        }

        private void OnDisable()
        {
            pointerInside = false;
            ApplyColor(Interactable ? colors.normalColor : colors.disabledColor);
        }

        private void ApplyColor(Color color)
        {
            if (targetGraphic != null)
                targetGraphic.CrossFadeColor(color * colors.colorMultiplier, colors.fadeDuration, true, true);
        }

        private void LogPointer(string eventName, PointerEventData eventData)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var input = GetComponentInParent<TMP_InputField>();
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            Debug.Log($"[ChatSendDiag] {eventName} frame={Time.frameCount} pointer={eventData.pointerId} pos={eventData.position} focused={input != null && input.isFocused} selected={(selected != null ? selected.name : "<none>")} keyboard={TouchScreenKeyboard.visible}");
#endif
        }
    }
}