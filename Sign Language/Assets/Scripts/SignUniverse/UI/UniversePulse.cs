using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.SignUniverse.UI
{
    public class UniversePulse : MonoBehaviour
    {
        [SerializeField] private Graphic glow;
        [SerializeField] private float speed = 1.6f;
        [SerializeField, Range(0f, 0.5f)] private float amount = 0.12f;

        private Color baseColor;

        private void Awake()
        {
            if (glow == null)
            {
                var child = transform.Find("Glow");
                if (child != null) glow = child.GetComponent<Graphic>();
            }
            if (glow != null) baseColor = glow.color;
        }

        private void Update()
        {
            if (glow == null) return;
            float s = Mathf.Sin(Time.unscaledTime * speed);
            glow.transform.localScale = Vector3.one * (1f + amount * s);
            var c = baseColor;
            c.a = baseColor.a * (0.75f + 0.25f * s);
            glow.color = c;
        }
    }
}
