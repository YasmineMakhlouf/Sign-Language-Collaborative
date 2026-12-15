using System;
using System.Collections;
using System.Collections.Generic;
using SawtakBeidak.HandTracking;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Learning.CameraInput
{
    public enum DeviceCameraState
    {
        Off,
        RequestingPermission,
        Starting,
        Running,
        PermissionDenied,
        NoCamera,
        Failed,
    }

    /// <summary>
    /// Reusable camera: permission request (Android runtime permission, iOS authorization), device choice, live
    /// preview into a RawImage, and strict release: stopped when the object is disabled/destroyed or the app goes to
    /// the background, restarted on return only if it was running. Knows nothing about sign recognition:
    /// <see cref="Frame"/> + <see cref="FrameInfo"/> are what the hand tracker reads.
    ///
    /// Orientation is decided per device by <see cref="CameraOrientation"/>: a camera that faces the user (phone
    /// front camera, laptop or USB webcam) is previewed as a mirror, a rear camera as the true view. The model input
    /// is always the selfie picture and depends only on whether the source itself is mirrored, never on the preview.
    /// Phones deliver the true view. Desktop webcams are assumed to deliver the true view unless their name is listed
    /// in desktopMirroredWebcams or the webcam was calibrated with <see cref="SetSourceMirrored"/>.
    /// </summary>
    public class DeviceCameraController : MonoBehaviour
    {
        [SerializeField] private RawImage preview;
        [Tooltip("The visible (masked) area the preview fills.")]
        [SerializeField] private RectTransform viewport;
        [SerializeField] private bool preferFrontCamera = true;
        [SerializeField] private int requestedWidth = 640;
        [SerializeField] private int requestedHeight = 480;
        [SerializeField] private int requestedFps = 30;
        [Tooltip("Desktop only: parts of webcam names that deliver MIRRORED frames. Leave empty for normal webcams.")]
        [SerializeField] private string[] desktopMirroredWebcams = new string[0];
        [Tooltip("Optional: shown only when more than one camera is available.")]
        [SerializeField] private Button switchCameraButton;

        private const string DevicePref = "camera.device";
        private const string MirrorPrefPrefix = "camera.mirrored.";

        public const string OpenSettingsLabel = "Open Settings";
        public const string BlockedMessage = "Camera access is blocked. Tap Open Settings, allow the camera, then come back.";
        public const string BlockedNoButtonMessage = "Camera access is blocked. Allow the camera for Idak Sawtak in your phone's Settings, then come back.";

        private WebCamTexture webcam;
        private Coroutine starting;
        private bool resumeOnFocus;
        private bool permissionBlocked;
        private CameraDeviceInfo device;
        private bool? calibratedMirror;
        private string requestedDevice;

        public DeviceCameraState State { get; private set; } = DeviceCameraState.Off;
        public bool PermissionBlocked => permissionBlocked && !HasCameraPermission();
        public bool IsFrontFacing => device.ReportedFrontFacing;
        public string DeviceName => device.Name;
        public Texture Frame => State == DeviceCameraState.Running ? webcam : null;
        public int RotationDegrees => webcam != null ? webcam.videoRotationAngle : 0;
        public bool HasNewFrame => webcam != null && webcam.didUpdateThisFrame;
        public bool CanSwitchCamera => CameraOrientation.UsableCount(Devices()) > 1;

        public bool SourceIsMirrored =>
            CameraOrientation.SourceIsMirrored(CameraOrientation.CurrentPlatform, device.Name, calibratedMirror, desktopMirroredWebcams);

        public bool PreviewMirrored => CameraOrientation.FacesUser(CameraOrientation.CurrentPlatform, device);

        public CameraFrameInfo FrameInfo => CameraOrientation.Describe(CameraOrientation.CurrentPlatform, device,
            webcam != null ? webcam.videoRotationAngle : 0, webcam != null && webcam.videoVerticallyMirrored,
            calibratedMirror, desktopMirroredWebcams);

        /// <summary>
        /// Size (in the viewport's local units) of the upright picture as shown, centred in the viewport and possibly
        /// larger than it (cropped by the mask). Landmark overlays use this rect so they line up with the preview.
        /// </summary>
        public Vector2 DisplayedSize { get; private set; }

        public RectTransform Viewport => viewport;

        public event Action<DeviceCameraState> StateChanged;

        public void Configure(RawImage previewImage, RectTransform previewViewport)
        {
            preview = previewImage;
            viewport = previewViewport;
        }

        private void Awake()
        {
            if (switchCameraButton != null)
            {
                switchCameraButton.onClick.AddListener(SwitchCamera);
                switchCameraButton.gameObject.SetActive(false);
            }
        }

        public void StartCamera()
        {
            if (State == DeviceCameraState.Running || starting != null || !isActiveAndEnabled) return;
            starting = StartCoroutine(StartRoutine());
        }

        public void StartOrOpenSettings()
        {
            if (PermissionBlocked) OpenAppSettings();
            else StartCamera();
        }

        public void StopCamera()
        {
            if (starting != null) StopCoroutine(starting);
            starting = null;
            ReleaseWebcam();
            SetState(DeviceCameraState.Off);
        }

        public void SwitchCamera()
        {
            var devices = Devices();
            if (CameraOrientation.UsableCount(devices) < 2 || starting != null) return;
            int current = -1;
            for (int i = 0; i < devices.Count; i++)
                if (devices[i].Name == device.Name) current = i;
            int next = CameraOrientation.NextDevice(devices, current);
            if (next < 0 || next == current) return;
            requestedDevice = devices[next].Name;
            Remember(DevicePref, requestedDevice);
            bool wasRunning = State == DeviceCameraState.Running;
            StopCamera();
            if (wasRunning) StartCamera();
        }

        public void SetSourceMirrored(bool mirrored)
        {
            if (string.IsNullOrEmpty(device.Name) || CameraOrientation.CurrentPlatform != CameraPlatform.Desktop) return;
            calibratedMirror = mirrored;
            Remember(MirrorPrefPrefix + device.Name, mirrored ? "1" : "0");
            if (webcam != null) UpdatePreviewTransform();
            Debug.Log($"[Camera] {device.Name} saved as {(mirrored ? "mirrored" : "true view")}: {FrameInfo}.");
        }

        [ContextMenu("Camera: this webcam delivers MIRRORED frames")]
        private void CalibrateMirrored() => SetSourceMirrored(true);

        [ContextMenu("Camera: this webcam delivers the TRUE view (default)")]
        private void CalibrateTrueView() => SetSourceMirrored(false);

        private static List<CameraDeviceInfo> Devices()
        {
            var list = new List<CameraDeviceInfo>();
            var devices = WebCamTexture.devices;
            if (devices != null)
                foreach (var d in devices) list.Add(new CameraDeviceInfo(d.name, d.isFrontFacing));
            return list;
        }

        private static string Recall(string key)
        {
            try { return PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null; }
            catch (Exception) { return null; }
        }

        private static void Remember(string key, string value)
        {
            try { PlayerPrefs.SetString(key, value); PlayerPrefs.Save(); }
            catch (Exception) { }
        }

        private IEnumerator StartRoutine()
        {
            SetState(DeviceCameraState.RequestingPermission);
            bool granted = false;
            bool blocked = false;
            yield return RequestPermission((result, dontAskAgain) => { granted = result; blocked = dontAskAgain; });
            if (!granted)
            {
                starting = null;
                permissionBlocked = blocked;
                SetState(DeviceCameraState.PermissionDenied);
                yield break;
            }

            var devices = WebCamTexture.devices;
            if (devices == null || devices.Length == 0)
            {
                starting = null;
                SetState(DeviceCameraState.NoCamera);
                yield break;
            }

            var choices = Devices();
            var platform = CameraOrientation.CurrentPlatform;
            int index = CameraOrientation.ChooseDevice(platform, choices, preferFrontCamera,
                                                       requestedDevice ?? (platform == CameraPlatform.Desktop ? Recall(DevicePref) : null));
            if (index < 0 || index >= choices.Count) index = 0;
            device = choices[index];
            string mirror = Recall(MirrorPrefPrefix + device.Name);
            calibratedMirror = mirror == "1" ? true : mirror == "0" ? false : (bool?)null;
            if (switchCameraButton != null) switchCameraButton.gameObject.SetActive(CameraOrientation.UsableCount(choices) > 1);

            SetState(DeviceCameraState.Starting);
            ReleaseWebcam();
            webcam = new WebCamTexture(device.Name, requestedWidth, requestedHeight, requestedFps);
            webcam.Play();

            float waited = 0f;
            while (webcam != null && webcam.width <= 16 && waited < 6f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            starting = null;
            if (webcam == null || !webcam.isPlaying || webcam.width <= 16)
            {
                ReleaseWebcam();
                SetState(DeviceCameraState.Failed);
                yield break;
            }

            if (preview != null)
            {
                preview.texture = webcam;
                preview.enabled = true;
            }
            SetState(DeviceCameraState.Running);
            UpdatePreviewTransform();
            Debug.Log($"[Camera] {device.Name} on {platform} (reported {(device.ReportedFrontFacing ? "front" : "not front")}, " +
                      $"{(PreviewMirrored ? "faces the user" : "rear")}, mirror {(calibratedMirror.HasValue ? "calibrated" : "default")}) " +
                      $"{webcam.width}x{webcam.height}: {FrameInfo}.");
        }

        private static IEnumerator RequestPermission(Action<bool, bool> done)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            const string camera = UnityEngine.Android.Permission.Camera;
            if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(camera)) { done(true, false); yield break; }
            bool? answer = null;
            bool dontAskAgain = false;
            var callbacks = new UnityEngine.Android.PermissionCallbacks();
            callbacks.PermissionGranted += _ => answer = true;
            callbacks.PermissionDenied += _ => answer = false;
            callbacks.PermissionDeniedAndDontAskAgain += _ => { dontAskAgain = true; answer = false; };
            UnityEngine.Android.Permission.RequestUserPermission(camera, callbacks);
            float waited = 0f;
            while (!answer.HasValue && waited < 120f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            bool granted = answer ?? UnityEngine.Android.Permission.HasUserAuthorizedPermission(camera);
            done(granted, !granted && dontAskAgain);
#elif UNITY_IOS && !UNITY_EDITOR
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
                yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
            bool granted = Application.HasUserAuthorization(UserAuthorization.WebCam);
            done(granted, !granted);
#else
            done(true, false);
            yield break;
#endif
        }

        private static bool HasCameraPermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera);
#elif UNITY_IOS && !UNITY_EDITOR
            return Application.HasUserAuthorization(UserAuthorization.WebCam);
#else
            return true;
#endif
        }

        public static void OpenAppSettings()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var uriClass = new AndroidJavaClass("android.net.Uri"))
                using (var uri = uriClass.CallStatic<AndroidJavaObject>("parse", "package:" + activity.Call<string>("getPackageName")))
                using (var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri))
                {
                    intent.Call<AndroidJavaObject>("addFlags", 0x10000000).Dispose();
                    activity.Call("startActivity", intent);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Camera] Couldn't open the app settings: " + e.GetType().Name);
            }
#elif UNITY_IOS && !UNITY_EDITOR
            Application.OpenURL("app-settings:");
#endif
        }

        private void Update()
        {
            if (State == DeviceCameraState.Running && webcam != null) UpdatePreviewTransform();
        }

        private void UpdatePreviewTransform()
        {
            if (preview == null || webcam == null) return;
            var info = FrameInfo;
            bool sideways = info.Sideways;
            var placement = CameraOrientation.Preview(info);
            var rect = preview.rectTransform;
            rect.localEulerAngles = new Vector3(0f, 0f, placement.ZRotation);
            preview.uvRect = placement.FlipUvVertically ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);
            rect.localScale = new Vector3(placement.Scale.x, placement.Scale.y, 1f);

            if (viewport == null || webcam.width <= 0 || webcam.height <= 0) return;
            float shown = sideways ? webcam.height / (float)webcam.width : webcam.width / (float)webcam.height;
            Vector2 area = viewport.rect.size;
            if (area.x <= 0f || area.y <= 0f) return;
            Vector2 size = area.x / area.y > shown ? new Vector2(area.x, area.x / shown) : new Vector2(area.y * shown, area.y);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = sideways ? new Vector2(size.y, size.x) : size;
            DisplayedSize = size;
        }

        private void ReleaseWebcam()
        {
            DisplayedSize = Vector2.zero;
            if (preview != null)
            {
                preview.texture = null;
                preview.enabled = false;
            }
            if (webcam == null) return;
            if (webcam.isPlaying) webcam.Stop();
            Destroy(webcam);
            webcam = null;
        }

        private void SetState(DeviceCameraState next)
        {
            if (State == next) return;
            State = next;
            StateChanged?.Invoke(next);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                resumeOnFocus = State == DeviceCameraState.Running || starting != null;
                if (resumeOnFocus) StopCamera();
            }
            else if (resumeOnFocus)
            {
                resumeOnFocus = false;
                StartCamera();
            }
            else if (permissionBlocked && State == DeviceCameraState.PermissionDenied && HasCameraPermission())
            {
                permissionBlocked = false;
                StartCamera();
            }
        }

        private void OnDisable() => StopCamera();
        private void OnDestroy() => ReleaseWebcam();
    }
}
