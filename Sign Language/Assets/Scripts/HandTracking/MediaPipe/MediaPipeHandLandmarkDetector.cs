using System;
using System.Diagnostics;
using Mediapipe;
using Mediapipe.Tasks.Vision.FaceLandmarker;
using Mediapipe.Tasks.Vision.HandLandmarker;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using Unity.Collections;
using UnityEngine;
using Debug = UnityEngine.Debug;
using TaskBaseOptions = Mediapipe.Tasks.Core.BaseOptions;
using TaskRunningMode = Mediapipe.Tasks.Vision.Core.RunningMode;

namespace SawtakBeidak.HandTracking.MediaPipe
{
    /// <summary>
    /// MediaPipe Hand Landmarker (MediaPipe Unity Plugin 0.16.3) configured exactly like both deployment packages and
    /// the Python demos: hand_landmarker.task, VIDEO mode, up to 2 hands, detection/presence/tracking confidence
    /// 0.3, CPU, RGB input. This assembly only compiles when the plugin package is installed (see the .asmdef's
    /// version define) and registers itself with <see cref="HandLandmarkDetectors"/> at startup.
    /// </summary>
    public sealed class MediaPipeHandLandmarkDetector : IHandLandmarkDetector, IFaceAndPoseTracking
    {
        public const string ModelResource = "Recognition/hand_landmarker";
        public const string FaceModelResource = "Recognition/face_landmarker";
        public const string PoseModelResource = "Recognition/pose_landmarker_lite";
        public const int MaxHands = 2;
        public const float Confidence = 0.3f;

        private HandLandmarker landmarker;
        private HandLandmarkerResult result;
        private FaceLandmarker faceLandmarker;
        private FaceLandmarkerResult faceResult;
        private PoseLandmarker poseLandmarker;
        private PoseLandmarkerResult poseResult;
        private RenderTexture readTarget;
        private Texture2D readback;
        private NativeArray<byte> rgb;
        private long lastTimestampMs = -1;
        private readonly Stopwatch watch = new Stopwatch();

        public bool IsReady => landmarker != null;
        public string Problem { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register() => HandLandmarkDetectors.Register(() => new MediaPipeHandLandmarkDetector());

        public MediaPipeHandLandmarkDetector()
        {
            var model = Resources.Load<TextAsset>(ModelResource);
            if (model == null)
            {
                Problem = "The hand tracking model (Resources/" + ModelResource + ".bytes) is missing.";
                Debug.LogError("[HandTracking] " + Problem);
                return;
            }
            try
            {
                var options = new HandLandmarkerOptions(
                    new TaskBaseOptions(TaskBaseOptions.Delegate.CPU, modelAssetBuffer: model.bytes),
                    TaskRunningMode.VIDEO,
                    numHands: MaxHands,
                    minHandDetectionConfidence: Confidence,
                    minHandPresenceConfidence: Confidence,
                    minTrackingConfidence: Confidence);
                landmarker = HandLandmarker.CreateFromOptions(options);
                result = HandLandmarkerResult.Alloc(MaxHands);
            }
            catch (Exception e)
            {
                landmarker = null;
                Problem = "The hand tracker couldn't start: " + e.Message;
                Debug.LogException(e);
            }
            finally
            {
                Resources.UnloadAsset(model);
            }
        }

        public bool FaceAndPoseTrackingOn => faceLandmarker != null && poseLandmarker != null;

        public bool SetFaceAndPoseTracking(bool on, out string problem)
        {
            problem = null;
            if (!on) { CloseFaceAndPose(); return true; }
            if (FaceAndPoseTrackingOn) return true;
            var faceModel = Resources.Load<TextAsset>(FaceModelResource);
            var poseModel = Resources.Load<TextAsset>(PoseModelResource);
            try
            {
                if (faceModel == null || poseModel == null)
                {
                    problem = "The face tracking models (Resources/" + FaceModelResource + ".bytes, " + PoseModelResource + ".bytes) are missing.";
                    Debug.LogError("[HandTracking] " + problem);
                    return false;
                }
                // health_position.landmarkers(): VIDEO mode, 1 face / 1 pose, detection / presence / tracking confidence 0.3.
                faceLandmarker = FaceLandmarker.CreateFromOptions(new FaceLandmarkerOptions(
                    new TaskBaseOptions(TaskBaseOptions.Delegate.CPU, modelAssetBuffer: faceModel.bytes), TaskRunningMode.VIDEO,
                    numFaces: 1, minFaceDetectionConfidence: Confidence, minFacePresenceConfidence: Confidence,
                    minTrackingConfidence: Confidence));
                faceResult = FaceLandmarkerResult.Alloc(1);
                poseLandmarker = PoseLandmarker.CreateFromOptions(new PoseLandmarkerOptions(
                    new TaskBaseOptions(TaskBaseOptions.Delegate.CPU, modelAssetBuffer: poseModel.bytes), TaskRunningMode.VIDEO,
                    numPoses: 1, minPoseDetectionConfidence: Confidence, minPosePresenceConfidence: Confidence,
                    minTrackingConfidence: Confidence));
                poseResult = PoseLandmarkerResult.Alloc(1);
                return true;
            }
            catch (Exception e)
            {
                CloseFaceAndPose();
                problem = "Face tracking couldn't start: " + e.Message;
                Debug.LogException(e);
                return false;
            }
            finally
            {
                if (faceModel != null) Resources.UnloadAsset(faceModel);
                if (poseModel != null) Resources.UnloadAsset(poseModel);
            }
        }

        private bool loggedFacePoseError;

        private void LogOnce(Exception e)
        {
            if (loggedFacePoseError) return;
            loggedFacePoseError = true;
            Debug.LogException(e);
        }

        private void CloseFaceAndPose()
        {
            try { faceLandmarker?.Close(); } catch (Exception e) { Debug.LogException(e); }
            try { poseLandmarker?.Close(); } catch (Exception e) { Debug.LogException(e); }
            faceLandmarker = null;
            poseLandmarker = null;
        }

        public bool Detect(Texture camera, CameraFrameInfo info, double timeSeconds, HandLandmarkFrame output)
        {
            output.Clear();
            if (!IsReady || camera == null || camera.width <= 16 || camera.height <= 16) return false;

            watch.Restart();
            int w = camera.width, h = camera.height;
            EnsureBuffers(w, h, info);

            Graphics.Blit(camera, readTarget);
            var previous = RenderTexture.active;
            RenderTexture.active = readTarget;
            readback.ReadPixels(new UnityEngine.Rect(0, 0, w, h), 0, 0, false);
            RenderTexture.active = previous;

            var size = info.UprightSize(w, h);
            FrameTransform.ToModelInputRgb(readback.GetRawTextureData<byte>(), w, h, info, rgb);

            long timestampMs = Math.Max((long)(timeSeconds * 1000.0), lastTimestampMs + 1);
            lastTimestampMs = timestampMs;

            try
            {
                using (var image = new Image(ImageFormat.Types.Format.Srgb, size.x, size.y, size.x * 3, rgb))
                {
                    if (landmarker.TryDetectForVideo(image, timestampMs, null, ref result) && result.handLandmarks != null)
                        Copy(result, size.x, size.y, output);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                output.Clear();
                return false;
            }

            // Same picture and timestamp for the face and the pose (Health only). Each landmarker gets its OWN Image of
            // the same pixels: a task takes over the Image it is given (it is disposed afterwards), so one Image can't be
            // shared. A face / pose failure never discards the hands of this frame.
            if (faceLandmarker != null)
            {
                try
                {
                    using (var image = new Image(ImageFormat.Types.Format.Srgb, size.x, size.y, size.x * 3, rgb))
                        if (faceLandmarker.TryDetectForVideo(image, timestampMs, null, ref faceResult)
                            && faceResult.faceLandmarks != null && faceResult.faceLandmarks.Count > 0)
                            output.HasFace = CopyFace(faceResult.faceLandmarks[0].landmarks, size.x, size.y, output.Face);
                }
                catch (Exception e) { output.HasFace = false; LogOnce(e); }
            }
            if (poseLandmarker != null)
            {
                try
                {
                    using (var image = new Image(ImageFormat.Types.Format.Srgb, size.x, size.y, size.x * 3, rgb))
                        if (poseLandmarker.TryDetectForVideo(image, timestampMs, null, ref poseResult)
                            && poseResult.poseLandmarks != null && poseResult.poseLandmarks.Count > 0)
                            output.HasPose = CopyPose(poseResult.poseLandmarks[0].landmarks, size.x, size.y, output.Pose);
                }
                catch (Exception e) { output.HasPose = false; LogOnce(e); }
            }

            output.Width = size.x;
            output.Height = size.y;
            output.TimeSeconds = timeSeconds;
            output.DetectionMilliseconds = (float)watch.Elapsed.TotalMilliseconds;
            return true;
        }

        /// <summary>Normalized landmarks → pixels of the model-input frame (x·W, y·H, z as returned), MediaPipe order.</summary>
        private static void Copy(HandLandmarkerResult source, int width, int height, HandLandmarkFrame output)
        {
            for (int i = 0; i < source.handLandmarks.Count; i++)
            {
                var points = source.handLandmarks[i].landmarks;
                if (points == null || points.Count != HandLandmarkFrame.PointsPerHand) continue;
                var hand = new float[HandLandmarkFrame.ValuesPerHand];
                for (int j = 0; j < HandLandmarkFrame.PointsPerHand; j++)
                {
                    hand[3 * j] = points[j].x * width;
                    hand[3 * j + 1] = points[j].y * height;
                    hand[3 * j + 2] = points[j].z;
                }
                output.Hands.Add(hand);

                string label = null;
                if (source.handedness != null && i < source.handedness.Count)
                {
                    var categories = source.handedness[i].categories;
                    if (categories != null && categories.Count > 0) label = categories[0].categoryName;
                }
                output.Handedness.Add(label ?? "?");
            }
        }

        private static bool CopyFace(System.Collections.Generic.IList<Mediapipe.Tasks.Components.Containers.NormalizedLandmark> points,
                                     int width, int height, float[] face)
        {
            if (points == null || points.Count < HandLandmarkFrame.FacePoints) return false;
            for (int j = 0; j < HandLandmarkFrame.FacePoints; j++)
            {
                face[3 * j] = points[j].x * width;
                face[3 * j + 1] = points[j].y * height;
                face[3 * j + 2] = points[j].z * width;
            }
            return true;
        }

        private static bool CopyPose(System.Collections.Generic.IList<Mediapipe.Tasks.Components.Containers.NormalizedLandmark> points,
                                     int width, int height, float[] pose)
        {
            if (points == null || points.Count < HandLandmarkFrame.PosePoints) return false;
            for (int j = 0; j < HandLandmarkFrame.PosePoints; j++)
            {
                pose[4 * j] = points[j].x * width;
                pose[4 * j + 1] = points[j].y * height;
                pose[4 * j + 2] = points[j].z * width;
                pose[4 * j + 3] = points[j].visibility ?? 0f;
            }
            return true;
        }

        private void EnsureBuffers(int w, int h, CameraFrameInfo info)
        {
            if (readTarget == null || readTarget.width != w || readTarget.height != h)
            {
                if (readTarget != null) { readTarget.Release(); UnityEngine.Object.Destroy(readTarget); }
                if (readback != null) UnityEngine.Object.Destroy(readback);
                readTarget = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = "HandTrackingRead" };
                readback = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "HandTrackingReadback" };
            }
            int needed = w * h * 3;
            if (!rgb.IsCreated || rgb.Length != needed)
            {
                if (rgb.IsCreated) rgb.Dispose();
                rgb = new NativeArray<byte>(needed, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            }
        }

        public void Dispose()
        {
            try { landmarker?.Close(); }
            catch (Exception e) { Debug.LogException(e); }
            landmarker = null;
            CloseFaceAndPose();
            if (readTarget != null) { readTarget.Release(); UnityEngine.Object.Destroy(readTarget); readTarget = null; }
            if (readback != null) { UnityEngine.Object.Destroy(readback); readback = null; }
            if (rgb.IsCreated) rgb.Dispose();
        }
    }
}
