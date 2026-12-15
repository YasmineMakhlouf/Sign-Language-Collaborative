using System;
using SawtakBeidak.HandTracking;
using UnityEngine;

namespace SawtakBeidak.Learning.Recognition
{
    /// <summary>
    /// Camera frame → shared MediaPipe hand tracker → the ONE model the current lesson needs.
    /// Plain object: the owner calls <see cref="Step"/> when the camera has a new frame and disposes the session
    /// when leaving (that closes MediaPipe and frees the model).
    /// </summary>
    public sealed class SignRecognitionSession : IDisposable
    {
        private IHandLandmarkDetector detector;
        private ISignModel model;
        private readonly System.Collections.Generic.Dictionary<string, ISignModel> loaded =
            new System.Collections.Generic.Dictionary<string, ISignModel>();
        private double lastStepTime = -1;
        private float smoothedFps;
        private float smoothedTotalMs;

        public HandLandmarkFrame LastFrame { get; } = new HandLandmarkFrame();
        public SignRecognitionResult LastResult { get; private set; } = SignRecognitionResult.Collecting;
        public ISignModel Model => model;
        public string ModelKey => model?.Key;
        public bool IsReady => detector != null && detector.IsReady && model != null;
        public string Problem { get; private set; }

        public float ProcessedFps => smoothedFps;
        public float FrameMilliseconds => smoothedTotalMs;
        public float DetectionMilliseconds => LastFrame.DetectionMilliseconds;

        public static SignRecognitionSession Create(string modelKey)
        {
            var session = new SignRecognitionSession();
            session.Start(modelKey);
            return session;
        }

        private void Start(string modelKey)
        {
            model = SignModelLoader.Load(modelKey, out string modelProblem);
            if (model != null) loaded[modelKey] = model;
            if (model == null)
            {
                Problem = modelProblem;
                return;
            }

            if (!HandLandmarkDetectors.IsAvailable)
            {
                Problem = HandLandmarkDetectors.NotInstalledProblem;
                Debug.LogWarning("[Recognition] " + Problem);
                return;
            }
            detector = HandLandmarkDetectors.Create();
            if (detector == null || !detector.IsReady)
            {
                Problem = detector?.Problem ?? HandLandmarkDetectors.NotInstalledProblem;
                Debug.LogWarning("[Recognition] Hand tracker not ready: " + Problem);
                return;
            }
            ApplyFaceTracking();
        }

        private void ApplyFaceTracking()
        {
            if (detector == null || !detector.IsReady || model == null) return;
            bool want = model.UsesFaceAndPose;
            if (!(detector is IFaceAndPoseTracking tracking))
            {
                if (!want) return;
                model = null;
                Problem = "Face tracking isn't available in this build.";
                Debug.LogWarning("[Recognition] " + Problem);
                return;
            }
            if (tracking.FaceAndPoseTrackingOn == want) return;
            if (!tracking.SetFaceAndPoseTracking(want, out string problem))
            {
                model = null;
                Problem = problem;
                Debug.LogWarning("[Recognition] " + problem);
            }
        }

        public bool SwitchModel(string modelKey)
        {
            if (model != null && model.Key == modelKey) return true;
            model = null;
            string problem = null;
            if (!loaded.TryGetValue(modelKey, out var next))
            {
                next = SignModelLoader.Load(modelKey, out problem);
                if (next != null) loaded[modelKey] = next;
            }
            next?.Reset();
            model = next;
            Problem = next == null ? problem : (detector == null || !detector.IsReady ? Problem : null);
            ApplyFaceTracking();
            LastResult = SignRecognitionResult.Collecting;
            return model != null;
        }

        public void Reset()
        {
            model?.Reset();
            LastResult = SignRecognitionResult.Collecting;
        }

        public SignRecognitionResult Step(Texture cameraFrame, CameraFrameInfo info)
        {
            if (!IsReady || cameraFrame == null) return LastResult;
            double now = Time.realtimeSinceStartupAsDouble;
            if (!detector.Detect(cameraFrame, info, now, LastFrame)) return LastResult;

            LastResult = model.Process(LastFrame);

            double done = Time.realtimeSinceStartupAsDouble;
            float total = (float)((done - now) * 1000.0);
            smoothedTotalMs = smoothedTotalMs <= 0f ? total : Mathf.Lerp(smoothedTotalMs, total, 0.1f);
            if (lastStepTime > 0)
            {
                float fps = (float)(1.0 / Math.Max(1e-3, now - lastStepTime));
                smoothedFps = smoothedFps <= 0f ? fps : Mathf.Lerp(smoothedFps, fps, 0.1f);
            }
            lastStepTime = now;
            return LastResult;
        }

        public void Dispose()
        {
            detector?.Dispose();
            detector = null;
            model = null;
            loaded.Clear();
        }
    }
}
