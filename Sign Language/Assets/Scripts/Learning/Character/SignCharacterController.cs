using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SawtakBeidak.Learning.Character
{
    public class SignCharacterController : MonoBehaviour
    {
        [SerializeField] private GameObject characterPrefab;
        [SerializeField] private SignAnimationLibrary signs;
        [SerializeField] private CharacterMaterialMap materialFallbacks;
        [Tooltip("Index of a 3D (Universal) renderer in the URP asset's renderer list. -1 = camera default.")]
        [SerializeField] private int rendererIndex = -1;
        [SerializeField] private int textureSize = 1024;
        [SerializeField, Tooltip("Layer of Sima (\"Character\"). Only the character camera renders it: every other " +
                                 "camera has it removed when the lesson loads, so she can sit next to the UI safely.")]
        private int characterLayer = 31;

        [Header("Scene stage (saved in the scene)")]
        [SerializeField, Tooltip("Sima instance placed in the scene. This component never instantiates a character.")]
        private GameObject sceneCharacter;
        [SerializeField] private Camera sceneCamera;
        [SerializeField, Tooltip("RenderTexture asset the scene camera draws into (also shown by the lesson UI).")]
        private RenderTexture sceneTexture;
        [SerializeField, Tooltip("Off (scene stage): keep the camera where it was placed in the scene. " +
                                 "On: frame head and chest automatically when the lesson starts.")]
        private bool autoFrameCamera = false;

        [Header("Framing")]
        [SerializeField] private float cameraDistance = 1.25f;
        [Tooltip("Aim point between chest (0) and head (1).")]
        [SerializeField, Range(0f, 1f)] private float aimHeight = 0.45f;

        [Header("Idle pose (humanoid muscles, -1..1). Not a sign.")]
        [SerializeField, Range(-1f, 1f)] private float armDown = -0.6f;
        [SerializeField, Range(-1f, 1f)] private float armFront = 0.1f;
        [SerializeField, Range(0f, 0.1f)] private float breathing = 0.03f;

        private GameObject stage;
        private GameObject character;
        private Animator animator;
        private Camera stageCamera;
        private RenderTexture texture;
        private HumanPoseHandler poseHandler;
        private HumanPose pose;
        private readonly Dictionary<string, int> muscles = new Dictionary<string, int>();
        private PlayableGraph graph;
        private SkinnedMeshRenderer faceRenderer;
        private int blinkIndex = -1;
        private float nextBlink;
        private bool built;
        private bool ownsTexture;
        private Transform[] fingerBones = new Transform[0];
        private Quaternion[] fingerRotations = new Quaternion[0];
        private Transform[] skeleton = new Transform[0];
        private Vector3[] neutralPositions = new Vector3[0];
        private Quaternion[] neutralRotations = new Quaternion[0];

        public RenderTexture Texture => texture;
        public bool UsesSceneStage => sceneCharacter != null;
        public bool IsReady => character != null && animator != null && animator.isHuman;
        public bool IsDemonstrating => graph.IsValid() && graph.IsPlaying();

        public string Problem { get; private set; }

        public void Initialize(GameObject prefab, SignAnimationLibrary library, CharacterMaterialMap fallbacks, int renderer)
        {
            characterPrefab = prefab;
            signs = library;
            materialFallbacks = fallbacks;
            rendererIndex = renderer;
        }

        public bool Build()
        {
            if (built) return IsReady;
            built = true;
            if (sceneCharacter != null) return BuildFromScene();
            Problem = "No Sima is assigned (Scene Character). Run Idak Sawtak > Build Editable Screens.";
            return false;
        }

        private bool BuildFromScene()
        {
            character = sceneCharacter;
            stage = character.transform.parent != null ? character.transform.parent.gameObject : character;
            FixMaterials();
            PrepareMeshes();

            animator = character.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman)
            {
                Problem = "The scene character has no humanoid Animator.";
                return false;
            }
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            CaptureNeutralPose();
            InitPose();

            stageCamera = sceneCamera;
            if (stageCamera == null)
            {
                Problem = "The character camera isn't assigned on SignCharacterController.";
                return false;
            }
            texture = sceneTexture;
            if (texture == null)
            {
                int samples = Core.RenderTextureSafety.SupportedSamples(textureSize, textureSize, RenderTextureFormat.ARGB32, 24, 4);
                texture = new RenderTexture(textureSize, textureSize, 24, RenderTextureFormat.ARGB32) { name = "CharacterView", antiAliasing = samples };
                ownsTexture = true;
            }
            else Core.RenderTextureSafety.MakeSafe(texture);
            stageCamera.allowMSAA = texture.antiAliasing > 1;
            stageCamera.targetTexture = texture;

            ApplyIdlePose(0f);
            if (autoFrameCamera) Frame();
            Problem = null;
            return true;
        }

        private void InitPose()
        {
            poseHandler = new HumanPoseHandler(animator.avatar, animator.transform);
            poseHandler.GetHumanPose(ref pose);
            for (int i = 0; i < HumanTrait.MuscleCount; i++) muscles[HumanTrait.MuscleName[i]] = i;
            CacheFingerBones();
            FindBlink();
        }

        private void CacheFingerBones()
        {
            var bones = new List<Transform>();
            for (var b = HumanBodyBones.LeftThumbProximal; b <= HumanBodyBones.RightLittleDistal; b++)
            {
                var t = animator.GetBoneTransform(b);
                if (t != null) bones.Add(t);
            }
            fingerBones = bones.ToArray();
            fingerRotations = new Quaternion[fingerBones.Length];
        }

#if UNITY_EDITOR
        public void SetUpSceneStage(GameObject prefab, SignAnimationLibrary library, CharacterMaterialMap fallbacks, int renderer,
                                    GameObject instance, Camera camera, RenderTexture renderTexture)
        {
            Initialize(prefab, library, fallbacks, renderer);
            sceneCharacter = instance;
            sceneCamera = camera;
            sceneTexture = renderTexture;
            autoFrameCamera = false;

            character = instance;
            FixMaterials();
            animator = instance.GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman)
            {
                InitPose();
                ApplyIdlePose(0f);
                stageCamera = camera;
                Frame();
            }
            poseHandler?.Dispose();
            poseHandler = null;
            character = null;
            animator = null;
            stageCamera = null;
            faceRenderer = null;
            muscles.Clear();
        }
#endif

        public void SetRendering(bool on)
        {
            var cam = stageCamera != null ? stageCamera : sceneCamera;
            if (cam != null) cam.enabled = on;
        }

        public bool HasSign(string label) => signs != null && signs.GetVerified(label) != null;

        public float SignLength(string label)
        {
            var entry = signs != null ? signs.GetVerified(label) : null;
            return entry != null && entry.clip != null ? entry.clip.length : 0f;
        }

        public bool ShowSign(int number) => Play(signs != null ? signs.GetVerified(number) : null);

        public bool ShowSign(string label) => Play(signs != null ? signs.GetVerified(label) : null);

        private bool Play(SignAnimationLibrary.Entry entry)
        {
            StopSign();
            if (entry == null || !IsReady) return false;

            graph = PlayableGraph.Create("SignDemonstration");
            graph.SetTimeUpdateMode(DirectorUpdateMode.UnscaledGameTime);
            var output = AnimationPlayableOutput.Create(graph, "Sign", animator);
            var playable = AnimationClipPlayable.Create(graph, entry.clip);
            if (entry.holdLastFrame) playable.SetDuration(entry.clip.length);
            output.SetSourcePlayable(playable);
            graph.Play();
            return true;
        }

        public void StopSign()
        {
            if (!graph.IsValid()) return;
            graph.Destroy();
            RestoreNeutralPose();
            if (IsReady) ApplyIdlePose(Time.unscaledTime);
        }

        private void CaptureNeutralPose()
        {
            var all = character.GetComponentsInChildren<Transform>(true);
            skeleton = new Transform[all.Length - 1];
            neutralPositions = new Vector3[skeleton.Length];
            neutralRotations = new Quaternion[skeleton.Length];
            int n = 0;
            foreach (var t in all)
            {
                if (t == character.transform) continue;
                skeleton[n] = t;
                neutralPositions[n] = t.localPosition;
                neutralRotations[n] = t.localRotation;
                n++;
            }
        }

        private void RestoreNeutralPose()
        {
            for (int i = 0; i < skeleton.Length; i++)
            {
                if (skeleton[i] == null) continue;
                skeleton[i].localPosition = neutralPositions[i];
                skeleton[i].localRotation = neutralRotations[i];
            }
        }

        private static readonly List<SignCharacterController> Live = new List<SignCharacterController>();
        private Renderer[] ownRenderers = new Renderer[0];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetLive()
        {
            Live.Clear();
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        }

        private void Awake()
        {
            if (!Live.Contains(this)) Live.Add(this);
            if (sceneCharacter != null) ownRenderers = sceneCharacter.GetComponentsInChildren<Renderer>(true);
            if (Live.Count == 1)
            {
                RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
                RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
            }
            HideFromOtherCameras();
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => HideFromOtherCameras();

        private bool OwnsCamera(Camera cam) =>
            cam != null && (cam == sceneCamera || cam == stageCamera || (sceneTexture != null && cam.targetTexture == sceneTexture));

        private static SignCharacterController OwnerOf(Camera cam)
        {
            foreach (var c in Live) if (c != null && c.OwnsCamera(cam)) return c;
            return null;
        }

        private void HideFromOtherCameras()
        {
            int bit = 1 << characterLayer;
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (OwnerOf(cam) != null) cam.cullingMask |= bit;
                else cam.cullingMask &= ~bit;
            }
        }

        private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            var owner = OwnerOf(cam);
            if (owner == null) return;
            foreach (var c in Live) if (c != null) c.SetCharacterRendering(c == owner);
        }

        private static void OnEndCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (OwnerOf(cam) == null) return;
            foreach (var c in Live) if (c != null) c.SetCharacterRendering(true);
        }

        private void SetCharacterRendering(bool on)
        {
            foreach (var r in ownRenderers) if (r != null) r.forceRenderingOff = !on;
        }

        private void LateUpdate()
        {
            if (!IsReady) return;
            if (!graph.IsValid()) ApplyIdlePose(Time.unscaledTime);
            Blink();
        }

        private void ApplyIdlePose(float time)
        {
            // Null only after Unity recompiles scripts during Play Mode (the native pose handler can't survive that reload).
            if (poseHandler == null) return;
            for (int i = 0; i < fingerBones.Length; i++) fingerRotations[i] = fingerBones[i].localRotation;

            poseHandler.GetHumanPose(ref pose);
            SetMuscle("Left Arm Down-Up", armDown);
            SetMuscle("Right Arm Down-Up", armDown);
            SetMuscle("Left Arm Front-Back", armFront);
            SetMuscle("Right Arm Front-Back", armFront);
            SetMuscle("Spine Front-Back", breathing * Mathf.Sin(time * 1.6f));
            SetMuscle("Head Nod Down-Up", 0.5f * breathing * Mathf.Sin(time * 1.6f + 0.6f));
            poseHandler.SetHumanPose(ref pose);

            for (int i = 0; i < fingerBones.Length; i++) fingerBones[i].localRotation = fingerRotations[i];
        }

        private void SetMuscle(string name, float value)
        {
            if (muscles.TryGetValue(name, out int index)) pose.muscles[index] = value;
        }

        private void Frame()
        {
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            var chest = animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
            if (head == null || chest == null) return;
            Vector3 aim = Vector3.Lerp(chest.position, head.position, aimHeight);
            Vector3 forward = character.transform.forward;
            stageCamera.transform.position = aim + forward * cameraDistance + Vector3.down * 0.05f;
            stageCamera.transform.LookAt(aim);
        }

        private void FindBlink()
        {
            foreach (var renderer in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                if (mesh == null) continue;
                for (int i = 0; i < mesh.blendShapeCount; i++)
                    if (mesh.GetBlendShapeName(i).IndexOf("Blink", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        faceRenderer = renderer;
                        blinkIndex = i;
                        return;
                    }
            }
        }

        private void Blink()
        {
            if (faceRenderer == null || blinkIndex < 0) return;
            float t = Time.unscaledTime;
            if (t > nextBlink + 0.16f) nextBlink = t + UnityEngine.Random.Range(2.5f, 5f);
            float phase = Mathf.Clamp01((t - nextBlink) / 0.16f);
            faceRenderer.SetBlendShapeWeight(blinkIndex, t < nextBlink ? 0f : Mathf.Sin(phase * Mathf.PI) * 100f);
        }

        private void PrepareMeshes()
        {
            foreach (var mesh in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                mesh.updateWhenOffscreen = true;
                mesh.quality = SkinQuality.Bone4;
            }
        }

        private void FixMaterials()
        {
            if (materialFallbacks == null) return;
            foreach (var renderer in character.GetComponentsInChildren<Renderer>(true))
            {
                var shared = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    var original = shared[i];
                    if (original == null || original.shader.isSupported && original.shader.name != "Hidden/InternalErrorShader") continue;
                    var replacement = materialFallbacks.Find(original.name);
                    if (replacement == null) continue;
                    shared[i] = replacement;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = shared;
            }
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Live.Remove(this);
            if (Live.Count == 0)
            {
                RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
                RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            }
            if (graph.IsValid()) graph.Destroy();
            poseHandler?.Dispose();
            if (ownsTexture && texture != null)
            {
                texture.Release();
                Destroy(texture);
            }
        }
    }
}
