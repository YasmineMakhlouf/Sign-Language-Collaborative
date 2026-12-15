using System;
using UnityEngine;

namespace SawtakBeidak.HandTracking
{
    /// <summary>
    /// MediaPipe Hand Landmarker, configured as both deployment packages require: hand_landmarker.task,
    /// VIDEO mode, up to 2 hands, detection/presence/tracking confidence 0.3. Shared by the Numbers and
    /// Alphabet recognizers; it knows nothing about either model.
    /// </summary>
    public interface IHandLandmarkDetector : IDisposable
    {
        bool IsReady { get; }
        string Problem { get; }

        /// <summary>
        /// Reads the camera texture, makes the upright SELFIE-orientation picture and runs MediaPipe on it.
        /// Fills <paramref name="output"/> (cleared first). Returns false only on an error (not when no hand is found).
        /// </summary>
        bool Detect(Texture camera, CameraFrameInfo info, double timeSeconds, HandLandmarkFrame output);
    }

    /// <summary>
    /// Optional face + pose tracking on the same frames as the hands (MediaPipe Face Landmarker and Pose Landmarker lite,
    /// VIDEO mode, 1 face / 1 pose, confidence 0.3), for models that check where the hand is on the face (Health).
    /// Off by default, so the Numbers and Alphabet models run exactly as before (hands only).
    /// </summary>
    public interface IFaceAndPoseTracking
    {
        bool SetFaceAndPoseTracking(bool on, out string problem);
        bool FaceAndPoseTrackingOn { get; }
    }

    /// <summary>
    /// Where the app gets a detector. The MediaPipe implementation lives in its own assembly that only compiles
    /// when the MediaPipe Unity Plugin package is installed, and registers itself here at startup. Without it
    /// <see cref="Create"/> returns null and the app says recognition isn't available.
    /// </summary>
    public static class HandLandmarkDetectors
    {
        public const string NotInstalledProblem = "The hand tracker (MediaPipe) isn't installed in this build.";

        private static Func<IHandLandmarkDetector> factory;

        public static bool IsAvailable => factory != null;

        public static void Register(Func<IHandLandmarkDetector> create) => factory = create;

        public static IHandLandmarkDetector Create() => factory?.Invoke();
    }
}
