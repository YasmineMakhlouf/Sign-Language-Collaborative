using System.IO;
using System.Linq;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Learning.Lessons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SawtakBeidak.EditorTools
{
    public static partial class LessonSceneBuilder
    {
        private const string StageName = "[CharacterStage]";
        private const string CharacterViewPath = ArtFolder + "/CharacterView.renderTexture";
        private const int CharacterLayer = 31;
        public const string CharacterLayerName = "Character";
        private static readonly Vector3 StagePosition = new Vector3(-3f, 0f, 0f);

        [InitializeOnLoadMethod]
        private static void EnsureCharacterLayerName()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return;
            var tags = new SerializedObject(assets[0]);
            var layers = tags.FindProperty("layers");
            if (layers == null || layers.arraySize <= CharacterLayer) return;
            var slot = layers.GetArrayElementAtIndex(CharacterLayer);
            if (!string.IsNullOrEmpty(slot.stringValue)) return;
            slot.stringValue = CharacterLayerName;
            tags.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Lessons] Named layer {CharacterLayer} \"{CharacterLayerName}\" (Sima's layer).");
        }

        [MenuItem("Idak Sawtak/Lessons/Rebuild Editable Lesson Layout", priority = 91)]
        public static void BuildEditableLayout() => BuildEditableLayout(askBeforeReplacing: true, showDone: true);

        internal static bool LessonLayoutExists()
        {
            return SceneYaml.HasObjectNamed(ScenePath, "LessonLayout") && SceneYaml.HasObjectNamed(ScenePath, StageName);
        }

        internal static bool CharacterViewerExists()
        {
            return SceneYaml.HasObjectNamed(ScenePath, "CharacterViewer");
        }

        internal static bool AddCharacterViewerToScene()
        {
            if (!LessonLayoutExists()) return false;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var screen = Object.FindFirstObjectByType<LessonScreen>(FindObjectsInactive.Include);
            if (screen == null) return false;
            var stage = new SerializedObject(screen).FindProperty("sceneCharacter").objectReferenceValue as SignCharacterController;
            var stageData = stage != null ? new SerializedObject(stage) : null;
            var cam = stageData?.FindProperty("sceneCamera").objectReferenceValue as Camera;
            var view = stageData?.FindProperty("sceneTexture").objectReferenceValue as RenderTexture;
            if (cam == null)
            {
                Debug.LogError("[Lessons] Couldn't find CharacterCamera on the scene's SignCharacterController.");
                return false;
            }
            if (!screen.AddCharacterViewerInEditor(cam, view)) return false;
            EditorUtility.SetDirty(screen);
            EditorUtility.SetDirty(cam.gameObject);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[Lessons] Added the character viewer to " + ScenePath + " (nothing else changed).");
            return true;
        }

        internal static bool BuildEditableLayout(bool askBeforeReplacing, bool showDone)
        {
            const string title = "Build Editable Lesson Layout";
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog(title, "Exit Play Mode first.", "OK");
                return false;
            }
            if (!File.Exists(ScenePath))
            {
                EditorUtility.DisplayDialog(title, "Assets/Scenes/Lesson.unity doesn't exist. Run Build Lesson Scene first.", "OK");
                return false;
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PicoPrefabPath);
            if (prefab == null)
            {
                EditorUtility.DisplayDialog(title, "Sima's prefab wasn't found at " + PicoPrefabPath + ".", "OK");
                return false;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var screen = Object.FindFirstObjectByType<LessonScreen>(FindObjectsInactive.Include);
            if (screen == null)
            {
                EditorUtility.DisplayDialog(title, "The Lesson scene has no LessonScreen. Run Build Lesson Scene first.", "OK");
                return false;
            }

            var screenData = new SerializedObject(screen);
            bool hasLayout = screenData.FindProperty("layoutRoot").objectReferenceValue != null;
            var oldStage = scene.GetRootGameObjects().FirstOrDefault(g => g.name == StageName);
            if (!askBeforeReplacing && (hasLayout || oldStage != null))
            {
                Debug.LogWarning("[Lessons] " + ScenePath + " already has a lesson layout or Sima stage; it was left untouched. " +
                                 "Use Idak Sawtak > Lessons > Rebuild Editable Lesson Layout to replace it on purpose.");
                return false;
            }
            if (askBeforeReplacing && (hasLayout || oldStage != null) && !EditorUtility.DisplayDialog(title,
                    "The Lesson scene already has a saved layout and/or character stage.\n\n" +
                    "Rebuilding REPLACES them, including any changes you made to them (UI edits, Sima's pose).",
                    "Replace", "Cancel"))
                return false;

            EnsureFolder(ArtFolder);
            int rendererIndex = Ensure3DRenderer();
            var materialMap = BuildMaterialFallbacks();
            var library = AssetDatabase.LoadAssetAtPath<SignAnimationLibrary>(LibraryPath);
            var view = EnsureCharacterView();

            screen.BuildLayoutInEditor();

            if (oldStage != null) Object.DestroyImmediate(oldStage);
            var stage = new GameObject(StageName);
            stage.transform.position = StagePosition;

            var pico = (GameObject)PrefabUtility.InstantiatePrefab(prefab, stage.transform);
            pico.name = "Sima";
            pico.transform.localPosition = Vector3.zero;
            pico.transform.localRotation = Quaternion.identity;
            SetLayerRecursive(pico.transform, CharacterLayer);

            var light = new GameObject("KeyLight").AddComponent<Light>();
            light.transform.SetParent(stage.transform, false);
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(30f, 160f, 0f);
            light.cullingMask = 1 << CharacterLayer;
            light.intensity = 1.1f;

            var cameraGo = new GameObject("CharacterCamera");
            cameraGo.transform.SetParent(stage.transform, false);
            var cam = cameraGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << CharacterLayer;
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 20f;
            cam.targetTexture = view;
            var cameraData = cam.GetUniversalAdditionalCameraData();
            if (rendererIndex >= 0) cameraData.SetRenderer(rendererIndex);
            cameraData.renderPostProcessing = false;

            var controller = stage.AddComponent<SignCharacterController>();
            controller.SetUpSceneStage(prefab, library, materialMap, rendererIndex, pico, cam, view);
            screen.UseSceneCharacter(controller, view);
            screen.AddCharacterViewerInEditor(cam, view);

            EditorUtility.SetDirty(controller);
            EditorUtility.SetDirty(screen);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = pico;
            EditorGUIUtility.PingObject(pico);

            Debug.Log("[Lessons] Saved the editable lesson layout and Sima's stage in " + ScenePath + ".");
            if (!showDone) return true;
            EditorUtility.DisplayDialog(title,
                "Done. In the Hierarchy:\n\n" +
                "• Canvas > LessonLayout: the lesson UI (sample text; real content loads at runtime).\n" +
                "• [CharacterStage] > Sima: her full skeleton. Search \"RightHand\" to reach the finger bones.\n" +
                "  She stands just left of the lesson UI: double-click Sima in the Hierarchy to frame her.\n\n" +
                "Edit Sima in this scene only. Don't apply changes to the Sima prefab.", "OK");
            return true;
        }

        private static RenderTexture EnsureCharacterView()
        {
            var view = AssetDatabase.LoadAssetAtPath<RenderTexture>(CharacterViewPath);
            if (view != null) return view;
            view = new RenderTexture(1024, 1024, 24, RenderTextureFormat.ARGB32) { name = "CharacterView", antiAliasing = 4 };
            AssetDatabase.CreateAsset(view, CharacterViewPath);
            return view;
        }

        private static void SetLayerRecursive(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            foreach (Transform child in t) SetLayerRecursive(child, layer);
        }
    }
}
