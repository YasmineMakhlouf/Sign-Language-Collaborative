using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SawtakBeidak.Community.UI
{
    public class LongPressDetector : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private float duration = 0.45f;
        [SerializeField, Tooltip("Pixels the finger may move before the press counts as a scroll.")]
        private float moveTolerance = 24f;

        public event Action LongPressed;
        public bool ConsumedClick { get; private set; }

        private PointerEventData pointer;
        private Vector2 startPosition;
        private float pressStart;

        public void OnPointerDown(PointerEventData eventData)
        {
            pointer = eventData;
            startPosition = eventData.position;
            pressStart = Time.unscaledTime;
            ConsumedClick = false;
        }

        public void OnPointerUp(PointerEventData eventData) => pointer = null;
        public void OnPointerExit(PointerEventData eventData) => pointer = null;

        private void Update()
        {
            if (pointer == null) return;
            if ((pointer.position - startPosition).sqrMagnitude > moveTolerance * moveTolerance || pointer.dragging)
            {
                pointer = null;
                return;
            }
            if (Time.unscaledTime - pressStart < duration) return;
            pointer = null;
            ConsumedClick = true;
            LongPressed?.Invoke();
        }
    }
}
