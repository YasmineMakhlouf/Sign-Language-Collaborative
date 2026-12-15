using System.IO;
using SawtakBeidak.AppSettings;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.EditorTools
{
    internal static class SettingsCleanupBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string ScenePath = "Assets/Scenes/Settings.unity";
        private const string RowName = "ReduceMotionRow";

        [MenuItem("Idak Sawtak/Settings/Remove Reduce Motion (keeps your edits)", priority = 210)]
        public static void Menu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorUtility.DisplayDialog(Title, Apply(), "OK");
        }

        internal static string Apply()
        {
            if (!File.Exists(ScenePath)) return "Settings: scene not found.";
            var scene = FollowersBuilder.OpenForPatch(ScenePath);
            if (FollowersBuilder.FindIn<SettingsScreenController>(scene) == null) return "Settings: screen controller not found (skipped).";
            Transform row = null;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == RowName) { row = t; break; }
            if (row == null) return "Settings: Reduce motion is already removed.";
            var parent = row.parent as RectTransform;
            var instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(row.gameObject);
            Object.DestroyImmediate(instanceRoot != null && instanceRoot.transform == row ? instanceRoot : row.gameObject);
            if (parent != null) LayoutRebuilder.ForceRebuildLayoutImmediate(parent);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            return "Settings: Reduce motion row removed; Text size moves up under Accessibility.";
        }
    }
}
