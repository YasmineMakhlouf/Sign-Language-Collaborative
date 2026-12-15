using System.IO;
using SawtakBeidak.Notifications;
using SawtakBeidak.Profile.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SawtakBeidak.EditorTools
{
    internal static class PushSettingsBuilder
    {
        private const string OldInAppNote = "These notifications appear inside the app.";
        private const string NewInAppNote = "These notifications appear in the app, and on this phone when phone notifications are on.";

        [MenuItem("Idak Sawtak/Push/Add Phone Notifications Setting (keeps your edits)", priority = 260)]
        private static void Apply()
        {
            string scenePath = GamificationBuilder.NotificationSettingsScene;
            if (!File.Exists(scenePath))
            {
                EditorUtility.DisplayDialog("Push notifications",
                    "NotificationSettings.unity doesn't exist yet. Build it first with Idak Sawtak > Gamification > Build Leaderboard + Notifications Scenes.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var controller = Object.FindFirstObjectByType<NotificationSettingsScreenController>();
            if (controller == null)
            {
                EditorUtility.DisplayDialog("Push notifications", "NotificationSettingsScreenController wasn't found in the scene.", "OK");
                return;
            }

            var serialized = new SerializedObject(controller);
            var pushProperty = serialized.FindProperty("pushSwitch");
            if (pushProperty.objectReferenceValue != null)
            {
                EditorUtility.DisplayDialog("Push notifications", "The Phone notifications row is already in the scene. Nothing was changed.", "OK");
                return;
            }

            var enabledSwitch = serialized.FindProperty("enabledSwitch").objectReferenceValue as ToggleSwitch;
            var enabledRow = RowOf(enabledSwitch);
            if (enabledRow == null)
            {
                EditorUtility.DisplayDialog("Push notifications", "The 'All notifications' row wasn't found, so the new row has no place to go.", "OK");
                return;
            }

            ProfileBuilder.LoadAssets();
            var toggle = CommunityBuilder.SwitchRow(enabledRow.parent, CommunityBuilder.EnsurePrefabs(false), "PushRow",
                "Phone notifications", "Show notifications on this phone, even when the app is closed.");
            var pushRow = RowOf(toggle);
            pushRow.gameObject.AddComponent<CanvasGroup>();
            pushRow.SetSiblingIndex(enabledRow.GetSiblingIndex() + 1);
            pushProperty.objectReferenceValue = toggle;
            serialized.ApplyModifiedProperties();

            foreach (var label in controller.GetComponentsInChildren<TMP_Text>(true))
                if (label.name == "InAppNote" && label.text == OldInAppNote)
                {
                    Undo.RecordObject(label, "Update note");
                    label.text = NewInAppNote;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(label);
                }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Push] Added the Phone notifications row to " + scenePath + ".");
            EditorUtility.DisplayDialog("Push notifications",
                "Added the 'Phone notifications' row under 'All notifications'. It is a normal scene object: move or restyle it in the Scene view.", "OK");
        }

        private static Transform RowOf(Component toggle)
        {
            if (toggle == null) return null;
            for (var t = toggle.transform; t != null && t.parent != null; t = t.parent)
                if (t.parent.GetComponent<VerticalLayoutGroup>() != null) return t;
            return null;
        }
    }
}
