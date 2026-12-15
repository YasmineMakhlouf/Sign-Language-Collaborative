using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Localization
{
    public interface ILayoutDirectionAware { }

    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public class RtlMirror : MonoBehaviour
    {
        private static readonly HashSet<string> FlipNames = new HashSet<string>
        {
            "Chevron", "ChevronLeft", "ChevronRight", "Arrow", "BackIcon", "BackArrow",
        };

        private static readonly HashSet<string> KeepTypeNames = new HashSet<string>
        {
            "ToggleSwitch", "DeviceCameraController", "ProgressBarView", "CircularProgressView", "WeeklyActivityChart",
            "ActivityHeatmap", "LandmarkOverlay", "CharacterViewInput", "RtlKeep", "AdminBarChart", "UniverseView",
            "UniverseTouchSurface", "RoadPath", "RoadStroke",
        };

        private sealed class RectState
        {
            public RectTransform rect;
            public Vector2 anchorMin, anchorMax, pivot, position;
            public Vector3 scale;
            public bool move, flip;
        }

        private sealed class GroupState
        {
            public HorizontalOrVerticalLayoutGroup group;
            public bool reverse;
            public TextAnchor alignment;
            public int left, right;
        }

        private readonly List<RectState> rects = new List<RectState>();
        private readonly List<GroupState> groups = new List<GroupState>();
        private readonly HashSet<int> seen = new HashSet<int>();
        private readonly HashSet<int> kept = new HashSet<int>();
        private readonly List<Transform> buffer = new List<Transform>();
        private bool captured, subscribed, mirrored, disabled;
        private float nextScan;

        private void Awake()
        {
            Capture();
            if (!disabled && !subscribed) { Loc.Changed += Apply; subscribed = true; }
        }

        public void Capture()
        {
            if (captured || disabled) { Apply(); return; }
            if (GetComponent<ILayoutDirectionAware>() != null) { disabled = true; return; }
            seen.Add(transform.GetInstanceID());
            AddGroup(transform);
            foreach (Transform child in transform) Walk(child);
            captured = true;
            Apply();
        }

        private void OnDestroy()
        {
            if (subscribed) { Loc.Changed -= Apply; subscribed = false; }
        }

        private void LateUpdate()
        {
            if (disabled || !captured || Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.25f;
            Rescan();
        }

        private void OnTransformChildrenChanged() { if (captured && !disabled) Rescan(); }

        public void Rescan()
        {
            buffer.Clear();
            GetComponentsInChildren(true, buffer);
            int rectStart = rects.Count, groupStart = groups.Count;
            foreach (var t in buffer)
            {
                if (t == transform || !seen.Add(t.GetInstanceID())) continue;
                if (IsTextSubMesh(t)) continue;
                if (InsideKept(t)) { kept.Add(t.GetInstanceID()); continue; }
                AddRect(t);
                if (Keeps(t)) kept.Add(t.GetInstanceID());
                else AddGroup(t);
                var text = t.GetComponent<TMPro.TMP_Text>();
                if (text != null) LocalizationRuntime.Attach(text);
            }
            if (mirrored && (rects.Count > rectStart || groups.Count > groupStart)) ApplyFrom(rectStart, groupStart);
        }

        private bool InsideKept(Transform t)
        {
            for (var p = t.parent; p != null && p != transform; p = p.parent)
                if (kept.Contains(p.GetInstanceID())) return true;
            return false;
        }

        private void Walk(Transform t)
        {
            seen.Add(t.GetInstanceID());
            if (IsTextSubMesh(t)) return;
            AddRect(t);
            if (Keeps(t))
            {
                kept.Add(t.GetInstanceID());
                MarkSeen(t);
                return;
            }
            AddGroup(t);
            foreach (Transform child in t) Walk(child);
        }

        private void MarkSeen(Transform t)
        {
            foreach (Transform child in t)
            {
                seen.Add(child.GetInstanceID());
                MarkSeen(child);
            }
        }

        /// <summary>
        /// TextMesh Pro creates these children at runtime to draw glyphs from a second atlas texture or a fallback font,
        /// and keeps their pivot equal to the text's own pivot. Mirroring one moves those glyphs away from the rest of the
        /// text by up to the label's width, which shows as missing, detached or misplaced letters.
        /// </summary>
        private static bool IsTextSubMesh(Transform t) =>
            t.GetComponent<TMP_SubMeshUI>() != null || t.GetComponent<TMP_SubMesh>() != null;

        private static bool Keeps(Transform t)
        {
            if (t.GetComponent<RawImage>() != null || t.GetComponent<Slider>() != null || t.GetComponent<Scrollbar>() != null) return true;
            if (t.GetComponent<RtlMirror>() != null || t.GetComponent<ILayoutDirectionAware>() != null) return true;
            foreach (var component in t.GetComponents<MonoBehaviour>())
                if (component != null && KeepTypeNames.Contains(component.GetType().Name)) return true;
            var scroll = t.GetComponent<ScrollRect>();
            if (scroll != null && scroll.content != null)
                foreach (var component in scroll.content.GetComponentsInChildren<MonoBehaviour>(true))
                    if (component != null && component.GetType().Name == "RoadPath") return true;
            return false;
        }

        private static bool IsFlipped(Transform t) =>
            FlipNames.Contains(t.name)
            || (t.name == "Icon" && t.parent != null && t.parent.name.IndexOf("Back", System.StringComparison.Ordinal) >= 0);

        private void AddRect(Transform t)
        {
            if (!(t is RectTransform rect)) return;
            bool flip = IsFlipped(t);
            var parentGroup = t.parent != null ? t.parent.GetComponent<LayoutGroup>() : null;
            var element = t.GetComponent<LayoutElement>();
            bool placedByLayout = parentGroup != null && parentGroup.enabled && (element == null || !element.ignoreLayout);
            var scroll = t.parent != null && t.parent.parent != null ? t.parent.parent.GetComponent<ScrollRect>() : null;
            bool scrolled = scroll != null && scroll.content == rect;
            bool move = !placedByLayout && !scrolled;
            if (!move && !flip) return;
            rects.Add(new RectState
            {
                rect = rect,
                anchorMin = rect.anchorMin,
                anchorMax = rect.anchorMax,
                pivot = rect.pivot,
                position = rect.anchoredPosition,
                scale = rect.localScale,
                move = move,
                flip = flip,
            });
        }

        private void AddGroup(Transform t)
        {
            var group = t.GetComponent<HorizontalOrVerticalLayoutGroup>();
            if (group == null) return;
            groups.Add(new GroupState
            {
                group = group,
                reverse = group.reverseArrangement,
                alignment = group.childAlignment,
                left = group.padding.left,
                right = group.padding.right,
            });
        }

        public void Apply()
        {
            if (!captured || disabled) return;
            bool rtl = Loc.IsRtl;
            if (rtl == mirrored) return;
            mirrored = rtl;
            ApplyFrom(0, 0);
        }

        private void ApplyFrom(int rectStart, int groupStart)
        {
            bool rtl = mirrored;
            for (int i = rectStart; i < rects.Count; i++)
            {
                var s = rects[i];
                var r = s.rect;
                if (r == null) continue;
                if (s.move)
                {
                    r.anchorMin = new Vector2(rtl ? 1f - s.anchorMax.x : s.anchorMin.x, r.anchorMin.y);
                    r.anchorMax = new Vector2(rtl ? 1f - s.anchorMin.x : s.anchorMax.x, r.anchorMax.y);
                    r.pivot = new Vector2(rtl ? 1f - s.pivot.x : s.pivot.x, r.pivot.y);
                    r.anchoredPosition = new Vector2(rtl ? -s.position.x : s.position.x, r.anchoredPosition.y);
                }
                if (s.flip)
                {
                    var scale = r.localScale;
                    r.localScale = new Vector3(rtl ? -Mathf.Abs(s.scale.x) : s.scale.x, scale.y, scale.z);
                }
            }

            for (int i = groupStart; i < groups.Count; i++)
            {
                var g = groups[i];
                if (g.group == null) continue;
                if (g.group is HorizontalLayoutGroup) g.group.reverseArrangement = rtl ? !g.reverse : g.reverse;
                g.group.childAlignment = rtl ? Mirror(g.alignment) : g.alignment;
                g.group.padding.left = rtl ? g.right : g.left;
                g.group.padding.right = rtl ? g.left : g.right;
            }

            if (transform is RectTransform root) LayoutRebuilder.MarkLayoutForRebuild(root);
        }

        public static TextAnchor Mirror(TextAnchor a)
        {
            switch (a)
            {
                case TextAnchor.UpperLeft: return TextAnchor.UpperRight;
                case TextAnchor.UpperRight: return TextAnchor.UpperLeft;
                case TextAnchor.MiddleLeft: return TextAnchor.MiddleRight;
                case TextAnchor.MiddleRight: return TextAnchor.MiddleLeft;
                case TextAnchor.LowerLeft: return TextAnchor.LowerRight;
                case TextAnchor.LowerRight: return TextAnchor.LowerLeft;
                default: return a;
            }
        }
    }
}
