using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.Roadmap;
using SawtakBeidak.SignUniverse;
using SawtakBeidak.SignUniverse.UI;
using SawtakBeidak.Theming;
using SawtakBeidak.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using P = SawtakBeidak.EditorTools.ProfileBuilder;

namespace SawtakBeidak.EditorTools
{
    public static partial class SignUniverseBuilder
    {
        private const string Title = "Sign Universe";
        private const string ScenePath = "Assets/Scenes/SignUniverse.unity";
        private const string CommunityScenePath = "Assets/Scenes/Community.unity";
        private const string ArtFolder = LessonSceneBuilder.UniverseArtFolder;
        private const string PrefabFolder = "Assets/Prefabs/SignUniverse";
        private const string GlowSpritePath = ArtFolder + "/GlowDot.png";
        private const string HoloMaterialPath = ArtFolder + "/HoloSphere.mat";
        private const string GlowMaterialPath = ArtFolder + "/Glow.mat";
        private const string LabelMaterialPath = ArtFolder + "/UniverseLabelText.mat";
        private const string LabelPrefabPath = PrefabFolder + "/UniverseNameLabel.prefab";
        private const string HoloShader = "SawtakBeidak/Universe/Holo Sphere";
        private const string GlowShader = "SawtakBeidak/Universe/Glow Additive";
        private const float Radius = 2f;
        private const float Side = 60f;
        private const int StripSlots = ArabicNameSpeller.MaxLetters;
        private const int CharacterLayer = 31;
        private const int UILayer = 5;

        private static readonly Color Night = P.Hex("#0B0820");
        private static readonly Color Purple = P.Hex("#9B6BF2");
        private static readonly Color DeepPurple = P.Hex("#5B3BC4");
        private static readonly Color Cyan = P.Hex("#4FE3FF");
        private static readonly Color CardFill = new Color(0.09f, 0.06f, 0.2f, 0.94f);
        private static readonly Color CardBorder = new Color(0.55f, 0.42f, 1f, 0.75f);
        private static readonly Color Soft = new Color(1f, 1f, 1f, 0.72f);
        private static readonly Color Pink = P.Hex("#FF9EB5");

        private static TMP_FontAsset arabicBold, arabicRegular;
        private static Sprite glowSprite;
        private static Material holoMaterial, glowMaterial, labelMaterial;

        [MenuItem("Idak Sawtak/Community/Apply Sign Universe (keeps your edits)", priority = 193)]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var report = new StringBuilder();
            string step = "loading assets";
            try
            {
                EditorUtility.DisplayProgressBar(Title, "Assets…", 0.1f);
                P.LoadAssets();
                LoadFonts();
                EnsureAssets(report);

                step = "building SignUniverse.unity";
                EditorUtility.DisplayProgressBar(Title, "SignUniverse.unity…", 0.4f);
                BuildScene(report);

                step = "updating Build Settings";
                RegisterScene(report);

                step = "adding the entry to Community.unity";
                EditorUtility.DisplayProgressBar(Title, "Community.unity…", 0.8f);
                PatchCommunity(report);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorUtility.ClearProgressBar();
                var active = SceneManager.GetActiveScene();
                bool discarded = false;
                if (!File.Exists(ScenePath) && string.IsNullOrEmpty(active.path))
                {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    discarded = true;
                }
                EditorUtility.DisplayDialog(Title, $"Failed while {step}.\n\n{e.GetType().Name}: {e.Message}" +
                    (discarded ? "\n\nThe half-built, unsaved scene was discarded. Nothing was saved." : ""), "OK");
                return;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            Debug.Log("[Sign Universe] " + report);
            EditorUtility.DisplayDialog(Title, report.Length > 0 ? report.ToString() : "Everything was already in place. Nothing changed.", "OK");
        }

        [MenuItem("Idak Sawtak/Community/Open Sign Universe Scene", priority = 194)]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath)) EditorUtility.DisplayDialog(Title, "Run Apply Sign Universe first.", "OK");
            else if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        private static void LoadFonts()
        {
            arabicBold = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(GamesBuilder.ArabicBoldFontPath);
            arabicRegular = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Fonts/Almarai-Regular SDF.asset") ?? arabicBold;
            if (arabicBold == null) throw new InvalidOperationException("Almarai Bold SDF not found at " + GamesBuilder.ArabicBoldFontPath + ".");
        }

        private static void EnsureAssets(StringBuilder report)
        {
            EnsureFolder("Assets/Art");
            EnsureFolder(ArtFolder);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(PrefabFolder);

            if (!File.Exists(GlowSpritePath))
            {
                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float core = Mathf.Clamp01(1f - r / 0.28f);
                        float halo = Mathf.Pow(Mathf.Clamp01(1f - r), 2.2f);
                        float a = Mathf.Clamp01(core * 0.9f + halo * 0.75f);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                File.WriteAllBytes(GlowSpritePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(GlowSpritePath);
                var importer = (TextureImporter)AssetImporter.GetAtPath(GlowSpritePath);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 64;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
                report.AppendLine("• Created " + GlowSpritePath);
            }
            glowSprite = AssetDatabase.LoadAssetAtPath<Sprite>(GlowSpritePath);

            holoMaterial = EnsureMaterial(HoloMaterialPath, HoloShader, report, null);
            glowMaterial = EnsureMaterial(GlowMaterialPath, GlowShader, report, m => m.SetTexture("_MainTex", glowSprite != null ? glowSprite.texture : null));

            labelMaterial = AssetDatabase.LoadAssetAtPath<Material>(LabelMaterialPath);
            if (labelMaterial == null)
            {
                labelMaterial = new Material(arabicBold.material) { name = "UniverseLabelText" };
                labelMaterial.EnableKeyword("UNDERLAY_ON");
                labelMaterial.SetColor("_UnderlayColor", new Color(0.45f, 0.2f, 1f, 0.85f));
                labelMaterial.SetFloat("_UnderlaySoftness", 0.7f);
                labelMaterial.SetFloat("_UnderlayDilate", 0.5f);
                labelMaterial.SetFloat("_UnderlayOffsetX", 0f);
                labelMaterial.SetFloat("_UnderlayOffsetY", 0f);
                AssetDatabase.CreateAsset(labelMaterial, LabelMaterialPath);
                report.AppendLine("• Created " + LabelMaterialPath + " (Almarai Bold with a soft purple glow; the font's own material is unchanged)");
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(LabelPrefabPath) == null)
            {
                var root = new GameObject("UniverseNameLabel");
                var label = root.AddComponent<UniverseNameLabel>();
                var textGo = new GameObject("Text", typeof(RectTransform));
                textGo.transform.SetParent(root.transform, false);
                var text = textGo.AddComponent<TextMeshPro>();
                text.font = arabicBold;
                text.fontSharedMaterial = labelMaterial;
                text.fontSize = 10f;
                text.alignment = TextAlignmentOptions.Center;
                text.textWrappingMode = TextWrappingModes.NoWrap;
                text.overflowMode = TextOverflowModes.Overflow;
                text.isRightToLeftText = true;
                text.fontFeatures = new List<OTL_FeatureTag>();
                text.text = "";
                var rt = (RectTransform)textGo.transform;
                rt.sizeDelta = new Vector2(30f, 1.6f);
                rt.localPosition = new Vector3(0f, 0.95f, 0f);
                var markerGo = new GameObject("Marker");
                markerGo.transform.SetParent(root.transform, false);
                markerGo.transform.localScale = Vector3.one * 0.85f;
                var marker = markerGo.AddComponent<SpriteRenderer>();
                marker.sprite = glowSprite;
                marker.sharedMaterial = glowMaterial;
                P.Set(label, ("text", text), ("marker", marker));
                PrefabUtility.SaveAsPrefabAsset(root, LabelPrefabPath);
                Object.DestroyImmediate(root);
                report.AppendLine("• Created " + LabelPrefabPath);
            }
        }

        private static Material EnsureMaterial(string path, string shaderName, StringBuilder report, Action<Material> setup)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                report.AppendLine("• WARNING: shader " + shaderName + " not found (Assets/Shaders/SignUniverse); using URP Unlit for " + path);
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            setup?.Invoke(material);
            AssetDatabase.CreateAsset(material, path);
            report.AppendLine("• Created " + path);
            return material;
        }

        private static void BuildScene(StringBuilder report)
        {
            Scene scene;
            bool fresh = !File.Exists(ScenePath);
            scene = fresh ? EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single)
                          : EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (fresh) report.AppendLine("• Created " + ScenePath);

            var camera = Root(scene, "UniverseCamera")?.GetComponent<Camera>();
            if (camera == null) { camera = BuildCamera(); report.AppendLine("• Added UniverseCamera"); }
            if (Root(scene, "ScreenCamera") == null)
            {
                BuildScreenCamera();
                report.AppendLine("• Added ScreenCamera (presents the screen; the universe camera renders into a texture)");
            }
            if (camera.depth >= -0.5f)
            {
                camera.depth = -1f;
                report.AppendLine("• UniverseCamera renders before the screen camera (depth -1)");
            }

            var universe = Root(scene, "Universe");
            if (universe == null) { universe = BuildUniverse(camera); report.AppendLine("• Added Universe (sphere, points, rings, stars)"); }

            var sima = LessonSceneBuilder.EnsureUniverseCharacterStage(scene, out var simaView, out bool simaCreated);
            if (simaCreated) report.AppendLine("• Added [CharacterStage] (an instance of the original Sima prefab, as in Lesson / Quiz / Games)");
            if (sima == null) report.AppendLine("• WARNING: Sima's prefab is missing: name playback will say that no demonstration is available.");

            if (Root(scene, "EventSystem") == null)
            {
                var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                AuthScreensBuilder.AssignDefaultUIActions(eventSystem.GetComponent<InputSystemUIInputModule>());
                report.AppendLine("• Added EventSystem");
            }

            var canvas = Root(scene, "Canvas");
            if (canvas == null)
            {
                canvas = BuildCanvas(universe, camera, sima, simaView);
                report.AppendLine("• Added the Arabic UI (header, name card, my name, submission, playback)");
            }

            camera.cullingMask &= ~(1 << CharacterLayer);
            camera.cullingMask &= ~(1 << UILayer);
            EnsureAdminUi(canvas, report);
            EnsureSimaOnSigningPage(canvas, sima, simaView, report);
            Wire(scene, camera, universe, canvas, sima, simaView, report);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        private static GameObject Root(Scene scene, string name) => scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);

        private static Camera BuildCamera()
        {
            var go = new GameObject("UniverseCamera");
            go.transform.position = new Vector3(0f, 0f, -7.2f);
            var cam = go.AddComponent<Camera>();
            cam.depth = -1f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Night;
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 80f;
            cam.cullingMask = ~((1 << CharacterLayer) | (1 << UILayer));
            var data = cam.GetUniversalAdditionalCameraData();
            int renderer = LessonSceneBuilder.Ensure3DRendererForUniverse();
            if (renderer >= 0) data.SetRenderer(renderer);
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
            go.AddComponent<AudioListener>();
            return cam;
        }

        private static void BuildScreenCamera()
        {
            var go = new GameObject("ScreenCamera") { tag = "MainCamera" };
            go.transform.position = new Vector3(0f, 0f, -10f);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Night;
            cam.cullingMask = 0;
            cam.depth = 0f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 20f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
        }

        private static GameObject BuildUniverse(Camera camera)
        {
            var root = new GameObject("Universe");
            var sphere = new GameObject("Sphere");
            sphere.transform.SetParent(root.transform, false);

            var surface = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            surface.name = "HoloSurface";
            Object.DestroyImmediate(surface.GetComponent<Collider>());
            surface.transform.SetParent(sphere.transform, false);
            surface.transform.localScale = Vector3.one * (Radius * 2f);
            var surfaceRenderer = surface.GetComponent<MeshRenderer>();
            surfaceRenderer.sharedMaterial = holoMaterial;
            surfaceRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            surfaceRenderer.receiveShadows = false;

            var pointsGo = new GameObject("Points");
            pointsGo.transform.SetParent(sphere.transform, false);
            var pointsSystem = pointsGo.AddComponent<ParticleSystem>();
            ConfigureStaticParticles(pointsSystem, 6000);
            var pointCloud = pointsGo.AddComponent<UniversePointCloud>();
            P.Set(pointCloud, ("radius", Radius));

            var labelRoot = new GameObject("Labels");
            labelRoot.transform.SetParent(sphere.transform, false);

            var rings = new GameObject("Rings");
            rings.transform.SetParent(root.transform, false);
            rings.transform.localRotation = Quaternion.Euler(72f, 0f, 18f);
            Spin(rings, Vector3.forward, 5f);
            Ring(rings.transform, "RingInner", Radius * 1.22f, 0.018f, new Color(0.62f, 0.4f, 1f, 0.9f), Quaternion.identity);
            Ring(rings.transform, "RingOuter", Radius * 1.42f, 0.012f, new Color(0.3f, 0.9f, 1f, 0.75f), Quaternion.Euler(0f, 0f, 0f));
            var tilted = new GameObject("RingTilted");
            tilted.transform.SetParent(root.transform, false);
            tilted.transform.localRotation = Quaternion.Euler(-60f, 30f, -25f);
            Spin(tilted, Vector3.forward, -3f);
            Ring(tilted.transform, "RingFaint", Radius * 1.6f, 0.008f, new Color(0.75f, 0.5f, 1f, 0.45f), Quaternion.identity);

            var stars = new GameObject("Stars");
            stars.transform.SetParent(root.transform, false);
            Spin(stars, Vector3.up, 0.6f);
            ConfigureStars(stars.AddComponent<ParticleSystem>());
            var motes = new GameObject("Motes");
            motes.transform.SetParent(root.transform, false);
            ConfigureMotes(motes.AddComponent<ParticleSystem>());

            Backglow(root.transform, "BackglowPurple", new Vector3(-0.8f, 0.6f, 9f), 26f, new Color(0.45f, 0.2f, 0.9f, 0.35f));
            Backglow(root.transform, "BackglowCyan", new Vector3(1.4f, -1.1f, 10f), 20f, new Color(0.15f, 0.65f, 0.9f, 0.22f));
            Backglow(sphere.transform, "CoreGlow", Vector3.zero, 5.2f, new Color(0.35f, 0.25f, 0.95f, 0.25f));

            var orbit = root.AddComponent<UniverseOrbit>();
            P.Set(orbit, ("sphere", sphere.transform), ("viewCamera", camera), ("radius", Radius));
            var labels = root.AddComponent<UniverseLabels>();
            P.Set(labels, ("orbit", orbit), ("labelRoot", labelRoot.transform),
                ("labelPrefab", AssetDatabase.LoadAssetAtPath<GameObject>(LabelPrefabPath).GetComponent<UniverseNameLabel>()));
            return root;
        }

        private static void Spin(GameObject go, Vector3 axis, float speed)
        {
            var spin = go.AddComponent<UniverseSpin>();
            var so = new SerializedObject(spin);
            so.FindProperty("axis").vector3Value = axis;
            so.FindProperty("speed").floatValue = speed;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Ring(Transform parent, string name, float radius, float width, Color color, Quaternion rotation)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = rotation;
            var line = go.AddComponent<LineRenderer>();
            const int segments = 128;
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = segments;
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
            }
            line.widthMultiplier = width;
            line.sharedMaterial = glowMaterial;
            line.textureMode = LineTextureMode.Stretch;
            line.alignment = LineAlignment.View;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(Color.Lerp(color, Color.white, 0.3f), 0.5f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(color.a, 0f), new GradientAlphaKey(color.a * 0.35f, 0.5f), new GradientAlphaKey(color.a, 1f) });
            line.colorGradient = gradient;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
        }

        private static void Backglow(Transform parent, string name, Vector3 position, float size, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = Vector3.one * size;
            var sprite = go.AddComponent<SpriteRenderer>();
            sprite.sprite = glowSprite;
            sprite.sharedMaterial = glowMaterial;
            sprite.color = color;
        }

        private static void ConfigureStaticParticles(ParticleSystem system, int max)
        {
            var main = system.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 1f;
            main.startLifetime = 1e6f;
            main.startSpeed = 0f;
            main.startSize = 0.05f;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = glowMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sortMode = ParticleSystemSortMode.None;
            renderer.minParticleSize = 0f;
            renderer.maxParticleSize = 0.05f;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static void ConfigureStars(ParticleSystem system)
        {
            var main = system.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.duration = 30f;
            main.startLifetime = 30f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.22f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.65f, 1f, 0.9f), new Color(0.55f, 0.95f, 1f, 0.9f));
            main.maxParticles = 420;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = system.emission;
            emission.rateOverTime = 14f;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 26f;
            shape.radiusThickness = 0.15f;
            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.6f, 0.5f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = fade;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = glowMaterial;
            renderer.sortMode = ParticleSystemSortMode.None;
            renderer.maxParticleSize = 0.02f;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static void ConfigureMotes(ParticleSystem system)
        {
            var main = system.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.duration = 8f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.09f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.7f, 0.5f, 1f, 0.8f), new Color(0.35f, 0.95f, 1f, 0.8f));
            main.maxParticles = 80;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = system.emission;
            emission.rateOverTime = 8f;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Radius * 1.9f;
            shape.radiusThickness = 0.5f;
            var colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = fade;
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = glowMaterial;
            renderer.sortMode = ParticleSystemSortMode.None;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static GameObject BuildCanvas(GameObject universe, Camera camera, Learning.Character.SignCharacterController sima, RenderTexture simaView)
        {
            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)) { layer = UILayer };
            canvasGo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100;

            var background = P.UI("Background", canvasGo.transform);
            P.Stretch(background);
            Exclude(P.AddImage(background, null, Night));

            var viewGo = P.UI("UniverseView", canvasGo.transform);
            P.Stretch(viewGo);
            var raw = viewGo.AddComponent<RawImage>();
            raw.color = Color.white;
            raw.raycastTarget = true;
            raw.enabled = false;
            ThemedGraphic.Exclude(viewGo);
            var view = viewGo.AddComponent<UniverseView>();
            P.Set(view, ("viewCamera", camera), ("target", raw));
            var touch = viewGo.AddComponent<UniverseTouchSurface>();
            P.Set(touch, ("orbit", universe.GetComponent<UniverseOrbit>()), ("view", view));

            var safe = P.UI("SafeArea", canvasGo.transform);
            P.Stretch(safe);
            safe.AddComponent<SafeAreaFitter>();
            var refs = new Dictionary<string, object>();

            var header = P.UI("Header", safe.transform);
            P.SetAnchors(header, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -190), Vector2.zero);
            var back = CommunityBuilder.CircleButton(header.transform, "BackButton", RoadmapSpriteFactory.ChevronLeft, new Vector2(0, 0.5f), new Vector2(Side + 52, 0), 104, 48);
            Darken(back);
            var title = ArabicTextLabel(header.transform, "Title", UniverseText.Title, arabicBold, 56, Color.white, TextAlignmentOptions.Center);
            P.SetAnchors(title.gameObject, Vector2.zero, Vector2.one, new Vector2(200, 0), new Vector2(-400, 0));
            title.enableAutoSizing = true; title.fontSizeMin = 36; title.fontSizeMax = 56;

            var add = P.UI("AddNameButton", header.transform);
            P.Place(add, new Vector2(1, 0.5f), new Vector2(-Side - 160, 0), new Vector2(320, 108));
            var addGlow = P.Shape(add.transform, "Glow", RoadmapSpriteFactory.SoftGlow, new Color(0.6f, 0.4f, 1f, 0.75f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(470, 250));
            Exclude(addGlow);
            var addBorder = P.UI("Border", add.transform);
            P.Stretch(addBorder);
            var addBorderImage = Exclude(P.AddSliced(addBorder, Cyan, 2.2f));
            var addFill = P.UI("Fill", add.transform);
            P.Stretch(addFill, 4, 4, 4, 4);
            Exclude(P.AddSliced(addFill, DeepPurple, 2.3f));
            Exclude(P.Shape(add.transform, "Icon", RoadmapSpriteFactory.Hand, Color.white, new Vector2(1, 0.5f), new Vector2(-50, 0), new Vector2(54, 54)));
            var addLabel = ArabicTextLabel(add.transform, "Label", UniverseText.AddName, arabicBold, 38, Color.white, TextAlignmentOptions.Center);
            P.SetAnchors(addLabel.gameObject, Vector2.zero, Vector2.one, new Vector2(18, 0), new Vector2(-84, 0));
            addLabel.enableAutoSizing = true; addLabel.fontSizeMin = 26; addLabel.fontSizeMax = 38;
            addBorderImage.raycastTarget = true;
            var addButton = add.AddComponent<Button>();
            addButton.targetGraphic = addBorderImage;
            addButton.colors = P.TintColors();
            add.AddComponent<UniversePulse>();

            var members = P.UI("MembersPill", safe.transform);
            P.Place(members, new Vector2(0.5f, 0), new Vector2(0, 90), new Vector2(620, 84));
            Exclude(P.AddSliced(members, new Color(0.08f, 0.05f, 0.2f, 0.75f), 2f));
            var membersLabel = ArabicTextLabel(members.transform, "Label", UniverseText.Members(0), arabicRegular, 32, Soft, TextAlignmentOptions.Center);
            P.Stretch(membersLabel.gameObject, 24, 0, 24, 0);
            var findMe = PillButton(safe.transform, "FindMeButton", UniverseText.FindMyName, new Vector2(0.5f, 0), new Vector2(0, 200), new Vector2(460, 104), Purple, Color.white);
            findMe.gameObject.SetActive(false);

            var loading = P.UI("LoadingState", safe.transform);
            P.Stretch(loading);
            CommunityBuilder.Spinner(loading.transform, "Spinner", new Vector2(0.5f, 0.5f), new Vector2(0, 60), 96);
            var loadingText = ArabicTextLabel(loading.transform, "Text", UniverseText.Loading, arabicRegular, 36, Soft, TextAlignmentOptions.Center);
            P.Place(loadingText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -50), new Vector2(900, 80));

            var error = P.UI("ErrorState", safe.transform);
            P.Stretch(error);
            var errorText = ArabicTextLabel(error.transform, "Text", UniverseText.LoadFailed, arabicBold, 40, Color.white, TextAlignmentOptions.Center);
            P.Place(errorText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(900, 120));
            var retry = PillButton(error.transform, "RetryButton", UniverseText.Retry, new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(420, 110), Purple, Color.white);

            var empty = P.UI("EmptyState", safe.transform);
            P.SetAnchors(empty, new Vector2(0, 0), new Vector2(1, 0), new Vector2(Side, 320), new Vector2(-Side, 420));
            var emptyText = ArabicTextLabel(empty.transform, "Text", UniverseText.Empty, arabicBold, 40, Cyan, TextAlignmentOptions.Center);
            P.Stretch(emptyText.gameObject);

            var signedOut = P.UI("SignedOutState", safe.transform);
            P.Stretch(signedOut, 0, 0, 0, 190);
            Exclude(P.AddImage(signedOut, null, new Color(Night.r, Night.g, Night.b, 0.92f))).raycastTarget = true;
            var signedOutText = ArabicTextLabel(signedOut.transform, "Text", UniverseText.SignedOut, arabicBold, 44, Color.white, TextAlignmentOptions.Center);
            P.Stretch(signedOutText.gameObject, Side, 0, Side, 0);

            var toast = P.UI("Toast", safe.transform);
            P.Place(toast, new Vector2(0.5f, 0), new Vector2(0, 330), new Vector2(960, 120));
            Exclude(P.AddSliced(toast, new Color(0.12f, 0.08f, 0.28f, 0.95f), 2f));
            var toastLabel = ArabicTextLabel(toast.transform, "Label", "", arabicRegular, 32, Color.white, TextAlignmentOptions.Center);
            P.Stretch(toastLabel.gameObject, 30, 8, 30, 8);
            toastLabel.enableAutoSizing = true; toastLabel.fontSizeMin = 22; toastLabel.fontSizeMax = 32;
            toast.SetActive(false);

            var stats = P.Text(safe.transform, "Stats", "", P.bodyFont, 24, new Color(0.7f, 1f, 0.9f, 0.9f), TextAlignmentOptions.TopLeft);
            P.SetAnchors(stats.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -420), new Vector2(-Side, -200));
            stats.gameObject.SetActive(false);

            var info = P.UI("NameCard", safe.transform);
            P.SetAnchors(info, new Vector2(0, 0), new Vector2(1, 0), new Vector2(Side, 150), new Vector2(-Side, 580));
            Card(info, Cyan);
            var infoClose = CommunityBuilder.CircleButton(info.transform, "CloseButton", RoadmapSpriteFactory.Close, new Vector2(0, 1), new Vector2(70, -70), 88, 36);
            Darken(infoClose);
            var infoName = ArabicTextLabel(info.transform, "Name", "", arabicBold, 72, Color.white, TextAlignmentOptions.Center);
            P.SetAnchors(infoName.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(130, -170), new Vector2(-130, -30));
            infoName.enableAutoSizing = true; infoName.fontSizeMin = 40; infoName.fontSizeMax = 72;
            infoName.textWrappingMode = TextWrappingModes.NoWrap;
            var infoSubtitle = ArabicTextLabel(info.transform, "Subtitle", UniverseText.ThisIsYou, arabicRegular, 32, Cyan, TextAlignmentOptions.Center);
            P.SetAnchors(infoSubtitle.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -230), new Vector2(-40, -175));
            var watch = PillButton(info.transform, "WatchButton", UniverseText.WatchName, new Vector2(0.5f, 0), new Vector2(0, 100), new Vector2(760, 120), Purple, Color.white);
            info.SetActive(false);

            var (myPanel, myCard) = Modal(safe.transform, "MyNamePanel", 900, 860);
            var myClose = CommunityBuilder.CircleButton(myCard.transform, "CloseButton", RoadmapSpriteFactory.Close, new Vector2(0, 1), new Vector2(70, -70), 88, 36);
            Darken(myClose);
            var myTitle = ArabicTextLabel(myCard.transform, "Title", UniverseText.MyEntryTitle, arabicBold, 40, Soft, TextAlignmentOptions.Center);
            P.SetAnchors(myTitle.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(130, -120), new Vector2(-130, -30));
            var myName = ArabicTextLabel(myCard.transform, "Name", "", arabicBold, 80, Cyan, TextAlignmentOptions.Center);
            P.SetAnchors(myName.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -270), new Vector2(-40, -130));
            myName.enableAutoSizing = true; myName.fontSizeMin = 40; myName.fontSizeMax = 80;
            var myPublic = ToggleRow(myCard.transform, "PublicToggle", UniverseText.ShowPublicly, -310);
            var myChange = PillButton(myCard.transform, "ChangeNameButton", UniverseText.ChangeName, new Vector2(0.5f, 1), new Vector2(0, -530), new Vector2(720, 116), Purple, Color.white);
            var myRemove = PillButton(myCard.transform, "RemoveNameButton", UniverseText.RemoveName, new Vector2(0.5f, 1), new Vector2(0, -680), new Vector2(720, 116), new Color(0.35f, 0.12f, 0.25f, 1f), Pink);
            var confirm = P.UI("Confirm", myCard.transform);
            P.Stretch(confirm, 8, 8, 8, 8);
            Exclude(P.AddSliced(confirm, new Color(0.07f, 0.04f, 0.16f, 0.98f), 1.4f)).raycastTarget = true;
            var confirmText = ArabicTextLabel(confirm.transform, "Text", UniverseText.RemoveConfirm, arabicBold, 40, Color.white, TextAlignmentOptions.Center);
            P.SetAnchors(confirmText.gameObject, new Vector2(0, 0.45f), new Vector2(1, 1), new Vector2(60, 0), new Vector2(-60, -60));
            confirmText.textWrappingMode = TextWrappingModes.Normal;
            var confirmYes = PillButton(confirm.transform, "YesButton", UniverseText.RemoveYes, new Vector2(0.5f, 0), new Vector2(190, 140), new Vector2(330, 116), new Color(0.75f, 0.2f, 0.38f, 1f), Color.white);
            var confirmNo = PillButton(confirm.transform, "NoButton", UniverseText.Cancel, new Vector2(0.5f, 0), new Vector2(-190, 140), new Vector2(330, 116), DeepPurple, Color.white);
            confirm.SetActive(false);
            myPanel.SetActive(false);

            var submission = BuildSubmission(safe.transform, refs);
            var playback = BuildPlayback(safe.transform, sima, simaView);
            P.Set(submission, ("letterDemo", playback));

            var screen = canvasGo.AddComponent<SignUniverseScreen>();
            P.Set(screen,
                ("orbit", universe.GetComponent<UniverseOrbit>()), ("view", view), ("touch", touch),
                ("labels", universe.GetComponent<UniverseLabels>()), ("points", universe.GetComponentInChildren<UniversePointCloud>()),
                ("backButton", back), ("addButton", addButton), ("addLabel", addLabel), ("findMeButton", findMe), ("membersLabel", membersLabel),
                ("loadingState", loading), ("errorState", error), ("retryButton", retry), ("emptyState", empty), ("signedOutState", signedOut),
                ("toast", toast), ("toastLabel", toastLabel), ("statsLabel", stats),
                ("infoCard", info), ("infoName", infoName), ("infoSubtitle", infoSubtitle), ("infoWatchButton", watch), ("infoCloseButton", infoClose),
                ("myPanel", myPanel), ("myName", myName), ("myPublicToggle", myPublic), ("myChangeButton", myChange), ("myRemoveButton", myRemove),
                ("myCloseButton", myClose), ("myConfirm", confirm), ("myConfirmYes", confirmYes), ("myConfirmNo", confirmNo),
                ("submission", submission), ("playback", playback));
            return canvasGo;
        }

        private static NameSubmissionPanel BuildSubmission(Transform parent, Dictionary<string, object> refs)
        {
            var panel = P.UI("NameSubmissionPanel", parent);
            P.Stretch(panel);
            Exclude(P.AddImage(panel, null, new Color(Night.r, Night.g, Night.b, 0.97f))).raycastTarget = true;
            var glow = P.Shape(panel.transform, "Glow", RoadmapSpriteFactory.SoftGlow, new Color(0.45f, 0.25f, 1f, 0.3f), new Vector2(0.5f, 1f), new Vector2(0, -260), new Vector2(1400, 900));
            Exclude(glow);
            var close = CommunityBuilder.CircleButton(panel.transform, "CloseButton", RoadmapSpriteFactory.Close, new Vector2(0, 1), new Vector2(Side + 52, -95), 104, 42);
            Darken(close);
            var title = ArabicTextLabel(panel.transform, "Title", UniverseText.SubmitTitle, arabicBold, 50, Color.white, TextAlignmentOptions.Center);
            P.SetAnchors(title.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(190, -250), new Vector2(-Side, -30));
            title.textWrappingMode = TextWrappingModes.Normal;
            title.enableAutoSizing = true; title.fontSizeMin = 34; title.fontSizeMax = 50;

            var input = Page(panel.transform, "NamePage");
            var intro = ArabicTextLabel(input.transform, "Intro", UniverseText.SubmitIntro, arabicRegular, 34, Soft, TextAlignmentOptions.Right);
            Top(intro.gameObject, 0, 110);
            intro.textWrappingMode = TextWrappingModes.Normal;
            var nameLabel = ArabicTextLabel(input.transform, "NameLabel", UniverseText.NameLabel, arabicBold, 36, Color.white, TextAlignmentOptions.Right);
            Top(nameLabel.gameObject, 140, 60);
            var (box, field) = CommunityBuilder.InputBox(input.transform, "NameInput", "", ArabicNameSpeller.MaxCharacters, TMP_InputField.LineType.SingleLine, null);
            Top(box, 215, 130);
            field.textComponent.alignment = TextAlignmentOptions.MidlineRight;
            field.textComponent.font = arabicBold;
            var display = ArabicTextLabel(field.textViewport, "ArabicDisplay", "", arabicBold, 46, Color.white, TextAlignmentOptions.MidlineRight);
            P.Stretch(display.gameObject);
            display.textWrappingMode = TextWrappingModes.NoWrap;
            display.overflowMode = TextOverflowModes.Ellipsis;
            Object.DestroyImmediate(display.GetComponent<ArabicLabel>());
            var mirror = box.AddComponent<ArabicInputMirror>();
            P.Set(mirror, ("display", display), ("placeholder", UniverseText.NamePlaceholder));
            var letters = ArabicTextLabel(input.transform, "LettersPreview", "", arabicBold, 38, Cyan, TextAlignmentOptions.Right);
            Top(letters.gameObject, 370, 100);
            letters.textWrappingMode = TextWrappingModes.Normal;
            var issue = ArabicTextLabel(input.transform, "Issue", "", arabicRegular, 32, Pink, TextAlignmentOptions.Right);
            Top(issue.gameObject, 480, 150);
            issue.textWrappingMode = TextWrappingModes.Normal;
            var suggestion = PillButton(input.transform, "SuggestionButton", UniverseText.UseSuggestion("…"), new Vector2(0.5f, 1), new Vector2(0, -700), new Vector2(820, 104), new Color(0.12f, 0.35f, 0.45f, 1f), Color.white);
            suggestion.gameObject.SetActive(false);
            var publicToggle = ToggleRow(input.transform, "PublicToggle", UniverseText.ShowPublicly, -790);
            var start = PillButton(input.transform, "StartButton", UniverseText.StartSigning, new Vector2(0.5f, 0), new Vector2(0, 130), new Vector2(900, 140), Purple, Color.white);
            var startBusy = CommunityBuilder.Spinner(start.transform, "Busy", new Vector2(0, 0.5f), new Vector2(80, 0), 60);
            startBusy.SetActive(false);

            var signing = Page(panel.transform, "SigningPage");
            var progress = ArabicTextLabel(signing.transform, "Progress", UniverseText.LetterProgress(1, 3), arabicRegular, 34, Soft, TextAlignmentOptions.Center);
            Top(progress.gameObject, 0, 60);
            var letter = ArabicTextLabel(signing.transform, "Letter", "ن", arabicBold, 150, Cyan, TextAlignmentOptions.Center);
            Top(letter.gameObject, 60, 190);
            var frame = P.UI("CameraFrame", signing.transform);
            P.SetAnchors(frame, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-430, -1060), new Vector2(430, -270));
            Exclude(P.AddSliced(frame, CardBorder, 1.4f));
            var viewport = P.UI("Viewport", frame.transform);
            P.Stretch(viewport, 10, 10, 10, 10);
            viewport.AddComponent<RectMask2D>();
            var placeholder = P.UI("CameraPlaceholder", viewport.transform);
            P.Stretch(placeholder);
            Exclude(P.AddSliced(placeholder, new Color(0.12f, 0.08f, 0.26f, 1f), 1.4f));
            Exclude(P.Shape(placeholder.transform, "Icon", RoadmapSpriteFactory.Camera, Soft, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(140, 140)));
            var previewGo = P.UI("Preview", viewport.transform);
            P.Stretch(previewGo);
            var preview = previewGo.AddComponent<RawImage>();
            preview.raycastTarget = false;
            preview.enabled = false;
            ThemedGraphic.Exclude(previewGo);
            var deviceCamera = frame.AddComponent<DeviceCameraController>();
            deviceCamera.Configure(preview, P.Rect(viewport));
            var verified = P.UI("VerifiedBadge", frame.transform);
            P.Place(verified, new Vector2(0.5f, 0), new Vector2(0, 80), new Vector2(380, 100));
            Exclude(P.AddSliced(verified, new Color(0.2f, 0.75f, 0.45f, 0.95f), 2.2f));
            var verifiedText = ArabicTextLabel(verified.transform, "Text", UniverseText.Verified, arabicBold, 40, Color.white, TextAlignmentOptions.Center);
            P.Stretch(verifiedText.gameObject);
            verified.SetActive(false);
            var status = ArabicTextLabel(signing.transform, "Status", UniverseText.ShowHand, arabicBold, 36, Color.white, TextAlignmentOptions.Center);
            Top(status.gameObject, 1075, 90);
            status.textWrappingMode = TextWrappingModes.Normal;
            var signStrip = Strip(signing.transform, "LetterStrip", 1175);
            var retryButton = PillButton(signing.transform, "RetryButton", UniverseText.Retry, new Vector2(0.5f, 0), new Vector2(-300, 130), new Vector2(280, 120), DeepPurple, Color.white);
            var showLetter = PillButton(signing.transform, "ShowLetterButton", UniverseText.ShowLetter, new Vector2(0.5f, 0), new Vector2(0, 130), new Vector2(280, 120), Purple, Color.white);
            var cancel = PillButton(signing.transform, "CancelButton", UniverseText.Cancel, new Vector2(0.5f, 0), new Vector2(300, 130), new Vector2(280, 120), new Color(0.2f, 0.14f, 0.36f, 1f), Soft);
            signing.SetActive(false);

            var saving = Page(panel.transform, "SavingPage");
            CommunityBuilder.Spinner(saving.transform, "Spinner", new Vector2(0.5f, 0.5f), new Vector2(0, 80), 110);
            var savingText = ArabicTextLabel(saving.transform, "Text", UniverseText.Saving, arabicBold, 40, Color.white, TextAlignmentOptions.Center);
            P.Place(savingText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -50), new Vector2(900, 90));
            saving.SetActive(false);

            var success = Page(panel.transform, "SuccessPage");
            var successGlow = P.Shape(success.transform, "Glow", RoadmapSpriteFactory.SoftGlow, new Color(0.5f, 0.3f, 1f, 0.8f), new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(980, 980));
            Exclude(successGlow);
            var successRing = P.Shape(successGlow.transform, "Ring", RoadmapSpriteFactory.ProgressRing, new Color(0.35f, 0.95f, 1f, 0.6f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 620));
            Exclude(successRing);
            var successName = ArabicTextLabel(success.transform, "Name", "", arabicBold, 110, Color.white, TextAlignmentOptions.Center);
            P.Place(successName.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(900, 200));
            successName.enableAutoSizing = true; successName.fontSizeMin = 50; successName.fontSizeMax = 110;
            var successText = ArabicTextLabel(success.transform, "Message", UniverseText.Success, arabicBold, 50, Cyan, TextAlignmentOptions.Center);
            P.Place(successText.gameObject, new Vector2(0.5f, 0.5f), new Vector2(0, -260), new Vector2(940, 170));
            successText.textWrappingMode = TextWrappingModes.Normal;
            var seeName = PillButton(success.transform, "SeeNameButton", UniverseText.SeeMyName, new Vector2(0.5f, 0), new Vector2(0, 130), new Vector2(900, 140), Purple, Color.white);
            success.SetActive(false);

            var component = panel.AddComponent<NameSubmissionPanel>();
            P.Set(component,
                ("inputPage", input), ("signingPage", signing), ("savingPage", saving), ("successPage", success), ("closeButton", close),
                ("nameInput", mirror), ("lettersPreview", letters), ("issueLabel", issue), ("suggestionButton", suggestion),
                ("suggestionLabel", suggestion.GetComponentInChildren<TMP_Text>(true)), ("publicToggle", publicToggle), ("startButton", start), ("startBusy", startBusy),
                ("deviceCamera", deviceCamera), ("cameraPlaceholder", placeholder), ("progressLabel", progress), ("letterLabel", letter),
                ("statusLabel", status), ("verifiedBadge", verified), ("retryButton", retryButton), ("showLetterButton", showLetter),
                ("cancelButton", cancel), ("successName", successName), ("successGlow", (RectTransform)successGlow.transform), ("seeNameButton", seeName));
            SetArray(component, "stripLetters", signStrip);
            panel.SetActive(false);
            return component;
        }

        private static NamePlaybackPanel BuildPlayback(Transform parent, Learning.Character.SignCharacterController sima, RenderTexture simaView)
        {
            var panel = P.UI("NamePlaybackPanel", parent);
            P.Stretch(panel);
            Exclude(P.AddImage(panel, null, new Color(Night.r, Night.g, Night.b, 0.97f))).raycastTarget = true;
            var name = ArabicTextLabel(panel.transform, "Name", "", arabicBold, 64, Color.white, TextAlignmentOptions.Center);
            P.SetAnchors(name.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -190), new Vector2(-Side, -50));
            name.enableAutoSizing = true; name.fontSizeMin = 36; name.fontSizeMax = 64;
            var glow = P.Shape(panel.transform, "Glow", RoadmapSpriteFactory.SoftGlow, new Color(0.45f, 0.25f, 1f, 0.55f), new Vector2(0.5f, 1), new Vector2(0, -620), new Vector2(1100, 1100));
            Exclude(glow);
            var simaGo = P.UI("SimaView", panel.transform);
            P.Place(simaGo, new Vector2(0.5f, 1), new Vector2(0, -620), new Vector2(820, 820));
            var raw = simaGo.AddComponent<RawImage>();
            raw.texture = simaView;
            raw.raycastTarget = false;
            ThemedGraphic.Exclude(simaGo);
            var letter = ArabicTextLabel(panel.transform, "CurrentLetter", "", arabicBold, 140, Cyan, TextAlignmentOptions.Center);
            P.SetAnchors(letter.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -1230), new Vector2(-Side, -1040));
            var strip = Strip(panel.transform, "LetterStrip", 1250);
            var note = ArabicTextLabel(panel.transform, "Note", UniverseText.PlaybackNote, arabicRegular, 28, Soft, TextAlignmentOptions.Center);
            P.SetAnchors(note.gameObject, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -1450), new Vector2(-Side, -1340));
            note.textWrappingMode = TextWrappingModes.Normal;
            var replay = PillButton(panel.transform, "ReplayButton", UniverseText.Replay, new Vector2(0.5f, 0), new Vector2(-225, 130), new Vector2(420, 130), Purple, Color.white);
            var close = PillButton(panel.transform, "BackButton", UniverseText.Back, new Vector2(0.5f, 0), new Vector2(225, 130), new Vector2(420, 130), DeepPurple, Color.white);
            var component = panel.AddComponent<NamePlaybackPanel>();
            P.Set(component, ("sima", sima), ("simaView", raw), ("nameLabel", name), ("currentLetter", letter), ("noteLabel", note),
                ("replayButton", replay), ("closeButton", close));
            SetArray(component, "stripLetters", strip);
            panel.SetActive(false);
            return component;
        }

        private static void Wire(Scene scene, Camera camera, GameObject universe, GameObject canvas, Learning.Character.SignCharacterController sima,
            RenderTexture simaView, StringBuilder report)
        {
            var orbit = universe.GetComponent<UniverseOrbit>();
            var labels = universe.GetComponent<UniverseLabels>();
            var view = canvas.GetComponentInChildren<UniverseView>(true);
            var touch = canvas.GetComponentInChildren<UniverseTouchSurface>(true);
            var screen = canvas.GetComponent<SignUniverseScreen>();
            var playback = canvas.GetComponentInChildren<NamePlaybackPanel>(true);
            int filled = 0;
            filled += FillIfEmpty(orbit, ("viewCamera", camera));
            filled += FillIfEmpty(labels, ("orbit", orbit), ("view", view));
            filled += FillIfEmpty(view, ("viewCamera", camera));
            filled += FillIfEmpty(touch, ("orbit", orbit), ("view", view));
            filled += FillIfEmpty(screen, ("orbit", orbit), ("view", view), ("touch", touch), ("labels", labels),
                ("points", universe.GetComponentInChildren<UniversePointCloud>(true)), ("playback", playback),
                ("submission", canvas.GetComponentInChildren<NameSubmissionPanel>(true)));
            filled += FillIfEmpty(playback, ("sima", sima));
            if (playback != null)
            {
                var raw = playback.transform.Find("SimaView")?.GetComponent<RawImage>();
                if (raw != null && raw.texture == null && simaView != null) { raw.texture = simaView; filled++; }
            }
            if (view != null && view.Target != null && view.Target.texture == null && view.Target.enabled)
            {
                view.Target.enabled = false;
                EditorUtility.SetDirty(view.Target);
                report.AppendLine("• UniverseView image hidden until its RenderTexture exists (no white rectangle over the UI)");
            }
            if (filled > 0) report.AppendLine($"• Connected {filled} empty reference(s)");
        }

        private static void EnsureSimaOnSigningPage(GameObject canvas, Learning.Character.SignCharacterController sima,
            RenderTexture simaView, StringBuilder report)
        {
            var submission = canvas != null ? canvas.GetComponentInChildren<NameSubmissionPanel>(true) : null;
            if (submission == null) { report.AppendLine("• Signing page: NameSubmissionPanel not found, Sima not added."); return; }
            var so = new SerializedObject(submission);
            var signing = so.FindProperty("signingPage")?.objectReferenceValue as GameObject;
            if (signing == null) { report.AppendLine("• Signing page: not connected on NameSubmissionPanel, Sima not added."); return; }

            var card = signing.transform.Find("SimaCard");
            if (card == null)
            {
                var cardGo = P.UI("SimaCard", signing.transform);
                cardGo.transform.SetAsFirstSibling();
                Top(cardGo, 0, 500);
                Card(cardGo, CardBorder);
                var glow = P.Shape(cardGo.transform, "Glow", RoadmapSpriteFactory.SoftGlow, new Color(0.45f, 0.25f, 1f, 0.45f),
                    new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560, 560));
                Exclude(glow);
                var viewGo = P.UI("SimaView", cardGo.transform);
                P.Place(viewGo, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(484, 484));
                var raw = viewGo.AddComponent<RawImage>();
                raw.texture = simaView;
                raw.raycastTarget = false;
                raw.enabled = simaView != null;
                ThemedGraphic.Exclude(viewGo);
                card = cardGo.transform;

                int moved = 0;
                void Move(string name, System.Action<GameObject> place)
                {
                    var t = signing.transform.Find(name);
                    if (t == null) { report.AppendLine("• Signing page: '" + name + "' not found (renamed?), left where it is."); return; }
                    place(t.gameObject);
                    EditorUtility.SetDirty(t);
                    moved++;
                }
                Move("Progress", go => Top(go, 510, 50));
                Move("Letter", go =>
                {
                    Top(go, 562, 134);
                    var text = go.GetComponent<TMP_Text>();
                    if (text != null) { text.enableAutoSizing = true; text.fontSizeMin = 70; text.fontSizeMax = 120; }
                });
                Move("CameraFrame", go => P.SetAnchors(go, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(-320, -1260), new Vector2(320, -700)));
                Move("Status", go => Top(go, 1270, 80));
                Move("LetterStrip", go => P.SetAnchors(go, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -1435), new Vector2(-Side, -1355)));
                Move("ShowLetterButton", go => go.SetActive(false));
                Move("RetryButton", go => P.Place(go, new Vector2(0.5f, 0), new Vector2(-200, 130), new Vector2(340, 120)));
                Move("CancelButton", go => P.Place(go, new Vector2(0.5f, 0), new Vector2(200, 130), new Vector2(340, 120)));
                report.AppendLine($"• Signing page: added Sima (SimaCard) above the letter and camera; arranged {moved} existing element(s); hid أظهر الحرف (kept in the scene)");
            }

            var simaImage = card.Find("SimaView")?.GetComponent<RawImage>();
            if (simaImage != null && simaImage.texture == null && simaView != null) { simaImage.texture = simaView; EditorUtility.SetDirty(simaImage); }
            int filled = FillIfEmpty(submission, ("sima", sima), ("simaView", simaImage));
            if (filled > 0) report.AppendLine($"• Signing page: connected {filled} Sima reference(s)");
            if (sima == null) report.AppendLine("• WARNING: no Sima stage in the scene: the signing page will say that no demonstration is available.");
        }

        private static int FillIfEmpty(Object target, params (string name, Object value)[] values)
        {
            if (target == null) return 0;
            var so = new SerializedObject(target);
            int n = 0;
            foreach (var (name, value) in values)
            {
                var prop = so.FindProperty(name);
                if (prop == null || value == null || prop.objectReferenceValue != null) continue;
                prop.objectReferenceValue = value;
                n++;
            }
            if (n > 0) so.ApplyModifiedPropertiesWithoutUndo();
            return n;
        }

        private static void RegisterScene(StringBuilder report)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            int index = scenes.FindIndex(s => s.path == ScenePath);
            if (index >= 0 && scenes[index].enabled) return;
            if (index >= 0) scenes[index] = new EditorBuildSettingsScene(ScenePath, true);
            else scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
            report.AppendLine("• Added SignUniverse.unity to Build Settings");
        }

        private static void PatchCommunity(StringBuilder report)
        {
            if (!File.Exists(CommunityScenePath))
            {
                report.AppendLine("• Community.unity not found: run Idak Sawtak > Community > Build Community Scene, then this menu again.");
                return;
            }
            var scene = EditorSceneManager.OpenScene(CommunityScenePath, OpenSceneMode.Single);
            var canvas = Root(scene, "Canvas");
            var header = canvas != null ? canvas.transform.Find("SafeArea/Header") : null;
            var content = canvas != null ? canvas.transform.Find("SafeArea/DiscoverPage/DiscoverScroll/Viewport/Content") : null;
            bool changed = false;

            if (header != null && header.Find("SignUniverseButton") == null)
            {
                var button = CommunityBuilder.CircleButton(header, "SignUniverseButton", RoadmapSpriteFactory.Star, new Vector2(1, 0.5f), new Vector2(-480, 0), 104, 52);
                var icon = button.transform.Find("Icon")?.GetComponent<Image>();
                if (icon != null) { icon.color = Cyan; ThemedGraphic.Exclude(icon.gameObject); }
                button.gameObject.AddComponent<SignUniverseEntryButton>();
                var accessible = button.gameObject.AddComponent<AccessibleLabel>();
                accessible.Text = UniverseText.Title;
                EditorUtility.SetDirty(accessible);
                var title = header.Find("Title") as RectTransform;
                if (title != null && Mathf.Abs(title.offsetMax.x + 420f) < 0.5f) title.offsetMax = new Vector2(-540f, title.offsetMax.y);
                report.AppendLine("• Community: added the عالم الإشارات button to the header (left of the connection pill)");
                changed = true;
            }
            if (content != null && content.Find("SignUniverseBanner") == null)
            {
                var banner = P.Block(content, "SignUniverseBanner", 250);
                banner.transform.SetSiblingIndex(0);
                Exclude(P.AddSliced(banner, Cyan, 1.4f));
                var fill = P.UI("Fill", banner.transform);
                P.Stretch(fill, 4, 4, 4, 4);
                Exclude(P.AddSliced(fill, P.Hex("#1A1140"), 1.45f));
                Exclude(P.Shape(banner.transform, "Glow", RoadmapSpriteFactory.SoftGlow, new Color(0.55f, 0.35f, 1f, 0.55f), new Vector2(1, 0.5f), new Vector2(-110, 0), new Vector2(320, 320)));
                Exclude(P.Shape(banner.transform, "Icon", RoadmapSpriteFactory.Star, Cyan, new Vector2(1, 0.5f), new Vector2(-110, 0), new Vector2(96, 96)));
                var t = ArabicTextLabel(banner.transform, "Title", UniverseText.Title, arabicBold, 44, Color.white, TextAlignmentOptions.TopRight);
                P.SetAnchors(t.gameObject, new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(260, 0), new Vector2(-210, -26));
                var s = ArabicTextLabel(banner.transform, "Subtitle", "أضف اسمك بلغة الإشارة واكتشف أسماء المجتمع.", arabicRegular, 30, Soft, TextAlignmentOptions.TopRight);
                P.SetAnchors(s.gameObject, new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(260, 20), new Vector2(-210, -4));
                s.textWrappingMode = TextWrappingModes.Normal;
                var enter = PillButton(banner.transform, "EnterButton", "ادخل", new Vector2(0, 0.5f), new Vector2(130, 0), new Vector2(200, 100), Purple, Color.white);
                enter.gameObject.AddComponent<SignUniverseEntryButton>();
                var whole = banner.AddComponent<Button>();
                whole.targetGraphic = banner.GetComponent<Image>();
                banner.GetComponent<Image>().raycastTarget = true;
                whole.transition = Selectable.Transition.None;
                banner.AddComponent<SignUniverseEntryButton>();
                report.AppendLine("• Community: added the عالم الإشارات banner at the top of Discover");
                changed = true;
            }
            if (header == null || content == null)
                report.AppendLine("• Community: the header or Discover list wasn't found by name (renamed?); add a SignUniverseEntryButton to any button to open Sign Universe.");
            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        private static TextMeshProUGUI ArabicTextLabel(Transform parent, string name, string text, TMP_FontAsset font, float size, Color color, TextAlignmentOptions alignment)
        {
            var label = P.Text(parent, name, "", font, size, color, alignment);
            label.fontStyle = FontStyles.Normal;
            label.fontFeatures = new List<OTL_FeatureTag>();
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            ThemedGraphic.Exclude(label.gameObject);
            var arabic = label.gameObject.AddComponent<ArabicLabel>();
            arabic.SetText(text);
            return label;
        }

        private static Button PillButton(Transform parent, string name, string text, Vector2 anchor, Vector2 position, Vector2 size, Color fill, Color textColor)
        {
            var go = P.UI(name, parent);
            P.Place(go, anchor, position, size);
            var border = Exclude(P.AddSliced(go, Color.Lerp(fill, Color.white, 0.35f), 2f));
            border.raycastTarget = true;
            var inner = P.UI("Fill", go.transform);
            P.Stretch(inner, 3, 3, 3, 3);
            Exclude(P.AddSliced(inner, fill, 2.05f));
            var label = ArabicTextLabel(go.transform, "Label", text, arabicBold, 38, textColor, TextAlignmentOptions.Center);
            P.Stretch(label.gameObject, 20, 0, 20, 0);
            label.enableAutoSizing = true; label.fontSizeMin = 24; label.fontSizeMax = 38;
            var button = go.AddComponent<Button>();
            button.targetGraphic = border;
            button.colors = P.TintColors();
            return button;
        }

        private static Toggle ToggleRow(Transform parent, string name, string text, float top)
        {
            var row = P.UI(name, parent);
            P.SetAnchors(row, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, top - 100), new Vector2(-Side, top));
            var hit = Exclude(P.AddImage(row, null, new Color(0, 0, 0, 0)));
            hit.raycastTarget = true;
            var label = ArabicTextLabel(row.transform, "Label", text, arabicBold, 36, Color.white, TextAlignmentOptions.MidlineRight);
            P.Stretch(label.gameObject, 140, 0, 0, 0);
            var box = P.UI("Box", row.transform);
            P.Place(box, new Vector2(0, 0.5f), new Vector2(50, 0), new Vector2(84, 84));
            var boxImage = Exclude(P.AddSliced(box, CardBorder, 3f));
            var check = P.Shape(box.transform, "Check", RoadmapSpriteFactory.Circle, Cyan, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(48, 48));
            Exclude(check);
            var toggle = row.AddComponent<Toggle>();
            toggle.targetGraphic = boxImage;
            toggle.graphic = check;
            toggle.isOn = true;
            return toggle;
        }

        private static TMP_Text[] Strip(Transform parent, string name, float top)
        {
            var strip = P.UI(name, parent);
            P.SetAnchors(strip, new Vector2(0, 1), new Vector2(1, 1), new Vector2(Side, -top - 80), new Vector2(-Side, -top));
            var layout = strip.AddComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.spacing = 6;
            layout.reverseArrangement = true;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            var labels = new TMP_Text[StripSlots];
            for (int i = 0; i < StripSlots; i++)
            {
                var chip = ArabicTextLabel(strip.transform, "Letter" + i, "", arabicBold, 44, Color.white, TextAlignmentOptions.Center);
                var le = chip.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = 56;
                le.minWidth = 40;
                chip.enableAutoSizing = true; chip.fontSizeMin = 28; chip.fontSizeMax = 44;
                Object.DestroyImmediate(chip.GetComponent<ArabicLabel>());
                chip.gameObject.SetActive(false);
                labels[i] = chip;
            }
            return labels;
        }

        private static GameObject Page(Transform parent, string name)
        {
            var page = P.UI(name, parent);
            P.Stretch(page, Side, 0, Side, 270);
            return page;
        }

        private static void Top(GameObject go, float top, float height) =>
            P.SetAnchors(go, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -top - height), new Vector2(0, -top));

        private static (GameObject panel, GameObject card) Modal(Transform parent, string name, float width, float height)
        {
            var panel = P.UI(name, parent);
            P.Stretch(panel);
            Exclude(P.AddImage(panel, null, new Color(0.02f, 0.01f, 0.06f, 0.7f))).raycastTarget = true;
            var card = P.UI("Card", panel.transform);
            P.Place(card, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, height));
            Card(card, CardBorder);
            return (panel, card);
        }

        private static void Card(GameObject go, Color border)
        {
            var b = Exclude(P.AddSliced(go, border, 1.4f));
            b.raycastTarget = true;
            var fill = P.UI("Fill", go.transform);
            fill.transform.SetAsFirstSibling();
            P.Stretch(fill, 4, 4, 4, 4);
            Exclude(P.AddSliced(fill, CardFill, 1.45f));
        }

        private static void Darken(Button button)
        {
            var image = button.GetComponent<Image>();
            if (image != null) { image.color = new Color(0.12f, 0.08f, 0.28f, 0.9f); ThemedGraphic.Exclude(image.gameObject); }
            var icon = button.transform.Find("Icon")?.GetComponent<Image>();
            if (icon != null) { icon.color = Color.white; ThemedGraphic.Exclude(icon.gameObject); }
        }

        private static T Exclude<T>(T graphic) where T : Graphic
        {
            ThemedGraphic.Exclude(graphic.gameObject);
            return graphic;
        }

        private static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
