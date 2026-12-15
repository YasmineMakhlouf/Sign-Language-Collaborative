using System;
using System.Collections;
using System.Collections.Generic;
using SawtakBeidak.Roadmap;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SawtakBeidak.Core
{
    public class SceneTransition : MonoBehaviour
    {
        public const float TabDuration = 0.2f;
        public const float PushDuration = 0.28f;
        public const float PopDuration = 0.25f;
        public const float ReplaceDuration = 0.22f;

        private const float TabShift = 48f;
        public const float PushShift = 0.25f;
        public const float ParallaxShift = 0.08f;

        private static readonly string[] Tabs = { SceneNames.Roadmap, SceneNames.Games, SceneNames.Community, SceneNames.Progress, SceneNames.Profile };

        private static SceneTransition instance;

        private readonly List<string> stack = new List<string>();
        private Canvas blocker;
        private bool busy;
        private string pendingScene;
        private bool lastLoadWasFresh;
        private int backHandledFrame = -1;

        public static bool IsLoading => instance != null && instance.busy;
        public static bool CanPop => instance != null && instance.stack.Count > 1;
        public static string CurrentScene => instance != null ? instance.Top : SceneManager.GetActiveScene().name;
        public static int TabIndex(string sceneName) => Array.IndexOf(Tabs, sceneName);
        public static bool IsTab(string sceneName) => TabIndex(sceneName) >= 0;

        private string Top => stack.Count > 0 ? stack[stack.Count - 1] : SceneManager.GetActiveScene().name;

        public static void LoadScene(string sceneName)
        {
            if (!CanLoad(sceneName)) return;
            EnsureInstance();
            if (instance.busy) return;
            instance.Navigate(sceneName);
        }

        public static void Push(string sceneName)
        {
            if (!CanLoad(sceneName)) return;
            EnsureInstance();
            if (instance.busy) return;
            if (IsTab(sceneName) || instance.stack.Contains(sceneName)) instance.Navigate(sceneName);
            else instance.StartCoroutine(instance.PushRoutine(sceneName));
        }

        public static void Pop()
        {
            EnsureInstance();
            if (instance.busy || instance.stack.Count < 2) return;
            instance.StartCoroutine(instance.PopRoutine(instance.stack.Count - 2));
        }

        public static void MarkBackHandled()
        {
            if (instance != null) instance.backHandledFrame = Time.frameCount;
        }

        public static bool BackHandledThisFrame => instance != null && instance.backHandledFrame == Time.frameCount;

        private static bool CanLoad(string sceneName)
        {
            if (Application.CanStreamedLevelBeLoaded(sceneName)) return true;
            Debug.LogWarning($"[SceneTransition] Scene '{sceneName}' is not in Build Settings.");
            return false;
        }

        private void Navigate(string target)
        {
            if (target == Top)
            {
                Notify(SceneManager.GetSceneByName(target), false);
                return;
            }

            int index = stack.IndexOf(target);
            if (index >= 0 && index < stack.Count - 1) StartCoroutine(PopRoutine(index));
            else if (IsTab(target) && stack.Count > 0 && IsTab(stack[0])) StartCoroutine(SwitchTabRoutine(target));
            else StartCoroutine(ReplaceRoutine(target));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap() => EnsureInstance();

        private static void EnsureInstance()
        {
            if (instance != null) return;

            var go = new GameObject("[SceneTransition]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SceneTransition>();
            instance.BuildBlocker();
            instance.stack.Add(SceneManager.GetActiveScene().name);
            SceneManager.sceneLoaded += instance.OnSceneLoaded;
            SceneManager.sceneUnloaded += instance.OnSceneUnloaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            if (instance == this) instance = null;
        }

        private void BuildBlocker()
        {
            blocker = gameObject.AddComponent<Canvas>();
            blocker.renderMode = RenderMode.ScreenSpaceOverlay;
            blocker.sortingOrder = short.MaxValue;
            gameObject.AddComponent<GraphicRaycaster>();

            var go = new GameObject("InputBlocker", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var image = go.GetComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = true;

            blocker.enabled = false;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
            {
                stack.Clear();
                stack.Add(scene.name);
                return;
            }
            if (scene.name != pendingScene) return;

            SetInput(scene, false);
            foreach (var canvas in RootCanvases(scene)) UIMotion.GroupOf(canvas).alpha = 0f;
        }

        private void OnSceneUnloaded(Scene scene) => stack.Remove(scene.name);

        private void LateUpdate()
        {
            if (busy) return;
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;
            if (backHandledFrame == Time.frameCount) return;

            string top = Top;
            if (!IsTab(top)) return;

            foreach (var root in SceneManager.GetSceneByName(top).GetRootGameObjects())
                foreach (var handler in root.GetComponentsInChildren<IBackHandler>())
                    if (handler is Behaviour b && b.isActiveAndEnabled && handler.HandleBack()) return;

            if (top != SceneNames.Roadmap) LoadScene(SceneNames.Roadmap);
            else MoveAppToBackground();
        }

        private static void MoveAppToBackground()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    activity.Call<bool>("moveTaskToBack", true);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Navigation] Couldn't move the app to the background: " + e.GetType().Name);
            }
#endif
        }

        private IEnumerator SwitchTabRoutine(string target)
        {
            Begin();
            Scene from = SceneManager.GetSceneByName(Top);
            int fromTab = TabIndex(stack[0]);
            int toTab = TabIndex(target);

            BottomNavigationView.BeginIndicatorMove(fromTab, toTab);
            var fromNav = FindNav(from);
            if (fromNav != null) fromNav.PreviewSelection(toTab);

            yield return Load(target);
            Scene to = SceneManager.GetSceneByName(target);
            if (!to.isLoaded)
            {
                if (fromNav != null) fromNav.OnScreenShown(false);
                End();
                yield break;
            }

            Show(to);
            SetSorting(from, 0);
            SetSorting(to, 1);

            var nav = FindNav(to);
            CanvasGroup navGroup = null;
            if (nav != null)
            {
                navGroup = UIMotion.GroupOf(nav);
                navGroup.alpha = 1f;
                navGroup.ignoreParentGroups = true;
            }
            var motion = new MotionTarget(TabMovers(nav), Groups(to));
            float shift = TabShift * Mathf.Sign(toTab - fromTab);
            motion.Set(shift, 0f);
            Notify(to, lastLoadWasFresh);

            yield return UIMotion.Tween(TabDuration, t =>
            {
                float e = Ease.OutCubic(t);
                motion.Set(shift * (1f - e), e);
            });
            motion.Restore();
            if (navGroup != null) navGroup.ignoreParentGroups = false;

            var unloads = new List<AsyncOperation>();
            foreach (string name in stack.ToArray())
            {
                if (name == target) continue;
                var scene = SceneManager.GetSceneByName(name);
                if (IsTab(name)) Hide(scene);
                else unloads.Add(SceneManager.UnloadSceneAsync(scene));
            }
            stack.Clear();
            stack.Add(target);
            yield return WaitAll(unloads);
            End();
        }

        private IEnumerator PushRoutine(string target)
        {
            Begin();
            Scene from = SceneManager.GetSceneByName(Top);
            yield return Load(target);
            Scene to = SceneManager.GetSceneByName(target);
            if (!to.isLoaded)
            {
                End();
                yield break;
            }

            Show(to);
            SetSorting(from, 0);
            SetSorting(to, 1);
            float width = Width(to);
            var incoming = new MotionTarget(RootChildren(to), Groups(to));
            var outgoing = new MotionTarget(RootChildren(from));
            incoming.Set(width * PushShift, 0f);
            Notify(to, lastLoadWasFresh);

            yield return UIMotion.Tween(PushDuration, t =>
            {
                float e = Ease.OutCubic(t);
                incoming.Set(width * PushShift * (1f - e), Ease.OutCubic(t / 0.7f));
                outgoing.Set(-width * ParallaxShift * e, 1f);
            });
            incoming.Restore();
            outgoing.Restore();
            Hide(from);
            stack.Add(target);
            End();
        }

        private IEnumerator PopRoutine(int targetIndex)
        {
            Begin();
            Scene from = SceneManager.GetSceneByName(Top);
            Scene to = SceneManager.GetSceneByName(stack[targetIndex]);

            Show(to);
            SetSorting(to, 0);
            SetSorting(from, 1);
            float width = Width(from);
            var outgoing = new MotionTarget(RootChildren(from), Groups(from));
            var incoming = new MotionTarget(RootChildren(to));
            incoming.Set(-width * ParallaxShift, 1f);
            Notify(to, false);

            yield return UIMotion.Tween(PopDuration, t =>
            {
                float e = Ease.OutCubic(t);
                outgoing.Set(width * PushShift * e, 1f - e);
                incoming.Set(-width * ParallaxShift * (1f - e), 1f);
            });
            incoming.Restore();

            var unloads = new List<AsyncOperation>();
            for (int i = stack.Count - 1; i > targetIndex; i--)
                unloads.Add(SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName(stack[i])));
            stack.RemoveRange(targetIndex + 1, stack.Count - targetIndex - 1);
            yield return WaitAll(unloads);
            End();
        }

        private IEnumerator ReplaceRoutine(string target)
        {
            Begin();
            Scene from = SceneManager.GetSceneByName(Top);
            yield return Load(target);
            Scene to = SceneManager.GetSceneByName(target);
            if (!to.isLoaded)
            {
                End();
                yield break;
            }

            Show(to);
            SetSorting(from, 0);
            SetSorting(to, 1);
            var motion = new MotionTarget(null, Groups(to));
            motion.Set(0f, 0f);
            Notify(to, lastLoadWasFresh);

            yield return UIMotion.Tween(ReplaceDuration, t => motion.Set(0f, Ease.OutCubic(t)));
            motion.Restore();

            var unloads = new List<AsyncOperation>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene != to && scene.isLoaded) unloads.Add(SceneManager.UnloadSceneAsync(scene));
            }
            stack.Clear();
            stack.Add(target);
            yield return WaitAll(unloads);
            if (unloads.Count > 0) Resources.UnloadUnusedAssets();
            End();
        }

        private void Begin()
        {
            busy = true;
            blocker.enabled = true;
        }

        private void End()
        {
            busy = false;
            blocker.enabled = false;
        }

        private IEnumerator Load(string sceneName)
        {
            lastLoadWasFresh = false;
            if (SceneManager.GetSceneByName(sceneName).isLoaded) yield break;

            pendingScene = sceneName;
            var op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
            if (op == null)
            {
                pendingScene = null;
                yield break;
            }
            while (!op.isDone) yield return null;
            pendingScene = null;
            lastLoadWasFresh = true;
            yield return null;
        }

        private static IEnumerator WaitAll(List<AsyncOperation> ops)
        {
            foreach (var op in ops)
                while (op != null && !op.isDone) yield return null;
        }

        private static void Show(Scene scene)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var other = SceneManager.GetSceneAt(i);
                if (other != scene && other.isLoaded) SetInput(other, false);
            }
            SceneManager.SetActiveScene(scene);
            SetRendering(scene, true);
            SetInput(scene, true);
        }

        private static void Hide(Scene scene)
        {
            if (!scene.isLoaded) return;
            SetInput(scene, false);
            SetRendering(scene, false);
            foreach (var group in Groups(scene)) group.alpha = 1f;
        }

        private static void SetRendering(Scene scene, bool on)
        {
            foreach (var canvas in RootCanvases(scene))
            {
                canvas.enabled = on;
                var raycaster = canvas.GetComponent<GraphicRaycaster>();
                if (raycaster != null) raycaster.enabled = on;
            }
        }

        private static void SetInput(Scene scene, bool on)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var cam in root.GetComponentsInChildren<Camera>(true)) cam.enabled = on;
                foreach (var listener in root.GetComponentsInChildren<AudioListener>(true)) listener.enabled = on;
                foreach (var eventSystem in root.GetComponentsInChildren<EventSystem>(true))
                {
                    foreach (var module in eventSystem.GetComponents<BaseInputModule>()) module.enabled = on;
                    eventSystem.enabled = on;
                }
            }
        }

        private static void SetSorting(Scene scene, int order)
        {
            if (!scene.isLoaded) return;
            foreach (var canvas in RootCanvases(scene)) canvas.sortingOrder = order;
        }

        private static void Notify(Scene scene, bool firstTime)
        {
            if (!scene.isLoaded) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var handler in root.GetComponentsInChildren<IScreenShownHandler>(true))
                    handler.OnScreenShown(firstTime);
        }

        private static List<Canvas> RootCanvases(Scene scene)
        {
            var list = new List<Canvas>();
            if (!scene.isLoaded) return list;
            foreach (var root in scene.GetRootGameObjects())
            {
                var canvas = root.GetComponent<Canvas>();
                if (canvas != null) list.Add(canvas);
            }
            return list;
        }

        private static List<CanvasGroup> Groups(Scene scene)
        {
            var list = new List<CanvasGroup>();
            foreach (var canvas in RootCanvases(scene)) list.Add(UIMotion.GroupOf(canvas));
            return list;
        }

        private static List<RectTransform> RootChildren(Scene scene)
        {
            var list = new List<RectTransform>();
            foreach (var canvas in RootCanvases(scene))
                foreach (Transform child in canvas.transform)
                    if (child is RectTransform rect) list.Add(rect);
            return list;
        }

        private static List<RectTransform> TabMovers(BottomNavigationView nav)
        {
            var list = new List<RectTransform>();
            if (nav == null || nav.transform.parent == null) return list;
            foreach (Transform child in nav.transform.parent)
                if (child != nav.transform && child is RectTransform rect) list.Add(rect);
            return list;
        }

        private static BottomNavigationView FindNav(Scene scene)
        {
            if (!scene.isLoaded) return null;
            foreach (var root in scene.GetRootGameObjects())
            {
                var nav = root.GetComponentInChildren<BottomNavigationView>(true);
                if (nav != null) return nav;
            }
            return null;
        }

        private static float Width(Scene scene)
        {
            foreach (var canvas in RootCanvases(scene))
                return ((RectTransform)canvas.transform).rect.width;
            return 1080f;
        }
    }
}
