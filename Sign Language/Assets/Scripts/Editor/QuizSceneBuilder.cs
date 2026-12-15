using System.IO;
using System.Linq;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Learning.Quiz;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace SawtakBeidak.EditorTools
{
    public static partial class LessonSceneBuilder
    {
        public const string QuizScenePath = "Assets/Scenes/Quiz.unity";
        private const string QuizArtFolder = "Assets/Art/Quiz";
        private const string QuizViewPath = QuizArtFolder + "/QuizCharacterView.renderTexture";
        private const string FullHeartPath = "Assets/UI/Sprites/Roadmap/IconHeart.png";
        private const string BrokenHeartPath = "Assets/UI/Sprites/Roadmap/IconBrokenHeart.png";
        internal const string QuizStarPath = "Assets/UI/Sprites/Roadmap/IconStar.png";
        private static readonly string[] OffscreenMeshes = { "clothe_left_arm", "body_hand", "clothe_right_arm" };

        internal static bool QuizSceneExists() => File.Exists(QuizScenePath);

        [MenuItem("Idak Sawtak/Quiz/Build Quiz Scene", priority = 96)]
        public static void BuildQuizSceneMenu()
        {
            if (File.Exists(QuizScenePath) && !EditorUtility.DisplayDialog("Build Quiz Scene",
                    "Assets/Scenes/Quiz.unity already exists. Rebuild it?\n\nThis REPLACES the quiz layout and its Sima copy, " +
                    "including any edits you made in that scene.", "Rebuild", "Cancel"))
                return;
            if (BuildQuizScene())
                EditorUtility.DisplayDialog("Build Quiz Scene",
                    "Quiz.unity was created and added to Build Settings.\n\nEdit it in Edit Mode: Canvas > QuizLayout (panels are " +
                    "switched off; tick them to edit) and [CharacterStage] > Sima.\n\nOpen it from the Roadmap: Unit 1 · Level 3.", "OK");
        }

        internal static bool BuildQuizScene()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("Build Quiz Scene", "Exit Play Mode first.", "OK"); return false; }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PicoPrefabPath);
            if (prefab == null) { Debug.LogError("[Quiz] Sima prefab not found at " + PicoPrefabPath); return false; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;

            EnsureFolder(ArtFolder);
            EnsureFolder(QuizArtFolder);
            int rendererIndex = Ensure3DRenderer();
            var materialMap = BuildMaterialFallbacks();
            var library = AssetDatabase.LoadAssetAtPath<SignAnimationLibrary>(LibraryPath);
            if (library == null) Debug.LogWarning("[Quiz] SignAnimationLibrary not found at " + LibraryPath + "; Sima won't sign.");
            var view = AssetDatabase.LoadAssetAtPath<RenderTexture>(QuizViewPath);
            if (view == null)
            {
                view = new RenderTexture(1024, 1024, 24, RenderTextureFormat.ARGB32) { name = "QuizCharacterView", antiAliasing = 4 };
                AssetDatabase.CreateAsset(view, QuizViewPath);
            }
            var fullHeart = AssetDatabase.LoadAssetAtPath<Sprite>(FullHeartPath);
            var brokenHeart = AssetDatabase.LoadAssetAtPath<Sprite>(BrokenHeartPath);
            EnsureCameraUsageDescription();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
            var mainCam = cameraGo.GetComponent<Camera>();
            mainCam.orthographic = true;
            mainCam.clearFlags = CameraClearFlags.SolidColor;
            mainCam.backgroundColor = new Color(0.165f, 0.106f, 0.271f);
            mainCam.cullingMask = 0;
            cameraGo.transform.position = new Vector3(0f, 0f, -10f);

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            AuthScreensBuilder.AssignDefaultUIActions(eventSystem.GetComponent<InputSystemUIInputModule>());

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)) { layer = UILayer };
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var screen = canvasGo.AddComponent<QuizScreen>();

            var stage = new GameObject(StageName);
            stage.transform.position = StagePosition;
            var pico = (GameObject)PrefabUtility.InstantiatePrefab(prefab, stage.transform);
            pico.name = "Sima";
            pico.transform.localPosition = Vector3.zero;
            pico.transform.localRotation = Quaternion.identity;
            SetLayerRecursive(pico.transform, CharacterLayer);
            foreach (var mesh in pico.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (OffscreenMeshes.Contains(mesh.name)) mesh.updateWhenOffscreen = true;

            var light = new GameObject("KeyLight").AddComponent<Light>();
            light.transform.SetParent(stage.transform, false);
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(30f, 160f, 0f);
            light.cullingMask = 1 << CharacterLayer;
            light.intensity = 1.1f;

            var charCamGo = new GameObject("CharacterCamera");
            charCamGo.transform.SetParent(stage.transform, false);
            var charCam = charCamGo.AddComponent<Camera>();
            charCam.clearFlags = CameraClearFlags.SolidColor;
            charCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            charCam.cullingMask = 1 << CharacterLayer;
            charCam.fieldOfView = 30f;
            charCam.nearClipPlane = 0.05f;
            charCam.farClipPlane = 20f;
            charCam.targetTexture = view;
            var camData = charCam.GetUniversalAdditionalCameraData();
            if (rendererIndex >= 0) camData.SetRenderer(rendererIndex);
            camData.renderPostProcessing = false;
            var orbit = charCamGo.AddComponent<CharacterOrbitCamera>();

            var controller = stage.AddComponent<SignCharacterController>();
            controller.SetUpSceneStage(prefab, library, materialMap, rendererIndex, pico, charCam, view);

            screen.SetUpScene(controller, orbit, view, fullHeart, brokenHeart, AssetDatabase.LoadAssetAtPath<Sprite>(QuizStarPath));

            EditorUtility.SetDirty(screen);
            EditorUtility.SetDirty(controller);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, QuizScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(s => s.path == QuizScenePath))
            {
                scenes.Add(new EditorBuildSettingsScene(QuizScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Quiz] Built " + QuizScenePath + " and added it to Build Settings.");
            return true;
        }
    }
}
