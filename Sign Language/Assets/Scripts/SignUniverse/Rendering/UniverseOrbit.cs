using UnityEngine;

namespace SawtakBeidak.SignUniverse
{
    public class UniverseOrbit : MonoBehaviour
    {
        [SerializeField] private Transform sphere;
        [SerializeField] private Camera viewCamera;
        [SerializeField, Tooltip("Sphere radius (world units) — labels and points sit on it.")] private float radius = 2f;

        [Header("Automatic turn")]
        [SerializeField, Tooltip("Degrees per second.")] private float autoSpeed = 6f;
        [SerializeField, Tooltip("Seconds after the last touch before the automatic turn starts again.")] private float resumeDelay = 2.5f;
        [SerializeField, Tooltip("Seconds the automatic turn takes to reach full speed again.")] private float resumeRamp = 1.5f;

        [Header("Touch")]
        [SerializeField, Tooltip("Degrees per 1000 pixels of drag at the farthest zoom.")] private float dragDegreesPer1000Px = 260f;
        [SerializeField, Tooltip("How fast the momentum fades (per second).")] private float momentumDamping = 3.5f;
        [SerializeField, Tooltip("Momentum never exceeds this (degrees per second).")] private float maxMomentum = 360f;

        [Header("Zoom (camera distance from the centre)")]
        [SerializeField] private float nearDistance = 3.1f;
        [SerializeField] private float farDistance = 8.5f;
        [SerializeField] private float startDistance = 7.2f;
        [SerializeField, Tooltip("Seconds to settle at a new zoom.")] private float zoomSmoothing = 0.12f;

        [Header("Focus")]
        [SerializeField] private float focusSeconds = 1.3f;
        [SerializeField] private float focusDistance = 3.6f;

        private Vector2 momentum;
        private float idleFor = 999f;
        private bool dragging;
        private float targetDistance, distance, zoomVelocity;
        private bool focusing;
        private float focusT;
        private Quaternion focusFrom, focusTo;
        private float autoBlend = 1f;

        public Transform Sphere => sphere;
        public Camera ViewCamera => viewCamera;
        public float Radius => radius;
        public float Distance => distance;
        public float ZoomT => Mathf.InverseLerp(farDistance, nearDistance, distance);
        public bool IsInteracting => dragging || focusing || momentum.sqrMagnitude > 4f;

        private void Awake()
        {
            distance = targetDistance = Mathf.Clamp(startDistance, nearDistance, farDistance);
            PlaceCamera();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (sphere == null) return;

            if (focusing)
            {
                focusT += dt / Mathf.Max(0.05f, focusSeconds);
                float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(focusT), 3f);
                sphere.rotation = Quaternion.Slerp(focusFrom, focusTo, e);
                if (focusT >= 1f) { focusing = false; idleFor = -3f; }
            }
            else if (!dragging)
            {
                if (momentum.sqrMagnitude > 0.01f)
                {
                    Turn(momentum.x * dt, momentum.y * dt);
                    momentum *= Mathf.Exp(-momentumDamping * dt);
                    if (momentum.sqrMagnitude < 0.25f) momentum = Vector2.zero;
                }
                idleFor += dt;
                if (idleFor > resumeDelay)
                {
                    autoBlend = Mathf.MoveTowards(autoBlend, 1f, dt / Mathf.Max(0.01f, resumeRamp));
                    Turn(autoSpeed * autoBlend * dt, 0f);
                }
            }

            distance = Mathf.SmoothDamp(distance, targetDistance, ref zoomVelocity, zoomSmoothing, Mathf.Infinity, dt);
            PlaceCamera();
        }

        public void BeginDrag()
        {
            dragging = true;
            focusing = false;
            momentum = Vector2.zero;
            autoBlend = 0f;
            idleFor = 0f;
        }

        public void Drag(Vector2 pixels, float seconds)
        {
            float scale = dragDegreesPer1000Px / 1000f * Mathf.Lerp(0.45f, 1f, 1f - ZoomT) * (1080f / Mathf.Max(1f, Mathf.Min(Screen.width, Screen.height)));
            float yaw = pixels.x * scale, pitch = pixels.y * scale;
            Turn(yaw, pitch);
            if (seconds > 0.0001f)
            {
                var v = new Vector2(yaw, pitch) / seconds;
                momentum = Vector2.Lerp(momentum, Vector2.ClampMagnitude(v, maxMomentum), 0.5f);
            }
            idleFor = 0f;
        }

        public void EndDrag()
        {
            dragging = false;
            idleFor = 0f;
        }

        public void Zoom(float factor)
        {
            if (factor <= 0f || float.IsNaN(factor)) return;
            targetDistance = Mathf.Clamp(targetDistance * factor, nearDistance, farDistance);
            idleFor = Mathf.Min(idleFor, 0f);
        }

        public void Touch() => momentum = Vector2.zero;

        public void Focus(Vector3 localUnitPoint)
        {
            if (sphere == null) return;
            Vector3 world = sphere.rotation * localUnitPoint;
            Vector3 toCamera = (viewCamera != null ? viewCamera.transform.position - sphere.position : Vector3.back).normalized;
            focusFrom = sphere.rotation;
            focusTo = Quaternion.FromToRotation(world, toCamera) * sphere.rotation;
            focusT = 0f;
            focusing = true;
            momentum = Vector2.zero;
            autoBlend = 0f;
            targetDistance = Mathf.Clamp(focusDistance, nearDistance, farDistance);
        }

        public Vector3 CameraDirectionLocal()
        {
            if (sphere == null || viewCamera == null) return Vector3.back;
            return sphere.InverseTransformDirection((viewCamera.transform.position - sphere.position).normalized);
        }

        private void Turn(float yawDegrees, float pitchDegrees)
        {
            if (Mathf.Abs(yawDegrees) > 0f) sphere.Rotate(Vector3.up, -yawDegrees, Space.World);
            if (Mathf.Abs(pitchDegrees) > 0f) sphere.Rotate(Vector3.right, pitchDegrees, Space.World);
        }

        private void PlaceCamera()
        {
            if (viewCamera == null || sphere == null) return;
            viewCamera.transform.position = sphere.position + Vector3.back * distance;
            viewCamera.transform.rotation = Quaternion.identity;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            nearDistance = Mathf.Max(radius * 1.35f, nearDistance);
            farDistance = Mathf.Max(nearDistance + 0.1f, farDistance);
        }
#endif
    }
}
