using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;

namespace SawtakBeidak.Learning.Recognition.Dev
{
    public sealed class RecognitionTestHarness : MonoBehaviour
    {
        private DeviceCameraController cameraController;
        private SignRecognitionSession session;
        private LandmarkOverlay overlay;
        private TMP_Text resultLabel;
        private TMP_Text diagnosticsLabel;
        private TMP_Text cameraButtonLabel;
        private string modelKey = RecognitionModelKeys.Numbers;
        private TMP_FontAsset font;

        private void Start()
        {
            font = AppUiStyle.Load()?.bodyFont;
            BuildUi();
            if (!Application.isEditor && !Debug.isDebugBuild)
            {
                resultLabel.text = "Development builds only.";
                enabled = false;
                return;
            }
            UseModel(modelKey);
        }

        private void UseModel(string key)
        {
            modelKey = key;
            if (session == null) session = SignRecognitionSession.Create(key);
            else session.SwitchModel(key);
            session.Reset();
            overlay?.Clear();
            resultLabel.text = session.Problem ?? $"{key}: start the camera";
        }

        private void Update()
        {
            if (session == null || cameraController == null) return;
            if (cameraController.State == DeviceCameraState.Running && session.IsReady && cameraController.HasNewFrame)
            {
                var r = session.Step(cameraController.Frame, cameraController.FrameInfo);
                overlay.Show(session.LastFrame, r.UsedHands);
                resultLabel.text = r.Status switch
                {
                    SignRecognitionStatus.Recognized => r.Label,
                    SignRecognitionStatus.Unknown => "Unknown",
                    SignRecognitionStatus.NoHand => "No hand detected",
                    SignRecognitionStatus.Uncertain => "Not sure – hold still",
                    _ => "…",
                };
                var f = session.LastFrame;
                diagnosticsLabel.text =
                    $"model {session.ModelKey} {session.Model?.Version} | status {r.Status} ({r.Reason})\n" +
                    $"top {r.ModelTopForDiagnostics ?? "-"}  conf {r.Confidence:0.00}  frames {r.CheckedFrames} failed {r.FailedFrames}\n" +
                    $"hands {f.Hands.Count} [{string.Join(", ", f.Handedness)}] used [{string.Join(", ", r.UsedHands ?? new int[0])}]\n" +
                    $"input {f.Width}x{f.Height}  {cameraController.FrameInfo}\n" +
                    $"{session.ProcessedFps:0.0} fps  frame {session.FrameMilliseconds:0} ms  MediaPipe {session.DetectionMilliseconds:0} ms\n" +
                    $"memory {Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024)} MB (mono {Profiler.GetMonoUsedSizeLong() / (1024 * 1024)} MB)";
            }
            else if (session.Problem != null) resultLabel.text = session.Problem;
        }

        private void ToggleCamera()
        {
            if (cameraController.State == DeviceCameraState.Running) cameraController.StopCamera();
            else cameraController.StartCamera();
        }

        private void OnCameraState(DeviceCameraState state)
        {
            cameraButtonLabel.text = state == DeviceCameraState.Running ? "Stop camera" : "Start camera";
            if (state != DeviceCameraState.Running) { overlay?.Clear(); session?.Reset(); }
            if (state == DeviceCameraState.PermissionDenied) resultLabel.text = "Camera permission denied";
            if (state == DeviceCameraState.Failed || state == DeviceCameraState.NoCamera) resultLabel.text = "Camera: " + state;
        }

        private void OnDisable() => cameraController?.StopCamera();

        private void OnDestroy()
        {
            session?.Dispose();
            session = null;
        }

        private void BuildUi()
        {
            var root = (RectTransform)transform;
            var bg = gameObject.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.08f, 0.1f);

            var viewport = Rect("Viewport", root, new Vector2(0.03f, 0.36f), new Vector2(0.97f, 0.93f));
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.black;
            var preview = new GameObject("Preview", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            preview.transform.SetParent(viewport, false);
            preview.enabled = false;

            cameraController = gameObject.AddComponent<DeviceCameraController>();
            cameraController.Configure(preview, viewport);
            cameraController.StateChanged += OnCameraState;
            overlay = LandmarkOverlay.Create(viewport, cameraController, font);
            overlay.ShowHandedness = true;

            Text("Title", root, new Vector2(0.03f, 0.94f), new Vector2(0.97f, 0.995f), 40f, TextAlignmentOptions.Center).text =
                "Recognition test (development)";
            resultLabel = Text("Result", root, new Vector2(0.03f, 0.27f), new Vector2(0.97f, 0.355f), 72f, TextAlignmentOptions.Center);
            diagnosticsLabel = Text("Diagnostics", root, new Vector2(0.03f, 0.12f), new Vector2(0.97f, 0.27f), 24f, TextAlignmentOptions.TopLeft);

            Button("Numbers", root, new Vector2(0.03f, 0.02f), new Vector2(0.19f, 0.1f), () => UseModel(RecognitionModelKeys.Numbers));
            Button("Alphabet", root, new Vector2(0.195f, 0.02f), new Vector2(0.355f, 0.1f), () => UseModel(RecognitionModelKeys.Alphabet));
            Button("Health", root, new Vector2(0.36f, 0.02f), new Vector2(0.52f, 0.1f), () => UseModel(RecognitionModelKeys.Health));
            cameraButtonLabel = Button("Start camera", root, new Vector2(0.53f, 0.02f), new Vector2(0.77f, 0.1f), ToggleCamera);
            Button("Reset", root, new Vector2(0.78f, 0.02f), new Vector2(0.97f, 0.1f), () => { session?.Reset(); overlay?.Clear(); });
        }

        private static RectTransform Rect(string name, RectTransform parent, Vector2 min, Vector2 max)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        private TMP_Text Text(string name, RectTransform parent, Vector2 min, Vector2 max, float size, TextAlignmentOptions align)
        {
            var text = Rect(name, parent, min, max).gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.alignment = align;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private TMP_Text Button(string label, RectTransform parent, Vector2 min, Vector2 max, UnityEngine.Events.UnityAction onClick)
        {
            var rt = Rect(label, parent, min, max);
            rt.gameObject.AddComponent<Image>().color = new Color(0.25f, 0.3f, 0.45f);
            rt.gameObject.AddComponent<Button>().onClick.AddListener(onClick);
            var text = Text("Label", rt, Vector2.zero, Vector2.one, 30f, TextAlignmentOptions.Center);
            text.text = label;
            return text;
        }
    }
}
