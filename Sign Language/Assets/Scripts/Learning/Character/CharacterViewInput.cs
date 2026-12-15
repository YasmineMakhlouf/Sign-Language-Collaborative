using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace SawtakBeidak.Learning.Character
{
    public class CharacterViewInput : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        [SerializeField] private CharacterOrbitCamera orbit;
        [Tooltip("Zoom change per mouse-wheel notch.")]
        [SerializeField, Range(0.02f, 0.5f)] private float wheelZoomStep = 0.12f;

        private readonly Dictionary<int, Vector2> pointers = new Dictionary<int, Vector2>();
        private bool pinching;
        private float lastPinchDistance;
        private Vector2 lastPinchCenter;
        private readonly Vector3[] corners = new Vector3[4];

        public void SetOrbit(CharacterOrbitCamera camera) => orbit = camera;

        private float ViewHeight()
        {
            ((RectTransform)transform).GetWorldCorners(corners);
            return Mathf.Max(1f, corners[1].y - corners[0].y);
        }

        public void OnPointerDown(PointerEventData e)
        {
            pointers[e.pointerId] = e.position;
            pinching = false;
        }

        public void OnPointerUp(PointerEventData e)
        {
            pointers.Remove(e.pointerId);
            pinching = false;
        }

        public void OnBeginDrag(PointerEventData e) => pointers[e.pointerId] = e.position;

        public void OnEndDrag(PointerEventData e) { }

        public void OnDrag(PointerEventData e)
        {
            if (orbit == null) return;
            pointers[e.pointerId] = e.position;
            float h = ViewHeight();

            if (pointers.Count >= 2)
            {
                var it = pointers.Values.GetEnumerator();
                it.MoveNext(); var a = it.Current;
                it.MoveNext(); var b = it.Current;
                float pinchDistance = Vector2.Distance(a, b);
                var center = (a + b) * 0.5f;
                if (pinching && pinchDistance > 1f && lastPinchDistance > 1f)
                {
                    orbit.Zoom(lastPinchDistance / pinchDistance);
                    orbit.Pan((center - lastPinchCenter) / h);
                }
                pinching = true;
                lastPinchDistance = pinchDistance;
                lastPinchCenter = center;
                return;
            }

            if (e.button == PointerEventData.InputButton.Left) orbit.Rotate(e.delta / h);
            else orbit.Pan(e.delta / h);
        }

        public void OnScroll(PointerEventData e)
        {
            if (orbit == null || Mathf.Approximately(e.scrollDelta.y, 0f)) return;
            orbit.Zoom(e.scrollDelta.y > 0f ? 1f - wheelZoomStep : 1f + wheelZoomStep);
        }

        private void OnDisable()
        {
            pointers.Clear();
            pinching = false;
        }
    }
}
