using UnityEngine;

namespace SawtakBeidak.Learning.Character
{
    [RequireComponent(typeof(Camera))]
    public class CharacterOrbitCamera : MonoBehaviour
    {
        [Tooltip("Sima's Animator. Empty = found under this camera's stage automatically.")]
        [SerializeField] private Animator target;
        [Tooltip("Orbit point between chest (0) and head (1), like the lesson framing.")]
        [SerializeField, Range(0f, 1f)] private float focusHeight = 0.45f;

        [Header("Limits")]
        [Tooltip("Closest zoom in metres (close enough to inspect single fingers).")]
        [SerializeField, Min(0.05f)] private float minDistance = 0.25f;
        [SerializeField, Min(0.1f)] private float maxDistance = 2.4f;
        [Tooltip("Lowest / highest view angle in degrees (negative = looking up from below).")]
        [SerializeField, Range(-89f, 0f)] private float minPitch = -35f;
        [SerializeField, Range(0f, 89f)] private float maxPitch = 65f;
        [Tooltip("How far (metres) the view can be moved away from her chest, e.g. to centre a hand.")]
        [SerializeField, Min(0f)] private float maxPan = 0.6f;

        [Header("Feel")]
        [Tooltip("Degrees turned when dragging across the full height of the view.")]
        [SerializeField] private float rotateDegrees = 200f;
        [Tooltip("Higher = snappier, lower = smoother.")]
        [SerializeField, Min(1f)] private float smoothing = 14f;

        private Camera cam;
        private bool ready;
        private Vector3 homePivot;
        private float homeYaw, homePitch, homeDistance;
        private Vector3 pivot, pivotGoal;
        private float yaw, yawGoal, pitch, pitchGoal, distance, distanceGoal;

        private void Start() => CaptureHome();

        private void CaptureHome()
        {
            cam = GetComponent<Camera>();
            if (target == null && transform.parent != null) target = transform.parent.GetComponentInChildren<Animator>();

            Vector3 aim = transform.position + transform.forward * 1.25f;
            if (target != null && target.isHuman)
            {
                var head = target.GetBoneTransform(HumanBodyBones.Head);
                var chest = target.GetBoneTransform(HumanBodyBones.Chest) ?? target.GetBoneTransform(HumanBodyBones.Spine);
                if (head != null && chest != null) aim = Vector3.Lerp(chest.position, head.position, focusHeight);
            }
            float d = Vector3.Dot(aim - transform.position, transform.forward);
            if (d < 0.1f) d = 1.25f;

            homePivot = transform.position + transform.forward * d;
            var euler = transform.rotation.eulerAngles;
            homePitch = Mathf.DeltaAngle(0f, euler.x);
            homeYaw = euler.y;
            homeDistance = Mathf.Clamp(d, minDistance, maxDistance);
            ResetView(instant: true);
            ready = true;
        }

        public void ResetView(bool instant = false)
        {
            pivotGoal = homePivot;
            yawGoal = homeYaw;
            pitchGoal = homePitch;
            distanceGoal = homeDistance;
            if (!instant) return;
            pivot = pivotGoal;
            yaw = yawGoal;
            pitch = pitchGoal;
            distance = distanceGoal;
            Apply();
        }

        public void Rotate(Vector2 viewDelta)
        {
            yawGoal += viewDelta.x * rotateDegrees;
            pitchGoal = Mathf.Clamp(pitchGoal - viewDelta.y * rotateDegrees, minPitch, maxPitch);
        }

        public void Zoom(float factor)
        {
            if (factor <= 0f || float.IsNaN(factor)) return;
            distanceGoal = Mathf.Clamp(distanceGoal * factor, minDistance, maxDistance);
        }

        public void Pan(Vector2 viewDelta)
        {
            if (cam == null) return;
            float viewHeight = 2f * distanceGoal * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var q = Quaternion.Euler(pitchGoal, yawGoal, 0f);
            pivotGoal -= (q * Vector3.right * viewDelta.x + q * Vector3.up * viewDelta.y) * viewHeight;
            var offset = pivotGoal - homePivot;
            if (offset.magnitude > maxPan) pivotGoal = homePivot + offset.normalized * maxPan;
        }

        private void LateUpdate()
        {
            if (!ready) return;
            float k = 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime);
            yaw = Mathf.LerpAngle(yaw, yawGoal, k);
            pitch = Mathf.Lerp(pitch, pitchGoal, k);
            distance = Mathf.Lerp(distance, distanceGoal, k);
            pivot = Vector3.Lerp(pivot, pivotGoal, k);
            Apply();
        }

        private void Apply()
        {
            var q = Quaternion.Euler(pitch, yaw, 0f);
            transform.SetPositionAndRotation(pivot - q * Vector3.forward * distance, q);
        }
    }
}
