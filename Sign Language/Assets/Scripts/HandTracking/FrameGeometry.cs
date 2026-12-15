using UnityEngine;

namespace SawtakBeidak.HandTracking
{
    /// <summary>
    /// How a camera texture must be turned into the two pictures the app needs. The two are independent:
    ///
    ///  - The model input: upright, SELFIE (mirrored) orientation — what the recognizers were validated with.
    ///    Decided only by <see cref="SourceIsMirrored"/>, so it never depends on how the preview is drawn.
    ///  - The preview: upright; mirrored like a mirror for the front (selfie) camera, true view for a back camera
    ///    (<see cref="PreviewMirrored"/>).
    ///
    /// <see cref="SourceIsMirrored"/> says whether the camera already delivers a mirror picture. Phones deliver the
    /// true view; desktop webcams are decided per device by <see cref="CameraOrientation"/>.
    /// </summary>
    public readonly struct CameraFrameInfo
    {
        public readonly int RotationDegrees;
        public readonly bool VerticallyFlipped;
        /// <summary>True when the upright picture is already a mirror (selfie) view.</summary>
        public readonly bool SourceIsMirrored;
        /// <summary>True when the preview should look like a mirror (front / selfie camera).</summary>
        public readonly bool PreviewMirrored;

        public CameraFrameInfo(int rotationDegrees, bool verticallyFlipped, bool sourceIsMirrored, bool previewMirrored = false)
        {
            RotationDegrees = FrameGeometry.NormalizeRotation(rotationDegrees);
            VerticallyFlipped = verticallyFlipped;
            SourceIsMirrored = sourceIsMirrored;
            PreviewMirrored = previewMirrored;
        }

        public bool FlipForModel => !SourceIsMirrored;
        public bool FlipForDisplay => SourceIsMirrored != PreviewMirrored;

        public bool Sideways => RotationDegrees % 180 != 0;

        public Vector2Int UprightSize(int textureWidth, int textureHeight) =>
            Sideways ? new Vector2Int(textureHeight, textureWidth) : new Vector2Int(textureWidth, textureHeight);

        public override string ToString() =>
            $"rotation {RotationDegrees}°, vertically flipped {VerticallyFlipped}, source mirrored {SourceIsMirrored}, " +
            $"preview mirrored {PreviewMirrored} (preview flip {FlipForDisplay}, model flip {FlipForModel})";
    }

    public static class FrameGeometry
    {
        public static int NormalizeRotation(int degrees)
        {
            int d = ((degrees % 360) + 360) % 360;
            return Mathf.RoundToInt(d / 90f) % 4 * 90;
        }

        /// <summary>
        /// A model-input landmark (pixels, top-left origin, selfie frame) → normalized position in a NON-mirrored
        /// preview, (0,0) = bottom-left, (1,1) = top-right, ready for a RectTransform.
        /// </summary>
        public static Vector2 ToDisplay(float x, float y, int width, int height) => ToDisplay(x, y, width, height, false);

        /// <summary>
        /// Same, for a preview that is mirrored (<paramref name="previewMirrored"/>, the selfie camera) or not. The model
        /// picture is always the selfie view, so a mirrored preview shows it as is and a true-view preview flips it.
        /// </summary>
        public static Vector2 ToDisplay(float x, float y, int width, int height, bool previewMirrored)
        {
            if (width <= 1 || height <= 1) return new Vector2(0.5f, 0.5f);
            float shownX = previewMirrored ? x : width - 1 - x;
            return new Vector2(shownX / (width - 1), 1f - y / (height - 1));
        }
    }
}
