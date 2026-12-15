using System.Collections.Generic;

namespace SawtakBeidak.HandTracking
{
    /// <summary>
    /// The hands MediaPipe found in one camera frame, in exactly the form both finalized recognizers expect:
    /// each hand is 63 floats = 21 × (x, y in PIXELS of the model-input frame, z as returned by MediaPipe), in
    /// MediaPipe's order. The model-input frame is the upright camera picture in SELFIE (mirrored) orientation,
    /// as the development webcam delivered it. The preview shows the non-mirrored view, so a point is drawn at
    /// x' = Width − 1 − x (see <see cref="FrameGeometry.ToDisplay"/>).
    /// </summary>
    public sealed class HandLandmarkFrame
    {
        public const int PointsPerHand = 21;
        public const int ValuesPerHand = PointsPerHand * 3;

        public readonly List<float[]> Hands = new List<float[]>(2);

        public readonly List<string> Handedness = new List<string>(2);

        public int Width;
        public int Height;

        public double TimeSeconds;

        public float DetectionMilliseconds;

        public const int FacePoints = 478;
        public const int PosePoints = 33;

        public readonly float[] Face = new float[FacePoints * 3];
        public bool HasFace;

        public readonly float[] Pose = new float[PosePoints * 4];
        public bool HasPose;

        public void Clear()
        {
            Hands.Clear();
            Handedness.Clear();
            Width = Height = 0;
            TimeSeconds = 0;
            DetectionMilliseconds = 0f;
            HasFace = HasPose = false;
        }
    }
}
