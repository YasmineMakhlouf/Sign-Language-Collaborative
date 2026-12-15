using System.Collections;
using System.Collections.Generic;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SawtakBeidak.UI
{
    public sealed class ScreenReaderBridge : MonoBehaviour
    {
        private static ScreenReaderBridge instance;

        private readonly List<Selectable> selectables = new List<Selectable>();
        private readonly List<TMP_Text> texts = new List<TMP_Text>();
        private int lastSignature;
        private string lastScene;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            AssistiveSupport.screenReaderStatusChanged -= OnStatusChanged;
            AssistiveSupport.screenReaderStatusChanged += OnStatusChanged;
            if (AssistiveSupport.isScreenReaderEnabled) EnsureInstance();
        }

        private static void OnStatusChanged(bool enabled)
        {
            if (enabled) EnsureInstance();
            else if (instance != null) Destroy(instance.gameObject);
        }

        private static void EnsureInstance()
        {
            if (instance != null) return;
            var go = new GameObject("[ScreenReaderBridge]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ScreenReaderBridge>();
        }

        public static void Announce(string message)
        {
            if (!AssistiveSupport.isScreenReaderEnabled || string.IsNullOrEmpty(message)) return;
            AssistiveSupport.notificationDispatcher?.SendAnnouncement(message);
        }

        private void OnEnable() => StartCoroutine(Watch());

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (AssistiveSupport.activeHierarchy != null) AssistiveSupport.activeHierarchy = null;
        }

        private IEnumerator Watch()
        {
            var wait = new WaitForSecondsRealtime(0.5f);
            while (true)
            {
                if (!SceneTransition.IsLoading) Refresh(false);
                yield return wait;
            }
        }

        private void Refresh(bool force)
        {
            string sceneName = SceneTransition.CurrentScene;
            var scene = SceneManager.GetSceneByName(sceneName);
            if (!scene.IsValid() || !scene.isLoaded) return;

            Collect(scene);
            int signature = Signature();
            if (!force && signature == lastSignature && sceneName == lastScene) return;
            bool screenChanged = sceneName != lastScene;
            lastSignature = signature;
            lastScene = sceneName;
            Build(screenChanged);
        }

        private void Collect(Scene scene)
        {
            selectables.Clear();
            texts.Clear();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var s in root.GetComponentsInChildren<Selectable>(false))
                    if (IsVisible(s.transform) && !Ignored(s.transform)) selectables.Add(s);
                foreach (var t in root.GetComponentsInChildren<TMP_Text>(false))
                    if (!string.IsNullOrWhiteSpace(t.text) && IsVisible(t.transform) && !Ignored(t.transform)
                        && t.GetComponentInParent<Selectable>() == null) texts.Add(t);
            }
            foreach (var overlay in FindObjectsByType<ModalAccessibilityRoot>(FindObjectsSortMode.None))
            {
                if (!overlay.isActiveAndEnabled) continue;
                selectables.Clear();
                texts.Clear();
                foreach (var s in overlay.GetComponentsInChildren<Selectable>(false)) if (!Ignored(s.transform)) selectables.Add(s);
                foreach (var t in overlay.GetComponentsInChildren<TMP_Text>(false))
                    if (!string.IsNullOrWhiteSpace(t.text) && t.GetComponentInParent<Selectable>() == null && !Ignored(t.transform)) texts.Add(t);
                break;
            }
        }

        private int Signature()
        {
            int hash = 17;
            foreach (var s in selectables) hash = hash * 31 + s.GetInstanceID() + (s.interactable ? 1 : 0);
            foreach (var t in texts) hash = hash * 31 + t.GetInstanceID() + (t.text?.GetHashCode() ?? 0);
            return hash;
        }

        private void Build(bool screenChanged)
        {
            var items = new List<(Transform transform, Rect frame)>();
            foreach (var s in selectables) items.Add((s.transform, ScreenRect((RectTransform)s.transform)));
            foreach (var t in texts) items.Add((t.transform, ScreenRect(t.rectTransform)));
            items.Sort((a, b) =>
            {
                if (Mathf.Abs(a.frame.yMin - b.frame.yMin) > 24f) return a.frame.yMin.CompareTo(b.frame.yMin);
                return a.frame.xMin.CompareTo(b.frame.xMin);
            });

            var hierarchy = new AccessibilityHierarchy();
            AccessibilityNode first = null;
            foreach (var (transform, _) in items)
            {
                var selectable = transform.GetComponent<Selectable>();
                var node = hierarchy.AddNode(LabelFor(transform), null);
                var rect = (RectTransform)transform;
                node.frameGetter = () => rect != null ? ScreenRect(rect) : Rect.zero;
                var custom = transform.GetComponent<AccessibleLabel>();
                if (custom != null && !string.IsNullOrEmpty(custom.Hint)) node.hint = custom.Hint;
                if (selectable == null)
                {
                    node.role = transform.GetComponent<TMP_Text>()?.fontStyle.HasFlag(FontStyles.Bold) == true
                        ? AccessibilityRole.Header : AccessibilityRole.StaticText;
                }
                else Describe(node, selectable);
                if (first == null) first = node;
            }
            AssistiveSupport.activeHierarchy = hierarchy;
            var dispatcher = AssistiveSupport.notificationDispatcher;
            if (dispatcher == null) return;
            if (screenChanged) dispatcher.SendScreenChanged(first);
            else dispatcher.SendLayoutChanged(null);
        }

        private static void Describe(AccessibilityNode node, Selectable selectable)
        {
            if (!selectable.interactable) node.state = AccessibilityState.Disabled;
            switch (selectable)
            {
                case Toggle toggle:
                    node.role = AccessibilityRole.Toggle;
                    node.value = toggle.isOn ? "On" : "Off";
                    node.invoked += () => { toggle.isOn = !toggle.isOn; node.value = toggle.isOn ? "On" : "Off"; return true; };
                    break;
                case TMP_InputField input:
                    node.role = AccessibilityRole.TextField;
                    node.value = input.contentType == TMP_InputField.ContentType.Password ? string.Empty : input.text;
                    node.invoked += () => { input.ActivateInputField(); return true; };
                    break;
                case Button button:
                    node.role = AccessibilityRole.Button;
                    node.invoked += () => { if (button != null && button.interactable) button.onClick.Invoke(); return true; };
                    break;
                default:
                    node.role = AccessibilityRole.Button;
                    break;
            }
        }

        private static string LabelFor(Transform transform)
        {
            var custom = transform.GetComponent<AccessibleLabel>();
            if (custom != null && !string.IsNullOrWhiteSpace(custom.Text)) return custom.Text;
            var input = transform.GetComponent<TMP_InputField>();
            if (input != null && input.placeholder is TMP_Text placeholder) return placeholder.text;
            var text = transform.GetComponent<TMP_Text>() ?? transform.GetComponentInChildren<TMP_Text>(false);
            if (text != null && !string.IsNullOrWhiteSpace(text.text)) return Clean(text.GetParsedText());
            return transform.name.Replace("Button", string.Empty).Replace("_", " ").Trim();
        }

        private static string Clean(string text) => (text ?? string.Empty).Replace('\n', ' ').Trim();

        private static bool Ignored(Transform transform)
        {
            var label = transform.GetComponentInParent<AccessibleLabel>();
            return label != null && label.Ignore;
        }

        private static bool IsVisible(Transform transform)
        {
            var group = transform.GetComponentInParent<CanvasGroup>();
            if (group != null && group.alpha < 0.05f) return false;
            var rect = ScreenRect((RectTransform)transform);
            return rect.width > 1f && rect.height > 1f && rect.xMax > 0f && rect.yMax > 0f && rect.xMin < Screen.width && rect.yMin < Screen.height;
        }

        private static readonly Vector3[] Corners = new Vector3[4];

        private static Rect ScreenRect(RectTransform rect)
        {
            rect.GetWorldCorners(Corners);
            var canvas = rect.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 min = RectTransformUtility.WorldToScreenPoint(cam, Corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(cam, Corners[2]);
            return new Rect(min.x, Screen.height - max.y, max.x - min.x, max.y - min.y);
        }
    }
}
