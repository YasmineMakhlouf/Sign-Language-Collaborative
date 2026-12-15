using System.Collections.Generic;
using System.Linq;
using SawtakBeidak.Localization;
using SawtakBeidak.Roadmap;
using SawtakBeidak.Theming;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SawtakBeidak.EditorTools
{
    [InitializeOnLoad]
    public static class UIPreview
    {
        private const string OnKey = "SawtakBeidak.UIPreview.On";
        private const string LanguageKey = "SawtakBeidak.UIPreview.Language";
        private const string ThemeKey = "SawtakBeidak.UIPreview.Theme";
        private const string HiddenKey = "SawtakBeidak.UIPreview.Hidden";
        private const string ClonePrefix = "[Preview] ";

        private static readonly List<GameObject> Clones = new List<GameObject>();
        private static readonly List<GameObject> Hidden = new List<GameObject>();

        public static bool Active => Clones.Any(c => c != null);
        public static AppLanguage Language => (AppLanguage)SessionState.GetInt(LanguageKey, (int)AppLanguage.English);
        public static ThemeMode Theme => (ThemeMode)SessionState.GetInt(ThemeKey, (int)ThemeMode.Dark);
        public static event System.Action Changed;

        static UIPreview()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += () => Clear();
            EditorSceneManager.sceneClosing += (scene, removing) => Clear();
            EditorSceneManager.sceneOpened += (scene, mode) => EditorApplication.delayCall += Resume;
            EditorApplication.delayCall += () =>
            {
                CleanUpLeftovers();
                Resume();
            };
        }

        public static void Choose(AppLanguage language, ThemeMode theme)
        {
            SessionState.SetInt(LanguageKey, (int)language);
            SessionState.SetInt(ThemeKey, (int)theme);
            if (Active) Build();
            else Changed?.Invoke();
        }

        public static void Show()
        {
            SessionState.SetBool(OnKey, true);
            Build();
        }

        public static void Stop()
        {
            SessionState.SetBool(OnKey, false);
            Clear();
        }

        public static void Refresh()
        {
            if (SessionState.GetBool(OnKey, false)) Build();
        }

        private static void Resume()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && SessionState.GetBool(OnKey, false) && !Active) Build();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode) Clear();
            else if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += Resume;
        }

        private static void Build()
        {
            Clear();
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            var language = Language;
            var theme = Theme;
            var hiddenIds = new List<string>();
            try
            {
                Loc.EditorPreview = language;
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded) continue;
                    foreach (var root in scene.GetRootGameObjects())
                    {
                        var canvas = root.GetComponent<Canvas>();
                        if (canvas == null || !root.activeSelf || root.name.StartsWith(ClonePrefix)) continue;

                        var clone = Object.Instantiate(root);
                        SceneManager.MoveGameObjectToScene(clone, scene);
                        clone.name = ClonePrefix + root.name;
                        clone.GetComponent<Canvas>().sortingOrder = canvas.sortingOrder + 1000;
                        Prepare(clone, scene.name, language, theme);
                        Protect(clone);

                        SceneVisibilityManager.instance.Hide(root, true);
                        SceneVisibilityManager.instance.DisablePicking(clone, true);
                        Hidden.Add(root);
                        Clones.Add(clone);
                        hiddenIds.Add(GlobalObjectId.GetGlobalObjectIdSlow(root).ToString());
                    }
                }
            }
            finally
            {
                Loc.EditorPreview = null;
                SaveHidden(string.Join("\n", hiddenIds));
            }
            Canvas.ForceUpdateCanvases();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            Changed?.Invoke();
        }

        private static void Prepare(GameObject clone, string sceneName, AppLanguage language, ThemeMode theme)
        {
            foreach (var header in clone.GetComponentsInChildren<RoadmapHeaderView>(true))
                header.ShowEditorPreview(language == AppLanguage.Arabic);

            if (ThemeManager.IsThemedScene(sceneName)) ThemeManager.ApplyPreview(clone, theme);

            foreach (var label in clone.GetComponentsInChildren<TMP_Text>(true)) LocalizationRuntime.Attach(label);
            foreach (var localized in clone.GetComponentsInChildren<LocalizedText>(true))
                if (localized.Source == null) localized.SetSource(localized.GetComponent<TMP_Text>().text, null);

            if (language == AppLanguage.Arabic && LocalizationRuntime.MirrorsScene(sceneName))
            {
                var safeArea = clone.transform.Find("SafeArea");
                if (safeArea != null)
                {
                    var mirror = safeArea.GetComponent<RtlMirror>();
                    if (mirror == null) mirror = safeArea.gameObject.AddComponent<RtlMirror>();
                    mirror.Capture();
                }
            }

            foreach (var group in clone.GetComponentsInChildren<LayoutGroup>(true))
                LayoutRebuilder.ForceRebuildLayoutImmediate(group.transform as RectTransform);
        }

        private static void Protect(GameObject clone)
        {
            const HideFlags flags = HideFlags.DontSave | HideFlags.NotEditable;
            foreach (var t in clone.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.hideFlags = flags;
                foreach (var component in t.GetComponents<Component>())
                    if (component != null) component.hideFlags = flags;
            }
        }

        private static void Clear()
        {
            foreach (var clone in Clones)
                if (clone != null) Object.DestroyImmediate(clone);
            Clones.Clear();
            foreach (var root in Hidden)
                if (root != null) SceneVisibilityManager.instance.Show(root, true);
            Hidden.Clear();
            ShowRemembered();
            SceneView.RepaintAll();
            Changed?.Invoke();
        }

        private static void ShowRemembered()
        {
            string saved = EditorPrefs.GetString(HiddenPrefsKey, "");
            if (saved.Length == 0) return;
            foreach (var line in saved.Split('\n'))
                if (GlobalObjectId.TryParse(line, out var id) && GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) is GameObject go)
                    SceneVisibilityManager.instance.Show(go, true);
            EditorPrefs.DeleteKey(HiddenPrefsKey);
        }

        private static string HiddenPrefsKey => HiddenKey + ":" + Application.dataPath;

        private static void SaveHidden(string ids)
        {
            if (string.IsNullOrEmpty(ids)) EditorPrefs.DeleteKey(HiddenPrefsKey);
            else EditorPrefs.SetString(HiddenPrefsKey, ids);
        }

        private static void CleanUpLeftovers()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                    if (root.name.StartsWith(ClonePrefix) && (root.hideFlags & HideFlags.DontSave) != 0)
                        Object.DestroyImmediate(root);
            }
            ShowRemembered();
        }
    }

    public class UIPreviewWindow : EditorWindow
    {
        private static readonly string[] Languages = { "English", "العربية (Arabic)" };
        private static readonly string[] Themes = { "Dark", "Light" };

        [MenuItem("Idak Sawtak/Preview/Language and Theme Preview", priority = 290)]
        public static void Open() => GetWindow<UIPreviewWindow>("UI Preview").minSize = new Vector2(340f, 300f);

        private void OnEnable() => UIPreview.Changed += Repaint;
        private void OnDisable() => UIPreview.Changed -= Repaint;

        private void OnGUI()
        {
            EditorGUILayout.HelpBox(
                "Shows the open scene as Play mode would, in the language and theme you pick, without pressing Play. " +
                "The preview is a temporary copy that is never saved; your scene is hidden while it is shown and is not changed. " +
                "Your saved language and theme settings are not touched.", MessageType.None);

            int language = EditorGUILayout.Popup("Language", (int)UIPreview.Language, Languages);
            int theme = EditorGUILayout.Popup("Theme", (int)UIPreview.Theme, Themes);
            if (language != (int)UIPreview.Language || theme != (int)UIPreview.Theme)
                UIPreview.Choose((AppLanguage)language, (ThemeMode)theme);

            EditorGUILayout.Space(6f);
            if (!UIPreview.Active)
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("Show Preview", GUILayout.Height(30f))) UIPreview.Show();
                if (EditorApplication.isPlaying)
                    EditorGUILayout.HelpBox("In Play mode, switch the language in the app's Settings instead.", MessageType.Info);
            }
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Refresh", GUILayout.Height(30f))) UIPreview.Refresh();
                    if (GUILayout.Button("Stop Preview and Edit", GUILayout.Height(30f))) UIPreview.Stop();
                }
                EditorGUILayout.HelpBox("The preview cannot be edited. Stop it to edit the scene, then press Show Preview again " +
                                        "(or Refresh after changing translations or theme colours).", MessageType.Info);
            }

            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField("Shown with preview values (real ones load in Play mode)", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "• Streak and gems: the Placeholder values on Roadmap Header View.\n" +
                "• Avatar: the default avatar from the Avatar Catalog.\n" +
                "• Level states, stars and unit titles: as set on each Level Node and Unit Card in the scene.\n" +
                "• Notification and community badges: as set in the scene.",
                EditorStyles.wordWrappedMiniLabel);
        }
    }

    public static class RoadmapEditorTools
    {
        private const string Title = "Roadmap Header";

        [MenuItem("Idak Sawtak/Roadmap/Match Header to Play Mode (once)", priority = 111)]
        public static void MatchHeaderToPlayMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK");
                return;
            }
            var header = Object.FindFirstObjectByType<RoadmapHeaderView>(FindObjectsInactive.Include);
            if (header == null || (header.hideFlags & HideFlags.DontSave) != 0)
            {
                EditorUtility.DisplayDialog(Title, "Open the Roadmap scene first (Idak Sawtak > Roadmap > Open Roadmap Scene).", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog(Title,
                    "This places the header's parts in the scene exactly where Play mode puts them (from the Layout numbers on " +
                    "Roadmap Header View), shows the app name and the default avatar the way the app does, and turns " +
                    "Arrange Automatically off so the positions you set in the Scene view are used in Play mode.\n\n" +
                    "Only the header is changed. Edit > Undo reverts it.", "Apply", "Cancel"))
                return;

            UIPreview.Stop();
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Match Header to Play Mode");

            var objects = new List<Object> { header };
            objects.AddRange(header.GetComponentsInChildren<RectTransform>(true));
            objects.AddRange(header.GetComponentsInChildren<TMP_Text>(true));
            objects.AddRange(header.GetComponentsInChildren<Image>(true));
            Undo.RecordObjects(objects.ToArray(), "Match Header to Play Mode");

            header.ArrangeFromLayoutNumbers();

            var avatarButton = header.transform.Find("AvatarButton");
            if (avatarButton != null && avatarButton.GetComponent<Image>() != null && avatarButton.GetComponent<Mask>() == null)
                Undo.AddComponent<Mask>(avatarButton.gameObject).showMaskGraphic = true;
            header.ShowDefaultAvatar();

            var title = header.transform.Find("Title")?.GetComponent<TMP_Text>();
            if (title != null) ShowAsInEnglish(title);

            var so = new SerializedObject(header);
            so.FindProperty("arrangeAutomatically").boolValue = false;
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(header.gameObject.scene);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = header.gameObject;
            EditorUtility.DisplayDialog(Title,
                "Done. The header now looks the way it does in Play mode. Save the scene (Ctrl+S) to keep it.\n\n" +
                "Move or resize header parts freely in the Scene view: Play mode keeps them and only mirrors them for Arabic. " +
                "To see Arabic or the Light theme, open Idak Sawtak > Preview > Language and Theme Preview.", "OK");
        }

        private static void ShowAsInEnglish(TMP_Text title)
        {
            var previous = Loc.EditorPreview;
            try
            {
                Loc.EditorPreview = AppLanguage.English;
                var localized = title.GetComponent<LocalizedText>();
                if (localized == null) localized = Undo.AddComponent<LocalizedText>(title.gameObject);
                localized.SetSource(title.text, null);
            }
            finally
            {
                Loc.EditorPreview = previous;
            }
        }
    }
}
