using System.IO;
using System.Linq;
using SawtakBeidak.Learning.Recognition.Dev;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace SawtakBeidak.EditorTools
{
    public static class RecognitionHarnessBuilder
    {
        private const string ScenePath = "Assets/Scenes/RecognitionTest.unity";

        [MenuItem("Idak Sawtak/Recognition/Build Recognition Test Scene", priority = 95)]
        public static void Build()
        {
            if (EditorApplication.isPlaying) return;
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Build Recognition Test Scene",
                    ScenePath + " already exists. Rebuild it? (It only contains generated objects.)", "Rebuild", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
            var cam = cameraGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 0;

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            AuthScreensBuilder.AssignDefaultUIActions(eventSystem.GetComponent<InputSystemUIInputModule>());

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)) { layer = 5 };
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var harnessGo = new GameObject("RecognitionTestHarness", typeof(RectTransform)) { layer = 5 };
            harnessGo.transform.SetParent(canvasGo.transform, false);
            var rt = (RectTransform)harnessGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            harnessGo.AddComponent<RecognitionTestHarness>();

            EditorSceneManager.SaveScene(scene, ScenePath);

            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == ScenePath))
            {
                scenes.Add(new EditorBuildSettingsScene(ScenePath, false));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
            Debug.Log("[Recognition] Built " + ScenePath + " (in Build Settings, disabled). Press Play to test in the Editor.");
        }
    }
}
