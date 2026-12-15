using System.Linq;
using SawtakBeidak.Learning.Character;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SawtakBeidak.EditorTools
{
    public static partial class LessonSceneBuilder
    {
        internal const string ReviewArtFolder = "Assets/Art/Review";
        internal const string ReviewViewPath = ReviewArtFolder + "/ReviewCharacterView.renderTexture";

        internal static SignCharacterController EnsureReviewCharacterStage(Scene scene, out RenderTexture view, out CharacterOrbitCamera orbit)
        {
            orbit = null;
            view = AssetDatabase.LoadAssetAtPath<RenderTexture>(ReviewViewPath);
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == StageName)
                {
                    var existing = root.GetComponent<SignCharacterController>();
                    if (existing != null)
                    {
                        orbit = root.GetComponentInChildren<CharacterOrbitCamera>(true);
                        return existing;
                    }
                }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PicoPrefabPath);
            if (prefab == null) { Debug.LogError("[Detailed Progress] Sima prefab not found at " + PicoPrefabPath); return null; }
            EnsureFolder(ArtFolder);
            EnsureFolder(ReviewArtFolder);
            int rendererIndex = Ensure3DRenderer();
            var materialMap = BuildMaterialFallbacks();
            var library = AssetDatabase.LoadAssetAtPath<SignAnimationLibrary>(LibraryPath);
            if (library == null) Debug.LogWarning("[Detailed Progress] SignAnimationLibrary not found at " + LibraryPath + "; Sima won't sign.");
            if (view == null)
            {
                view = new RenderTexture(1024, 1024, 24, RenderTextureFormat.ARGB32) { name = "ReviewCharacterView", antiAliasing = 4 };
                AssetDatabase.CreateAsset(view, ReviewViewPath);
            }

            var previous = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);
            var stage = new GameObject(StageName);
            stage.transform.position = StagePosition + new Vector3(0f, -60f, 0f);
            var sima = (GameObject)PrefabUtility.InstantiatePrefab(prefab, stage.transform);
            sima.name = "Sima";
            sima.transform.localPosition = Vector3.zero;
            sima.transform.localRotation = Quaternion.identity;
            SetLayerRecursive(sima.transform, CharacterLayer);
            foreach (var mesh in sima.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (OffscreenMeshes.Contains(mesh.name)) mesh.updateWhenOffscreen = true;

            var light = new GameObject("KeyLight").AddComponent<Light>();
            light.transform.SetParent(stage.transform, false);
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(30f, 160f, 0f);
            light.cullingMask = 1 << CharacterLayer;
            light.intensity = 1.1f;

            var camGo = new GameObject("CharacterCamera");
            camGo.transform.SetParent(stage.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.cullingMask = 1 << CharacterLayer;
            cam.fieldOfView = 30f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 20f;
            cam.targetTexture = view;
            var camData = cam.GetUniversalAdditionalCameraData();
            if (rendererIndex >= 0) camData.SetRenderer(rendererIndex);
            camData.renderPostProcessing = false;
            cam.enabled = false;
            orbit = camGo.AddComponent<CharacterOrbitCamera>();

            var controller = stage.AddComponent<SignCharacterController>();
            var framing = new SerializedObject(controller);
            framing.FindProperty("cameraDistance").floatValue = 1.6f;
            framing.FindProperty("aimHeight").floatValue = 0.25f;
            framing.ApplyModifiedPropertiesWithoutUndo();
            controller.SetUpSceneStage(prefab, library, materialMap, rendererIndex, sima, cam, view);

            foreach (var root in scene.GetRootGameObjects())
                foreach (var other in root.GetComponentsInChildren<Camera>(true))
                    if (other != cam) other.cullingMask &= ~(1 << CharacterLayer);

            EditorUtility.SetDirty(controller);
            if (previous.IsValid() && previous != scene) SceneManager.SetActiveScene(previous);
            return controller;
        }
    }
}
