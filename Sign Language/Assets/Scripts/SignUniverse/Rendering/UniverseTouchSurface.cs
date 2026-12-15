using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SawtakBeidak.SignUniverse
{
    public class UniverseTouchSurface : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler,
        IEndDragHandler, IPointerClickHandler, IScrollHandler
    {
        [SerializeField] private UniverseOrbit orbit;
        [SerializeField] private UniverseView view;
        [SerializeField, Tooltip("Zoom per mouse-wheel notch.")] private float wheelZoom = 0.9f;

        public event Action<Vector2> Tapped;

        private readonly Dictionary<int, Vector2> pointers = new Dictionary<int, Vector2>();
        private float lastPinch;
        private float lastDragTime;
        private int dragPointer = int.MinValue;

        public void OnPointerDown(PointerEventData e)
        {
            pointers[e.pointerId] = e.position;
            if (orbit != null) orbit.Touch();
            if (pointers.Count == 2) lastPinch = PinchDistance();
        }

        public void OnPointerUp(PointerEventData e)
        {
            pointers.Remove(e.pointerId);
            if (pointers.Count < 2) lastPinch = 0f;
        }

        public void OnBeginDrag(PointerEventData e)
        {
            if (orbit == null) return;
            if (dragPointer == int.MinValue)
            {
                dragPointer = e.pointerId;
                orbit.BeginDrag();
                lastDragTime = Time.unscaledTime;
            }
        }

        public void OnDrag(PointerEventData e)
        {
            if (orbit == null) return;
            pointers[e.pointerId] = e.position;
            if (pointers.Count >= 2)
            {
                float d = PinchDistance();
                if (lastPinch > 1f && d > 1f) orbit.Zoom(lastPinch / d);
                lastPinch = d;
                return;
            }
            if (e.pointerId != dragPointer) return;
            float now = Time.unscaledTime;
            orbit.Drag(e.delta, now - lastDragTime);
            lastDragTime = now;
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (e.pointerId != dragPointer) return;
            dragPointer = int.MinValue;
            if (orbit != null) orbit.EndDrag();
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.dragging || pointers.Count > 1 || view == null) return;
            if (view.ScreenToView(e.position, e.pressEventCamera, out var pixels)) Tapped?.Invoke(pixels);
        }

        public void OnScroll(PointerEventData e)
        {
            if (orbit == null || Mathf.Abs(e.scrollDelta.y) < 0.01f) return;
            orbit.Zoom(Mathf.Pow(wheelZoom, Mathf.Sign(e.scrollDelta.y)));
        }

        private void OnDisable()
        {
            pointers.Clear();
            if (dragPointer != int.MinValue && orbit != null) orbit.EndDrag();
            dragPointer = int.MinValue;
        }

        private float PinchDistance()
        {
            Vector2 a = default, b = default;
            int i = 0;
            foreach (var p in pointers.Values)
            {
                if (i == 0) a = p; else if (i == 1) b = p;
                if (++i == 2) break;
            }
            return Vector2.Distance(a, b);
        }
    }
}
