using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SawtakBeidak.UI
{
    public sealed class KeyboardAvoider : MonoBehaviour
    {
        private const float MarginPixels = 24f;
        private const float PollSeconds = 0.08f;
        private const float SmoothTime = 0.08f;
        private const float MinimumKeyboardShare = 0.1f;

        private static KeyboardAvoider instance;

        private RectTransform shifted;
        private Vector2 restPosition;
        private float shiftPixels;
        private float measuredPixels;
        private float animatedPixels;
        private float velocity;
        private float nextPoll;
        private float lastFocusTime;
        private TMP_InputField activeInput;

        public static float KeyboardPixels => instance != null ? instance.animatedPixels : 0f;
        public static TMP_InputField ActiveInput => instance != null && instance.animatedPixels > 0.5f ? instance.activeInput : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("[KeyboardAvoider]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<KeyboardAvoider>();
            SceneManager.sceneLoaded += (scene, _) =>
            {
                if (instance != null) instance.Restore();
                PrepareInputs(scene);
            };
            for (int i = 0; i < SceneManager.sceneCount; i++) PrepareInputs(SceneManager.GetSceneAt(i));
        }

        private static void PrepareInputs(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var field in root.GetComponentsInChildren<TMP_InputField>(true))
                    ArabicInputDisplay.AttachTo(field);
        }

        public static float PixelsToLocal(RectTransform space, float pixels)
        {
            if (space == null || Mathf.Approximately(pixels, 0f)) return 0f;
            var canvas = space.GetComponentInParent<Canvas>()?.rootCanvas;
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(space, Vector2.zero, cam, out var from)) return 0f;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(space, new Vector2(0f, pixels), cam, out var to)) return 0f;
            return to.y - from.y;
        }

        public static float BottomPixels(RectTransform rect)
        {
            if (rect == null) return 0f;
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var canvas = rect.GetComponentInParent<Canvas>()?.rootCanvas;
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            return RectTransformUtility.WorldToScreenPoint(cam, corners[0]).y;
        }

        private void Update()
        {
            var input = FocusedInput();
            if (input != null) ArabicInputDisplay.AttachTo(input);

            if (input != null)
            {
                if (input != activeInput) nextPoll = 0f;
                activeInput = input;
                lastFocusTime = Time.unscaledTime;
            }
            bool tracking = input != null || (animatedPixels > 0.5f && Time.unscaledTime - lastFocusTime < 0.6f);
            if (!tracking) measuredPixels = 0f;
            else if (Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + PollSeconds;
                measuredPixels = KeyboardHeightPixels();
            }
            if (activeInput != null && !activeInput.isActiveAndEnabled) measuredPixels = 0f;

            animatedPixels = Mathf.SmoothDamp(animatedPixels, measuredPixels, ref velocity, SmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
            if (Mathf.Abs(animatedPixels - measuredPixels) < 0.5f)
            {
                animatedPixels = measuredPixels;
                velocity = 0f;
            }

            bool owned = activeInput != null && activeInput.GetComponentInParent<IKeyboardLayoutOwner>() != null;
            if (input == null || owned || animatedPixels <= 0.5f)
            {
                if (shifted == null) return;
                shiftPixels = Mathf.Min(shiftPixels, animatedPixels);
                if (owned || shiftPixels <= 0.5f) Restore();
                else ApplyShift();
                return;
            }

            var target = TargetFor(input);
            if (target != shifted)
            {
                Restore();
                shifted = target;
                if (shifted != null) restPosition = shifted.anchoredPosition;
            }

            float needed = animatedPixels + MarginPixels - BottomPixels(input.transform as RectTransform);
            if (needed > 0.5f) needed -= ScrollIntoView(input, needed);
            shiftPixels = Mathf.Clamp(shiftPixels + needed, 0f, animatedPixels);
            ApplyShift();
        }

        private void ApplyShift()
        {
            if (shifted == null) return;
            var parent = shifted.parent as RectTransform;
            float units = parent != null ? PixelsToLocal(parent, shiftPixels) : shiftPixels;
            var position = restPosition + new Vector2(0f, units);
            if ((shifted.anchoredPosition - position).sqrMagnitude > 0.01f) shifted.anchoredPosition = position;
        }

        private static float ScrollIntoView(TMP_InputField input, float pixels)
        {
            var scroll = input.GetComponentInParent<ScrollRect>();
            if (scroll == null || !scroll.vertical || scroll.content == null) return 0f;
            var viewport = scroll.viewport != null ? scroll.viewport : scroll.transform as RectTransform;
            float available = BottomPixels(viewport) - BottomPixels(scroll.content);
            float move = Mathf.Min(pixels, available);
            if (move <= 0.5f) return 0f;
            var parent = scroll.content.parent as RectTransform;
            scroll.StopMovement();
            scroll.content.anchoredPosition += new Vector2(0f, PixelsToLocal(parent, move));
            return move;
        }

        private static RectTransform TargetFor(TMP_InputField input)
        {
            var root = input.GetComponentInParent<Canvas>()?.rootCanvas;
            if (root == null) return null;
            var safe = root.transform.Find("SafeArea");
            var container = safe != null && input.transform.IsChildOf(safe) ? safe : root.transform;
            for (var t = input.transform; t != null; t = t.parent)
                if (t.parent == container) return t as RectTransform;
            return null;
        }

        private void Restore()
        {
            if (shifted != null) shifted.anchoredPosition = restPosition;
            shifted = null;
            shiftPixels = 0f;
        }

        private static TMP_InputField FocusedInput()
        {
            var events = EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;
            var input = selected != null ? selected.GetComponent<TMP_InputField>() : null;
            return input != null && input.isFocused && input.isActiveAndEnabled ? input : null;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static int sdkLevel = -1;

        private static float KeyboardHeightPixels()
        {
            try
            {
                if (sdkLevel < 0)
                    using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                        sdkLevel = version.GetStatic<int>("SDK_INT");

                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var window = activity.Call<AndroidJavaObject>("getWindow"))
                using (var decor = window.Call<AndroidJavaObject>("getDecorView"))
                using (var content = decor.Call<AndroidJavaObject>("findViewById", 0x01020002))
                using (var bounds = new AndroidJavaObject("android.graphics.Rect"))
                {
                    var view = content ?? decor;
                    if (!view.Call<bool>("getGlobalVisibleRect", bounds)) return 0f;
                    int viewTop = bounds.Get<int>("top");
                    int viewBottom = bounds.Get<int>("bottom");
                    int viewHeight = viewBottom - viewTop;
                    if (viewHeight <= 0) return 0f;

                    int keyboardTop = sdkLevel >= 30 ? ImeTop(decor) : VisibleBottom(decor);
                    float overlap = Mathf.Max(0, viewBottom - keyboardTop);
                    if (overlap < viewHeight * MinimumKeyboardShare) return 0f;
                    return overlap * Screen.height / viewHeight;
                }
            }
            catch (System.Exception)
            {
                return TouchScreenKeyboard.visible ? Screen.height * 0.4f : 0f;
            }
        }

        private static int ImeTop(AndroidJavaObject decor)
        {
            using (var insets = decor.Call<AndroidJavaObject>("getRootWindowInsets"))
            {
                if (insets == null) return VisibleBottom(decor);
                using (var types = new AndroidJavaClass("android.view.WindowInsets$Type"))
                using (var ime = insets.Call<AndroidJavaObject>("getInsets", types.CallStatic<int>("ime")))
                    return decor.Call<int>("getHeight") - ime.Get<int>("bottom");
            }
        }

        private static int VisibleBottom(AndroidJavaObject decor)
        {
            using (var visible = new AndroidJavaObject("android.graphics.Rect"))
            {
                decor.Call("getWindowVisibleDisplayFrame", visible);
                return visible.Get<int>("bottom");
            }
        }
#else
        private static float KeyboardHeightPixels()
        {
            if (!TouchScreenKeyboard.visible) return 0f;
            float height = TouchScreenKeyboard.area.height;
            return height > 1f ? height : Screen.height * 0.4f;
        }
#endif

        private void OnDisable() => Restore();
    }
}
