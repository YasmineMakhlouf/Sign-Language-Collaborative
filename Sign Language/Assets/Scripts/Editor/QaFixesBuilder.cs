using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SawtakBeidak.EditorTools
{
    internal static class QaFixesBuilder
    {
        private const string Title = "QA fixes";
        private const string GamesScene = "Assets/Scenes/Games.unity";
        private const string GoalNodePrefab = "Assets/Prefabs/Roadmap/GoalNode.prefab";

        [MenuItem("Idak Sawtak/Fixes/Apply QA Fixes (keeps your edits)", priority = 233)]
        private static void ApplyMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            string previous = EditorSceneManager.GetActiveScene().path;
            var report = new StringBuilder();
            FixPhoneNotificationsRow(report);
            RemoveGoalNodeButton(report);
            RemoveOldLevelArrows(report);
            if (!string.IsNullOrEmpty(previous) && File.Exists(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);

            string summary = report.Length > 0 ? report.ToString() : "Everything was already up to date. Nothing was changed.";
            Debug.Log("[QA fixes]\n" + summary);
            EditorUtility.DisplayDialog(Title, summary, "OK");
        }

        private static void FixPhoneNotificationsRow(StringBuilder report)
        {
            string path = GamificationBuilder.NotificationSettingsScene;
            if (!File.Exists(path)) { report.AppendLine("• NotificationSettings.unity not found; skipped the Phone notifications row."); return; }
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var rows = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                .Where(t => t.name.EndsWith("Row", System.StringComparison.Ordinal)).ToList();
            var pushRow = rows.FirstOrDefault(t => t.name == "PushRow");
            var reference = rows.FirstOrDefault(t => t.name == "EnabledRow") ?? rows.FirstOrDefault(t => t.name != "PushRow" && t.parent == pushRow?.parent);
            if (pushRow == null || reference == null) { report.AppendLine("• Phone notifications row or a reference row wasn't found; skipped."); return; }

            int changed = 0;
            foreach (var part in new[] { "Title", "Description" })
            {
                var target = Label(pushRow, part);
                var source = Label(reference, part);
                if (target == null || source == null) continue;
                if (target.font == source.font && target.fontSharedMaterial == source.fontSharedMaterial) continue;
                Undo.RecordObject(target, "Match settings row font");
                target.font = source.font;
                target.fontSharedMaterial = source.fontSharedMaterial;
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
                changed++;
            }
            if (changed == 0) return;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            report.AppendLine($"• NotificationSettings.unity: the Phone notifications row now uses the same font as the other rows ({changed} text(s)).");
        }

        private static TMP_Text Label(Transform row, string name) =>
            row.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t => t.name == name);

        private static void RemoveGoalNodeButton(StringBuilder report)
        {
            if (!File.Exists(GoalNodePrefab)) { report.AppendLine("• GoalNode.prefab not found; skipped."); return; }
            var root = PrefabUtility.LoadPrefabContents(GoalNodePrefab);
            try
            {
                var button = root.GetComponent<Button>();
                if (button == null) return;
                Object.DestroyImmediate(button, true);
                PrefabUtility.SaveAsPrefabAsset(root, GoalNodePrefab);
                report.AppendLine("• GoalNode.prefab: removed the Button that had no action (the trophy looks and sits exactly as before).");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void RemoveOldLevelArrows(StringBuilder report)
        {
            if (!File.Exists(GamesScene)) { report.AppendLine("• Games.unity not found; skipped the old level arrows."); return; }
            var scene = EditorSceneManager.OpenScene(GamesScene, OpenSceneMode.Single);
            var arrows = new List<GameObject>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if ((t.name == "PreviousLevelButton" || t.name == "NextLevelButton") && t.parent != null && t.parent.name == "LevelBar")
                        arrows.Add(t.gameObject);
            if (arrows.Count == 0) return;
            foreach (var arrow in arrows) Undo.DestroyObjectImmediate(arrow);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            report.AppendLine($"• Games.unity: removed the hidden, unused ◀ ▶ level buttons ({arrows.Count}).");
        }
    }
}
