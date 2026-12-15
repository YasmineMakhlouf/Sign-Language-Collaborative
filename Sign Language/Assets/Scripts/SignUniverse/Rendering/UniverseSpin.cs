using UnityEngine;

namespace SawtakBeidak.SignUniverse
{
    public class UniverseSpin : MonoBehaviour
    {
        [SerializeField] private Vector3 axis = Vector3.up;
        [SerializeField, Tooltip("Degrees per second.")] private float speed = 4f;

        private void Update() => transform.Rotate(axis, speed * Time.unscaledDeltaTime, Space.Self);
    }
}
