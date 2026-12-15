using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Roadmap
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class RoadPath : MonoBehaviour
    {
        [SerializeField] private RectTransform pointsRoot;
        [SerializeField, Range(4, 32)] private int samplesPerSegment = 16;
        [SerializeField, Min(2f)] private float spacing = 6f;

        private readonly List<Vector2> controlPoints = new List<Vector2>();
        private readonly List<Vector2> samples = new List<Vector2>();
        private readonly List<RoadStroke> strokes = new List<RoadStroke>();
        private bool dirty = true;

        public IReadOnlyList<Vector2> Samples
        {
            get
            {
                if (dirty) Rebuild();
                return samples;
            }
        }

        internal void Register(RoadStroke stroke)
        {
            if (!strokes.Contains(stroke)) strokes.Add(stroke);
        }

        internal void Unregister(RoadStroke stroke) => strokes.Remove(stroke);

        private void OnEnable() => MarkDirty();

        private void OnValidate() => MarkDirty();

        private void Update()
        {
            if (PointsChanged()) MarkDirty();
        }

        private void MarkDirty()
        {
            dirty = true;
            for (int i = strokes.Count - 1; i >= 0; i--)
            {
                if (strokes[i] == null) strokes.RemoveAt(i);
                else strokes[i].SetVerticesDirty();
            }
        }

        private bool PointsChanged()
        {
            if (pointsRoot == null) return controlPoints.Count != 0;
            if (pointsRoot.childCount != controlPoints.Count) return true;
            for (int i = 0; i < pointsRoot.childCount; i++)
            {
                Vector2 p = transform.InverseTransformPoint(pointsRoot.GetChild(i).position);
                if ((p - controlPoints[i]).sqrMagnitude > 0.01f) return true;
            }
            return false;
        }

        private void Rebuild()
        {
            dirty = false;
            controlPoints.Clear();
            samples.Clear();
            if (pointsRoot == null) return;

            for (int i = 0; i < pointsRoot.childCount; i++)
            {
                var child = pointsRoot.GetChild(i);
                if (child.gameObject.activeInHierarchy)
                    controlPoints.Add(transform.InverseTransformPoint(child.position));
            }
            if (controlPoints.Count < 2) return;

            var dense = new List<Vector2>();
            for (int i = 0; i < controlPoints.Count - 1; i++)
            {
                Vector2 p0 = controlPoints[Mathf.Max(i - 1, 0)];
                Vector2 p1 = controlPoints[i];
                Vector2 p2 = controlPoints[i + 1];
                Vector2 p3 = controlPoints[Mathf.Min(i + 2, controlPoints.Count - 1)];
                for (int s = 0; s < samplesPerSegment; s++)
                    dense.Add(CatmullRom(p0, p1, p2, p3, s / (float)samplesPerSegment));
            }
            dense.Add(controlPoints[controlPoints.Count - 1]);

            samples.Add(dense[0]);
            float carried = 0f;
            for (int i = 1; i < dense.Count; i++)
            {
                Vector2 a = dense[i - 1];
                Vector2 b = dense[i];
                float length = Vector2.Distance(a, b);
                float t = spacing - carried;
                while (t <= length)
                {
                    samples.Add(Vector2.Lerp(a, b, t / length));
                    t += spacing;
                }
                carried = length - (t - spacing);
            }
            if ((samples[samples.Count - 1] - dense[dense.Count - 1]).sqrMagnitude > 0.01f)
                samples.Add(dense[dense.Count - 1]);
        }

        private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }
    }
}
