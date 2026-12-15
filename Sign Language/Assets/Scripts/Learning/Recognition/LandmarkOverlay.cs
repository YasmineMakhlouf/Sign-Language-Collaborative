using System.Collections.Generic;
using SawtakBeidak.HandTracking;
using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.Theming;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Learning.Recognition
{
    /// <summary>
    /// Draws the tracked hand points on top of the camera preview. Landmarks come from the selfie (mirrored)
    /// model-input frame; <see cref="FrameGeometry.ToDisplay"/> places them on the preview, which is mirrored for the
    /// front camera and the true view for a back camera, and which the camera sizes as <see cref="DeviceCameraController.DisplayedSize"/>.
    /// </summary>
    public sealed class LandmarkOverlay : MonoBehaviour
    {
        private static readonly int[,] Bones =
        {
            { 0, 1 }, { 1, 2 }, { 2, 3 }, { 3, 4 }, { 0, 5 }, { 5, 6 }, { 6, 7 }, { 7, 8 }, { 5, 9 }, { 9, 10 }, { 10, 11 },
            { 11, 12 }, { 9, 13 }, { 13, 14 }, { 14, 15 }, { 15, 16 }, { 13, 17 }, { 17, 18 }, { 18, 19 }, { 19, 20 }, { 0, 17 },
        };
        private static readonly Color[] HandColors = { new Color(1f, 0.78f, 0.1f), new Color(0.1f, 0.78f, 1f) };

        private DeviceCameraController cameraController;
        private RectTransform area;
        private readonly List<Image> dots = new List<Image>();
        private readonly List<Image> bones = new List<Image>();
        private readonly List<TMPro.TMP_Text> labels = new List<TMPro.TMP_Text>();
        private TMPro.TMP_FontAsset font;

        public bool ShowHandedness { get; set; }

        public static LandmarkOverlay Create(RectTransform viewport, DeviceCameraController cameraController, TMPro.TMP_FontAsset labelFont = null)
        {
            var go = new GameObject("LandmarkOverlay", typeof(RectTransform));
            go.transform.SetParent(viewport, false);
            var overlay = go.AddComponent<LandmarkOverlay>();
            overlay.cameraController = cameraController;
            overlay.area = (RectTransform)go.transform;
            overlay.area.anchorMin = overlay.area.anchorMax = new Vector2(0.5f, 0.5f);
            overlay.area.pivot = new Vector2(0.5f, 0.5f);
            overlay.font = labelFont;
            ThemedGraphic.Exclude(go);
            return overlay;
        }

        public void Clear()
        {
            foreach (var d in dots) d.enabled = false;
            foreach (var b in bones) b.enabled = false;
            foreach (var l in labels) l.enabled = false;
        }

        public void Show(HandLandmarkFrame frame, int[] usedHands)
        {
            Clear();
            if (frame == null || frame.Width <= 1 || cameraController == null) return;
            Vector2 size = cameraController.DisplayedSize;
            if (size.x <= 0f || size.y <= 0f) return;
            area.sizeDelta = size;
            area.anchoredPosition = Vector2.zero;

            int dot = 0, bone = 0;
            for (int h = 0; h < frame.Hands.Count; h++)
            {
                bool used = usedHands == null || System.Array.IndexOf(usedHands, h) >= 0;
                var color = HandColors[h % HandColors.Length];
                if (!used) color.a = 0.35f;
                var hand = frame.Hands[h];

                var points = new Vector2[HandLandmarkFrame.PointsPerHand];
                for (int j = 0; j < points.Length; j++)
                {
                    var n = FrameGeometry.ToDisplay(hand[3 * j], hand[3 * j + 1], frame.Width, frame.Height, cameraController != null && cameraController.PreviewMirrored);
                    points[j] = new Vector2((n.x - 0.5f) * size.x, (n.y - 0.5f) * size.y);
                }

                for (int b = 0; b < Bones.GetLength(0); b++)
                {
                    var line = Get(bones, ref bone, "Bone");
                    Vector2 a = points[Bones[b, 0]], c = points[Bones[b, 1]];
                    var rt = line.rectTransform;
                    rt.anchoredPosition = (a + c) * 0.5f;
                    rt.sizeDelta = new Vector2(Vector2.Distance(a, c), 4f);
                    rt.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(c.y - a.y, c.x - a.x) * Mathf.Rad2Deg);
                    line.color = new Color(1f, 1f, 1f, used ? 0.75f : 0.3f);
                }
                foreach (var p in points)
                {
                    var d = Get(dots, ref dot, "Point");
                    d.rectTransform.anchoredPosition = p;
                    d.rectTransform.sizeDelta = new Vector2(12f, 12f);
                    d.rectTransform.localEulerAngles = Vector3.zero;
                    d.color = color;
                }

                if (ShowHandedness && h < frame.Handedness.Count)
                {
                    while (labels.Count <= h) labels.Add(NewLabel());
                    var label = labels[h];
                    label.enabled = true;
                    label.text = frame.Handedness[h];
                    label.color = color;
                    label.rectTransform.anchoredPosition = points[0] + new Vector2(0f, -36f);
                }
            }
        }

        private Image Get(List<Image> pool, ref int used, string name)
        {
            if (used >= pool.Count)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(area, false);
                var image = go.GetComponent<Image>();
                image.raycastTarget = false;
                var rt = image.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                pool.Add(image);
            }
            var item = pool[used++];
            item.enabled = true;
            if (name == "Point") item.transform.SetAsLastSibling();
            return item;
        }

        private TMPro.TMP_Text NewLabel()
        {
            var go = new GameObject("Handedness", typeof(RectTransform));
            go.transform.SetParent(area, false);
            var text = go.AddComponent<TMPro.TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = 26f;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.raycastTarget = false;
            text.rectTransform.sizeDelta = new Vector2(160f, 40f);
            return text;
        }
    }
}
