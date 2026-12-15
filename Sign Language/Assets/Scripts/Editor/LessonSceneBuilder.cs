using System.Collections.Generic;
using System.IO;
using System.Linq;
using SawtakBeidak.Core;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Learning.Lessons;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SawtakBeidak.EditorTools
{
    public static partial class LessonSceneBuilder
    {
        private const string ScenePath = "Assets/Scenes/Lesson.unity";
        private const string ArtFolder = "Assets/Art/Lesson";
        private const string FallbackFolder = ArtFolder + "/PicoChanURP";
        private const string MaterialMapPath = ArtFolder + "/PicoChanMaterialMap.asset";
        private const string LibraryPath = ArtFolder + "/SignAnimationLibrary.asset";
        private const string RendererPath = "Assets/Settings/Universal3DRenderer.asset";
        private const string PicoPrefabPath = "Assets/Picola/PicoChan/Prefabs/PicoChan.prefab";
        private const string PicoMaterialsFolder = "Assets/Picola/PicoChan/Materials";
        private const int UILayer = 5;

        [MenuItem("Idak Sawtak/Lessons/Build Lesson Scene", priority = 90)]
        public static void Build()
        {
            if (EditorApplication.isPlaying) return;
            if (File.Exists(ScenePath) && !EditorUtility.DisplayDialog("Build Lesson Scene",
                    "Assets/Scenes/Lesson.unity already exists. Rebuild it from scratch?\n\nThis DELETES the saved lesson layout " +
                    "and Sima's stage, including your edits (run Idak Sawtak > Build Editable Screens again afterwards).",
                    "Rebuild", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EnsureFolder(ArtFolder);
            int rendererIndex = Ensure3DRenderer();
            var materialMap = BuildMaterialFallbacks();
            var library = AssetDatabase.LoadAssetAtPath<SignAnimationLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<SignAnimationLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }
            EnsureCameraUsageDescription();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera", typeof(Camera)) { tag = "MainCamera" };
            var cam = cameraGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.165f, 0.106f, 0.271f);
            cam.cullingMask = 0;
            cameraGo.transform.position = new Vector3(0f, 0f, -10f);

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            AuthScreensBuilder.AssignDefaultUIActions(eventSystem.GetComponent<InputSystemUIInputModule>());

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)) { layer = UILayer };
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var screen = canvasGo.AddComponent<LessonScreen>();
            var serialized = new SerializedObject(screen);
            serialized.FindProperty("characterPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(PicoPrefabPath);
            serialized.FindProperty("signLibrary").objectReferenceValue = library;
            serialized.FindProperty("materialFallbacks").objectReferenceValue = materialMap;
            serialized.FindProperty("characterRendererIndex").intValue = rendererIndex;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            RegisterInBuildSettings();
            AssetDatabase.SaveAssets();

            Debug.Log($"[Lessons] Built {ScenePath}. Character renderer index: {rendererIndex}. " +
                      $"Toon shader installed: {ToonShaderInstalled()}.");
            EditorUtility.DisplayDialog("Build Lesson Scene",
                "Lesson scene created and added to Build Settings.\n\nOpen it from the Roadmap: tap Unit 1 · Level 1 in Play mode.", "OK");
        }

        private static int Ensure3DRenderer()
        {
            var pipeline = (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
            if (pipeline == null)
            {
                Debug.LogWarning("[Lessons] No URP asset is active; the character camera will use the default renderer.");
                return -1;
            }

            var so = new SerializedObject(pipeline);
            var list = so.FindProperty("m_RendererDataList");
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue is UniversalRendererData) return i;

            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(data, RendererPath);
            }
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = data;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            Debug.Log($"[Lessons] Added {RendererPath} to {AssetDatabase.GetAssetPath(pipeline)} as renderer {list.arraySize - 1} " +
                      "(the 2D renderer stays the default).");
            return list.arraySize - 1;
        }

        private static bool ToonShaderInstalled()
        {
            var material = AssetDatabase.FindAssets("t:Material", new[] { PicoMaterialsFolder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)))
                .FirstOrDefault(m => m != null);
            return material != null && material.shader != null && material.shader.isSupported &&
                   material.shader.name != "Hidden/InternalErrorShader";
        }

        private static CharacterMaterialMap BuildMaterialFallbacks()
        {
            EnsureFolder(FallbackFolder);
            var map = AssetDatabase.LoadAssetAtPath<CharacterMaterialMap>(MaterialMapPath);
            if (map == null)
            {
                map = ScriptableObject.CreateInstance<CharacterMaterialMap>();
                AssetDatabase.CreateAsset(map, MaterialMapPath);
            }
            map.pairs.Clear();

            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null)
            {
                Debug.LogWarning("[Lessons] URP Unlit shader not found; no stand-in materials created.");
                return map;
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { PicoMaterialsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var original = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (original == null) continue;

                var (texture, color) = ReadSavedTextureAndColor(original);
                string fallbackPath = $"{FallbackFolder}/{original.name}_URP.mat";
                var fallback = AssetDatabase.LoadAssetAtPath<Material>(fallbackPath);
                if (fallback == null)
                {
                    fallback = new Material(unlit);
                    AssetDatabase.CreateAsset(fallback, fallbackPath);
                }
                fallback.shader = unlit;
                fallback.SetTexture("_BaseMap", texture);
                fallback.SetColor("_BaseColor", color);
                fallback.SetFloat("_Cull", 0f);

                string n = original.name.ToLowerInvariant();
                bool transparent = n.Contains("eye_h") || n.Contains("lens") || original.renderQueue >= 2450;
                SetTransparent(fallback, transparent);
                EditorUtility.SetDirty(fallback);
                map.pairs.Add(new CharacterMaterialMap.Pair { originalName = original.name, replacement = fallback });
            }
            EditorUtility.SetDirty(map);
            return map;
        }

        private static (Texture texture, Color color) ReadSavedTextureAndColor(Material material)
        {
            var so = new SerializedObject(material);
            var textures = so.FindProperty("m_SavedProperties.m_TexEnvs");
            Texture main = null, any = null;
            for (int i = 0; textures != null && i < textures.arraySize; i++)
            {
                var entry = textures.GetArrayElementAtIndex(i);
                string name = entry.FindPropertyRelative("first").stringValue;
                var texture = entry.FindPropertyRelative("second.m_Texture").objectReferenceValue as Texture;
                if (texture == null) continue;
                if (name == "_MainTex" || name == "_BaseMap") { main = texture; break; }
                if (any == null && name != "_HighColor_Tex" && !name.Contains("Normal")) any = texture;
            }

            Color color = Color.white;
            var colors = so.FindProperty("m_SavedProperties.m_Colors");
            for (int i = 0; colors != null && i < colors.arraySize; i++)
            {
                var entry = colors.GetArrayElementAtIndex(i);
                string name = entry.FindPropertyRelative("first").stringValue;
                if (name == "_BaseColor" || name == "_Color")
                {
                    color = entry.FindPropertyRelative("second").colorValue;
                    break;
                }
            }
            return (main ?? any, color);
        }

        private static void SetTransparent(Material material, bool transparent)
        {
            material.SetFloat("_Surface", transparent ? 1f : 0f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", transparent ? (float)BlendMode.SrcAlpha : (float)BlendMode.One);
            material.SetFloat("_DstBlend", transparent ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero);
            material.SetFloat("_ZWrite", transparent ? 0f : 1f);
            material.SetOverrideTag("RenderType", transparent ? "Transparent" : "Opaque");
            if (transparent) material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            else material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = transparent ? (int)RenderQueue.Transparent : -1;
        }

        private static void EnsureCameraUsageDescription()
        {
            if (string.IsNullOrWhiteSpace(PlayerSettings.iOS.cameraUsageDescription))
                PlayerSettings.iOS.cameraUsageDescription = LessonBuildSetup.CameraUsageText;
        }

        private static void RegisterInBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == ScenePath)) return;
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    public class LessonBuildSetup : IPreprocessBuildWithReport
    {
        public const string CameraUsageText = "Idak Sawtak uses the camera so you can practice signs. Video stays on your phone.";

        public int callbackOrder => 901;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.iOS && string.IsNullOrWhiteSpace(PlayerSettings.iOS.cameraUsageDescription))
                PlayerSettings.iOS.cameraUsageDescription = CameraUsageText;
        }
    }
}
