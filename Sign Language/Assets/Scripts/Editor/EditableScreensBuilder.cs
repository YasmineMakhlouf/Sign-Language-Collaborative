using System.Collections.Generic;
using System.IO;
using SawtakBeidak.AppSettings;
using SawtakBeidak.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SawtakBeidak.EditorTools
{
    public static class EditableScreensBuilder
    {
        public const string VerificationPrefabPath = "Assets/Resources/UI/VerificationScreen.prefab";
        public const string SettingsScenePath = "Assets/Scenes/Settings.unity";

        [MenuItem("Idak Sawtak/Build Editable Screens", priority = 1)]
        public static void BuildMissing()
        {
            if (!CanRun()) return;
            string returnTo = SceneManager.GetActiveScene().path;
            var done = new List<string>();
            var skipped = new List<string>();
            var problems = new List<string>();

            if (!File.Exists(VerificationPrefabPath)) { BuildVerificationPrefab(); done.Add("Email verification prefab"); }
            else skipped.Add("Email verification prefab");

            if (!DeleteAccountSectionExists())
            {
                if (BuildDeleteAccountSection()) done.Add("Settings: Delete Account section");
            }
            else skipped.Add("Settings: Delete Account section");

            if (!LessonSceneBuilder.LessonLayoutExists())
            {
                if (LessonSceneBuilder.BuildEditableLayout(askBeforeReplacing: false, showDone: false))
                    done.Add("Lesson: UI layout + Sima");
                else problems.Add("Lesson: UI layout + Sima was not built (see the Console)");
            }
            else skipped.Add("Lesson: UI layout + Sima");

            if (!LessonSceneBuilder.CharacterViewerExists())
            {
                if (LessonSceneBuilder.AddCharacterViewerToScene()) done.Add("Lesson: character viewer (expand, rotate, zoom)");
            }
            else skipped.Add("Lesson: character viewer");

            if (!LessonSceneBuilder.QuizSceneExists())
            {
                if (LessonSceneBuilder.BuildQuizScene()) done.Add("Quiz scene (Level 3)");
            }
            else skipped.Add("Quiz scene (Level 3)");

            AssetDatabase.SaveAssets();
            Reopen(returnTo);
            EditorUtility.DisplayDialog("Build Editable Screens",
                (done.Count > 0 ? "Created:\n• " + string.Join("\n• ", done) : "Nothing was missing.") +
                (skipped.Count > 0 ? "\n\nAlready there (left untouched):\n• " + string.Join("\n• ", skipped) : "") +
                (problems.Count > 0 ? "\n\nNeeds attention:\n• " + string.Join("\n• ", problems) : "") +
                "\n\nEdit prefabs by double-clicking them (Prefab Mode). Edit Settings and Lesson in their scenes.", "OK");
        }

        [MenuItem("Idak Sawtak/Rebuild Screen/Email Verification Prefab", priority = 20)]
        private static void RebuildVerification()
        {
            if (CanRun() && ConfirmReplace("the email verification prefab")) BuildVerificationPrefab();
        }

        [MenuItem("Idak Sawtak/Rebuild Screen/Settings Delete Account Section", priority = 22)]
        private static void RebuildDeleteAccount()
        {
            if (!CanRun() || !ConfirmReplace("the Delete Account header, row and dialog in Settings.unity")) return;
            string returnTo = SceneManager.GetActiveScene().path;
            BuildDeleteAccountSection();
            Reopen(returnTo);
        }

        private static void BuildVerificationPrefab()
        {
            SaveAsPrefab(VerificationPrefabPath, "VerificationScreen",
                go => go.AddComponent<VerificationScreen>().BuildForPrefab());
        }

        private static void SaveAsPrefab(string path, string name, System.Action<GameObject> build)
        {
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            var preview = EditorSceneManager.NewPreviewScene();
            var go = new GameObject(name, typeof(RectTransform));
            SceneManager.MoveGameObjectToScene(go, preview);
            try
            {
                build(go);
                PrefabUtility.SaveAsPrefabAsset(go, path, out bool ok);
                if (ok) Debug.Log("[Screens] Saved " + path);
                else Debug.LogError("[Screens] Couldn't save " + path);
            }
            finally
            {
                Object.DestroyImmediate(go);
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        private static bool DeleteAccountSectionExists() =>
            SceneYaml.HasObjectNamed(SettingsScenePath, "DeleteAccountPanel");

        private static bool BuildDeleteAccountSection()
        {
            if (!File.Exists(SettingsScenePath))
            {
                Debug.LogError("[Screens] " + SettingsScenePath + " not found.");
                return false;
            }
            var scene = EditorSceneManager.OpenScene(SettingsScenePath, OpenSceneMode.Single);
            var controller = Object.FindFirstObjectByType<SettingsScreenController>(FindObjectsInactive.Include);
            if (controller == null)
            {
                Debug.LogError("[Screens] Settings.unity has no SettingsScreenController.");
                return false;
            }
            var data = new SerializedObject(controller);
            var logoutRow = data.FindProperty("logoutRow").objectReferenceValue as SettingsRowView;
            var logoutPanel = data.FindProperty("logoutPanel").objectReferenceValue as GameObject;
            if (logoutRow == null || logoutPanel == null)
            {
                Debug.LogError("[Screens] SettingsScreenController's Log Out row or dialog isn't assigned; can't copy their design.");
                return false;
            }

            foreach (var oldName in new[] { "AccountManagementHeader", "DeleteAccountRow" })
            {
                var old = logoutRow.transform.parent.Find(oldName);
                if (old != null) Object.DestroyImmediate(old.gameObject);
            }
            var oldPanel = logoutPanel.transform.parent.Find("DeleteAccountPanel");
            if (oldPanel != null) Object.DestroyImmediate(oldPanel.gameObject);

            var section = DeleteAccountSection.BuildInScene(controller.gameObject, logoutRow, logoutPanel);
            EditorUtility.SetDirty(section);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Screens] Saved the Delete Account section in " + SettingsScenePath);
            return true;
        }

        private static bool CanRun()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Editable Screens", "Exit Play Mode first.", "OK");
                return false;
            }
            return EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
        }

        private static bool ConfirmReplace(string what) => EditorUtility.DisplayDialog("Rebuild",
            "Replace " + what + " with a fresh copy?\n\nAny changes you made to it will be lost.", "Replace", "Cancel");

        private static void Reopen(string scenePath)
        {
            if (!string.IsNullOrEmpty(scenePath) && SceneManager.GetActiveScene().path != scenePath && File.Exists(scenePath))
                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        internal static List<string> Missing()
        {
            var missing = new List<string>();
            if (!File.Exists(VerificationPrefabPath)) missing.Add(VerificationPrefabPath);
            if (!DeleteAccountSectionExists()) missing.Add("Delete Account section in " + SettingsScenePath);
            if (!LessonSceneBuilder.LessonLayoutExists()) missing.Add("Lesson layout / Sima stage in Assets/Scenes/Lesson.unity");
            if (!LessonSceneBuilder.CharacterViewerExists()) missing.Add("Character viewer in Assets/Scenes/Lesson.unity");
            if (!LessonSceneBuilder.QuizSceneExists()) missing.Add(LessonSceneBuilder.QuizScenePath);
            return missing;
        }
    }

    public class EditableScreensBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var missing = EditableScreensBuilder.Missing();
            if (missing.Count > 0)
                throw new BuildFailedException("These screens aren't saved yet: " + string.Join("; ", missing) +
                                               ". Run Idak Sawtak > Build Editable Screens, then build again.");
        }
    }
}
