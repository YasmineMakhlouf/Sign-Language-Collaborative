using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Core
{
    public static class Ease
    {
        public static float OutCubic(float t)
        {
            t = 1f - Mathf.Clamp01(t);
            return 1f - t * t * t;
        }

        public static float OutBack(float t, float overshoot = 1.2f)
        {
            t = Mathf.Clamp01(t) - 1f;
            return 1f + (overshoot + 1f) * t * t * t + overshoot * t * t;
        }
    }

    public static class UIMotion
    {
        private const float MaxStep = 1f / 30f;

        public static IEnumerator Tween(float duration, Action<float> step)
        {
            if (duration <= 0f)
            {
                step(1f);
                yield break;
            }
            step(0f);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                yield return null;
                elapsed += Mathf.Min(Time.unscaledDeltaTime, MaxStep);
                step(Mathf.Clamp01(elapsed / duration));
            }
        }

        public static CanvasGroup GroupOf(Component component)
        {
            var group = component.GetComponent<CanvasGroup>();
            return group != null ? group : component.gameObject.AddComponent<CanvasGroup>();
        }
    }

    public sealed class MotionTarget
    {
        private readonly List<RectTransform> rects = new List<RectTransform>();
        private readonly List<Vector2> homes = new List<Vector2>();
        private readonly List<CanvasGroup> groups = new List<CanvasGroup>();

        public MotionTarget(IEnumerable<RectTransform> rects, IEnumerable<CanvasGroup> groups = null)
        {
            if (rects != null)
                foreach (var rect in rects)
                {
                    if (rect == null) continue;
                    this.rects.Add(rect);
                    homes.Add(rect.anchoredPosition);
                }
            if (groups != null)
                foreach (var group in groups)
                    if (group != null) this.groups.Add(group);
        }

        public void Set(float offsetX, float alpha)
        {
            for (int i = 0; i < rects.Count; i++)
                if (rects[i] != null) rects[i].anchoredPosition = homes[i] + new Vector2(offsetX, 0f);
            foreach (var group in groups)
                if (group != null) group.alpha = alpha;
        }

        public void Restore() => Set(0f, 1f);
    }
}
