using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Roadmap
{
    [RequireComponent(typeof(CanvasRenderer))]
    public class RoadStroke : MaskableGraphic
    {
        [SerializeField] private RoadPath path;
        [SerializeField, Min(1f)] private float width = 110f;
        [SerializeField, Min(0f)] private float edgeSoftness = 1.5f;
        [SerializeField] private bool roundCaps = true;

        [Header("Dashes")]
        [SerializeField] private bool dashed;
        [SerializeField, Min(1f)] private float dashLength = 30f;
        [SerializeField, Min(1f)] private float gapLength = 24f;

        private static readonly List<Vector2> Points = new List<Vector2>();
        private static readonly List<Vector2> Normals = new List<Vector2>();

        protected override void OnEnable()
        {
            base.OnEnable();
            raycastTarget = false;
            if (path != null) path.Register(this);
        }

        protected override void OnDisable()
        {
            if (path != null) path.Unregister(this);
            base.OnDisable();
        }

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            if (path != null) path.Register(this);
        }
#endif

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (path == null) return;
            var samples = path.Samples;
            if (samples.Count < 2) return;

            Points.Clear();
            for (int i = 0; i < samples.Count; i++)
                Points.Add(rectTransform.InverseTransformPoint(path.transform.TransformPoint(samples[i])));

            Normals.Clear();
            for (int i = 0; i < Points.Count; i++)
            {
                Vector2 dir = Points[Mathf.Min(i + 1, Points.Count - 1)] - Points[Mathf.Max(i - 1, 0)];
                Normals.Add(dir.sqrMagnitude > 0f ? new Vector2(-dir.y, dir.x).normalized : Vector2.up);
            }

            float half = width * 0.5f;
            float period = dashLength + gapLength;
            float travelled = 0f;
            for (int i = 0; i < Points.Count - 1; i++)
            {
                float segment = Vector2.Distance(Points[i], Points[i + 1]);
                bool draw = !dashed || travelled % period < dashLength;
                travelled += segment;
                if (draw) AddSegment(vh, Points[i], Points[i + 1], Normals[i], Normals[i + 1], half);
            }

            if (roundCaps && !dashed)
            {
                AddCap(vh, Points[0], half);
                AddCap(vh, Points[Points.Count - 1], half);
            }
        }

        private void AddSegment(VertexHelper vh, Vector2 a, Vector2 b, Vector2 na, Vector2 nb, float half)
        {
            Color32 solid = color;
            Color32 clear = color;
            clear.a = 0;
            float inner = Mathf.Max(half - edgeSoftness, 0f);
            float outer = half + edgeSoftness;

            int start = vh.currentVertCount;
            vh.AddVert(a + na * outer, clear, Vector4.zero);
            vh.AddVert(a + na * inner, solid, Vector4.zero);
            vh.AddVert(a - na * inner, solid, Vector4.zero);
            vh.AddVert(a - na * outer, clear, Vector4.zero);
            vh.AddVert(b + nb * outer, clear, Vector4.zero);
            vh.AddVert(b + nb * inner, solid, Vector4.zero);
            vh.AddVert(b - nb * inner, solid, Vector4.zero);
            vh.AddVert(b - nb * outer, clear, Vector4.zero);

            for (int band = 0; band < 3; band++)
            {
                int a0 = start + band, a1 = start + band + 1;
                int b0 = start + 4 + band, b1 = start + 4 + band + 1;
                vh.AddTriangle(a0, b0, b1);
                vh.AddTriangle(a0, b1, a1);
            }
        }

        private void AddCap(VertexHelper vh, Vector2 center, float radius)
        {
            const int steps = 24;
            Color32 solid = color;
            int c = vh.currentVertCount;
            vh.AddVert(center, solid, Vector4.zero);
            for (int i = 0; i <= steps; i++)
            {
                float angle = i / (float)steps * Mathf.PI * 2f;
                vh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, solid, Vector4.zero);
            }
            for (int i = 0; i < steps; i++) vh.AddTriangle(c, c + 1 + i, c + 2 + i);
        }
    }
}
