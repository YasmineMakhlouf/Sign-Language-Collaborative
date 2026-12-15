using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.SignUniverse
{
    public class UniverseLabels : MonoBehaviour
    {
        [SerializeField] private UniverseOrbit orbit;
        [SerializeField] private UniverseView view;
        [SerializeField, Tooltip("Parent of the labels; a child of the sphere.")] private Transform labelRoot;
        [SerializeField] private UniverseNameLabel labelPrefab;

        [Header("Budget")]
        [SerializeField, Tooltip("Most labels at once, fully zoomed in.")] private int budget = 150;
        [SerializeField, Tooltip("Labels at once, fully zoomed out.")] private int farBudget = 12;
        [SerializeField] private float selectInterval = 0.12f;

        [Header("Look")]
        [SerializeField, Tooltip("Label height on a 1920-pixel-tall screen.")] private float labelPixels = 44f;
        [SerializeField, Tooltip("World height of the text at scale 1 (TextMesh Pro font size / 10).")] private float textHeightAtUnitScale = 1f;
        [SerializeField, Tooltip("Labels float this much above the surface (× radius).")] private float lift = 1.035f;
        [SerializeField, Range(0f, 0.9f)] private float facingMin = 0.3f;

        private readonly LabelSelector selector = new LabelSelector();
        private readonly List<UniverseNameLabel> pool = new List<UniverseNameLabel>();
        private readonly Dictionary<int, UniverseNameLabel> bySlot = new Dictionary<int, UniverseNameLabel>();
        private readonly HashSet<int> selectedNow = new HashSet<int>();
        private readonly List<int> scratch = new List<int>();
        private readonly float[] mvp = new float[16];
        private UniverseStore store;
        private float nextSelect;
        private int lastVersion = -1;

        public int HighlightSlot { get; set; } = -1;
        public int ActiveLabels => bySlot.Count;
        public int PoolSize => pool.Count;
        public int CandidateCount => selector.CandidateCount;
        public float LastSelectMilliseconds { get; private set; }

        public void Bind(UniverseStore data)
        {
            store = data;
            ReleaseAll();
            nextSelect = 0f;
        }

        public void RequestReselect() => nextSelect = 0f;

        private void LateUpdate()
        {
            if (store == null || orbit == null || view == null || orbit.ViewCamera == null) return;
            var cam = orbit.ViewCamera;
            float now = Time.unscaledTime;
            if (now >= nextSelect || store.Version != lastVersion)
            {
                nextSelect = now + selectInterval;
                lastVersion = store.Version;
                Reselect(cam);
            }

            float dt = Time.unscaledDeltaTime;
            Vector3 camDir = orbit.CameraDirectionLocal();
            float tanHalf = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float px = labelPixels * view.PixelHeight / 1920f;
            Quaternion facingRotation = cam.transform.rotation;
            scratch.Clear();
            foreach (var pair in bySlot)
            {
                var label = pair.Value;
                int slot = pair.Key;
                if (!store.IsAlive(slot) || store.Generation(slot) != label.Generation) { scratch.Add(slot); continue; }
                label.Appear = Mathf.MoveTowards(label.Appear, label.Releasing ? 0f : 1f, dt * 4f);
                if (label.Releasing && label.Appear <= 0f) { scratch.Add(slot); continue; }
                var unit = new Vector3(store.X(slot), store.Y(slot), store.Z(slot));
                float facing = Vector3.Dot(unit, camDir);
                float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(facingMin - 0.1f, facingMin + 0.2f, facing));
                var t = label.transform;
                t.localPosition = unit * (orbit.Radius * lift);
                t.rotation = facingRotation;
                float distance = Vector3.Distance(cam.transform.position, t.position);
                float worldPerPixel = 2f * distance * tanHalf / Mathf.Max(1f, view.PixelHeight);
                float scale = px * worldPerPixel / Mathf.Max(0.01f, textHeightAtUnitScale) * (slot == HighlightSlot ? 1.25f : 1f);
                t.localScale = new Vector3(scale, scale, scale);
                label.SetHighlighted(slot == HighlightSlot);
                label.SetAlpha(label.Appear * fade);
            }
            foreach (int slot in scratch)
            {
                bySlot[slot].Release();
                bySlot.Remove(slot);
            }
        }

        public int Pick(Vector2 viewPixels)
        {
            if (store == null || orbit == null || orbit.ViewCamera == null) return -1;
            var cam = orbit.ViewCamera;
            float px = labelPixels * view.PixelHeight / 1920f;
            float extra = Mathf.Max(12f, px * 0.3f);
            int best = -1;
            float bestD = float.MaxValue;
            foreach (var pair in bySlot)
            {
                var label = pair.Value;
                if (label.Releasing || label.Appear < 0.3f) continue;
                Vector3 s = cam.WorldToScreenPoint(label.transform.position);
                if (s.z <= 0f) continue;
                string text = store.ShapedName(pair.Key);
                float scale = pair.Key == HighlightSlot ? 1.25f : 1f;
                float halfW = ((text != null ? text.Length : 0) * px * 0.5f + px * 0.7f) * 0.5f * scale + extra;
                float halfH = px * 0.5f * scale + extra;
                float dx = Mathf.Abs(viewPixels.x - s.x), dy = Mathf.Abs(viewPixels.y - s.y);
                if (dx > halfW || dy > halfH) continue;
                float d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = pair.Key; }
            }
            return best;
        }

        private void Reselect(Camera cam)
        {
            float started = Time.realtimeSinceStartup;
            float zoom = orbit.ZoomT;
            selector.Budget = Mathf.Max(1, Mathf.RoundToInt(Mathf.Lerp(farBudget, budget, Mathf.Pow(zoom, 1.2f))));
            selector.FacingMin = facingMin;
            float px = labelPixels * view.PixelHeight / 1920f;
            selector.LabelPixels = px;
            selector.CharPixels = px * 0.5f;
            selector.MarkerPixels = px * 0.7f;
            selector.CellPixels = Mathf.Max(8f, px * 0.35f);

            var model = orbit.Sphere.localToWorldMatrix * Matrix4x4.Scale(Vector3.one * (orbit.Radius * lift));
            var m = cam.projectionMatrix * cam.worldToCameraMatrix * model;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    mvp[r * 4 + c] = m[r, c];
            var dir = orbit.CameraDirectionLocal();
            int count = selector.Select(store, mvp, dir.x, dir.y, dir.z, view.PixelWidth, view.PixelHeight, HighlightSlot);

            selectedNow.Clear();
            for (int k = 0; k < count; k++) selectedNow.Add(selector.Selected[k]);
            foreach (var pair in bySlot)
            {
                bool keep = selectedNow.Contains(pair.Key) && store.Generation(pair.Key) == pair.Value.Generation;
                pair.Value.Releasing = !keep;
            }
            for (int k = 0; k < count; k++)
            {
                int slot = selector.Selected[k];
                if (bySlot.TryGetValue(slot, out var existing))
                {
                    if (existing.Generation == store.Generation(slot)) continue;
                    existing.Release();
                    bySlot.Remove(slot);
                }
                var label = Acquire();
                if (label == null) break;
                label.Assign(slot, store.Generation(slot), store.ShapedName(slot), store.IsMine(slot), store.IsCurated(slot));
                label.transform.localPosition = new Vector3(store.X(slot), store.Y(slot), store.Z(slot)) * (orbit.Radius * lift);
                label.SetAlpha(0f);
                bySlot[slot] = label;
            }
            LastSelectMilliseconds = (Time.realtimeSinceStartup - started) * 1000f;
        }

        private UniverseNameLabel Acquire()
        {
            foreach (var label in pool)
                if (!label.gameObject.activeSelf && label.Slot < 0) return label;
            if (pool.Count >= budget + 32 || labelPrefab == null) return null;
            var created = Instantiate(labelPrefab, labelRoot != null ? labelRoot : orbit.Sphere, false);
            created.name = "NameLabel" + pool.Count;
            created.Release();
            pool.Add(created);
            return created;
        }

        private void ReleaseAll()
        {
            foreach (var label in bySlot.Values) label.Release();
            bySlot.Clear();
        }
    }
}
