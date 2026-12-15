using Unity.Collections;

namespace SawtakBeidak.HandTracking
{
    /// <summary>
    /// Builds the hand tracker's input picture from a camera readback, without relying on MediaPipe's own rotation
    /// option (so the landmark coordinates are unambiguously pixels of the picture we hand over):
    ///
    ///   readback (RGBA32, row 0 = bottom, as Unity reads textures)
    ///   → undo videoVerticallyMirrored → rotate clockwise by videoRotationAngle (upright, like the preview)
    ///   → mirror horizontally unless the camera already mirrors (SELFIE orientation, as the models expect)
    ///   → RGB24, row 0 = top (MediaPipe's layout; the Python demos also gave MediaPipe RGB).
    ///
    /// The preview applies the same vertical fix and rotation (see DeviceCameraController), so the model input is
    /// always exactly the horizontal mirror of what is shown.
    /// </summary>
    public static class FrameTransform
    {
        public static void MapToModel(int x, int y, int width, int height, in CameraFrameInfo info, out int column, out int row)
        {
            if (info.VerticallyFlipped) y = height - 1 - y;

            int ux, uy, outW, outH;
            switch (info.RotationDegrees)
            {
                case 90: ux = y; uy = width - 1 - x; outW = height; outH = width; break;
                case 180: ux = width - 1 - x; uy = height - 1 - y; outW = width; outH = height; break;
                case 270: ux = height - 1 - y; uy = x; outW = height; outH = width; break;
                default: ux = x; uy = y; outW = width; outH = height; break;
            }

            column = info.FlipForModel ? outW - 1 - ux : ux;
            row = outH - 1 - uy;
        }

        public static void ToModelInputRgb(NativeArray<byte> rgba, int width, int height, in CameraFrameInfo info, NativeArray<byte> rgbOut)
        {
            var size = info.UprightSize(width, height);
            int outW = size.x;
            for (int y = 0; y < height; y++)
            {
                int srcRow = y * width * 4;
                for (int x = 0; x < width; x++)
                {
                    MapToModel(x, y, width, height, info, out int column, out int row);
                    int s = srcRow + x * 4;
                    int d = (row * outW + column) * 3;
                    rgbOut[d] = rgba[s];
                    rgbOut[d + 1] = rgba[s + 1];
                    rgbOut[d + 2] = rgba[s + 2];
                }
            }
        }
    }
}
