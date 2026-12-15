using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    public static class UsernameSetupBuilder
    {
        private const string Title = "Idak Sawtak";
        private const string ScenePath = "Assets/Scenes/UsernameSetup.unity";

        [MenuItem("Idak Sawtak/Auth/Build Username Setup Scene", priority = 60)]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog(Title,
                    "UsernameSetup.unity already exists and will be regenerated (manual edits in it are lost).", "Regenerate", "Cancel"))
                return;
            try
            {
                if (!AuthScreensBuilder.BuildUsernameSetupScene(ScenePath))
                {
                    EditorUtility.DisplayDialog(Title, "UsernameSetup.unity couldn't be built. Details are in the Console.", "OK");
                    return;
                }
                var scenes = EditorBuildSettings.scenes.ToList();
                if (scenes.All(s => s.path != ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog(Title, "Failed: " + e.Message, "OK");
                return;
            }
            EditorUtility.DisplayDialog(Title, "UsernameSetup.unity is ready and in Build Settings.", "OK");
        }
    }
}
