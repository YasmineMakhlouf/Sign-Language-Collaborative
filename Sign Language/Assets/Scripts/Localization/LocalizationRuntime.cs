using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SawtakBeidak.Localization
{
    public static class LocalizationRuntime
    {
        private static readonly HashSet<string> NoAutoMirror = new HashSet<string> { "SignUniverse", "RecognitionTest", "MainMenu" };

        private static readonly Dictionary<string, string[]> UserContentFields = new Dictionary<string, string[]>
        {
            { "MessageBubbleView", new[] { "bodyLabel", "replyBodyLabel", "replySenderLabel" } },
            { "ConversationRowView", new[] { "nameLabel", "previewLabel" } },
            { "ConversationPanel", new[] { "nameLabel", "replyBarBody", "replyBarSender" } },
            { "MessageOptionsSheet", new[] { "previewLabel" } },
            { "UserCardView", new[] { "nameLabel", "handleLabel" } },
            { "UserProfilePanel", new[] { "nameLabel", "handleLabel", "bioLabel" } },
            { "LeaderboardRowView", new[] { "nameLabel" } },
            { "ProfileScreenController", new[] { "displayNameLabel", "usernameLabel", "bioLabel" } },
            { "UserDetailPanel", new[] { "nameLabel", "handleLabel" } },
            { "UniverseNameLabel", new[] { "text" } },
            { "AdminNameRowView", new[] { "nameLabel" } },
            { "AdminNamesPanel", new[] { "confirmName" } },
            { "NamePlaybackPanel", new[] { "nameLabel", "currentLetter", "stripLetters" } },
            { "NameSubmissionPanel", new[] { "successName", "letterLabel", "stripLetters" } },
            { "SignUniverseScreen", new[] { "infoName", "myName" } },
            { "ArabicInputMirror", new[] { "display" } },
            { "MatchTileView", new[] { "label" } },
            { "MemoryCardView", new[] { "label" } },
            { "QuizScreen", new[] { "numberLabels", "thumbLetters", "targetNumberLabel" } },
            { "LessonScreen", new[] { "numberLabel" } },
            { "CameraChallengeGame", new[] { "targetLabel" } },
        };

        private static readonly HashSet<TMP_Text> pending = new HashSet<TMP_Text>();
        private static bool initialized;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            pending.Clear();
            initialized = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            TMPro_EventManager.TEXT_CHANGED_EVENT.Remove(OnTextChanged);
            TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged);
            var runner = new GameObject("[Localization]") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(runner);
            runner.AddComponent<LocalizationRunner>();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "Canvas" && MirrorsScene(scene.name))
                {
                    var safeArea = root.transform.Find("SafeArea");
                    if (safeArea != null && safeArea.GetComponent<RtlMirror>() == null) safeArea.gameObject.AddComponent<RtlMirror>();
                }
                Prepare(root);
            }
        }

        public static bool MirrorsScene(string sceneName) => !NoAutoMirror.Contains(sceneName);

        public static void Prepare(GameObject root)
        {
            if (root == null || !Application.isPlaying) return;
            foreach (var label in root.GetComponentsInChildren<TMP_Text>(true)) Attach(label);
        }

        public static void Attach(TMP_Text label)
        {
            if (label == null || label.GetComponent<LocalizedText>() != null || IsTypedText(label)) return;
            bool userContent = IsUserContent(label);
            var localized = label.gameObject.AddComponent<LocalizedText>();
            if (userContent) localized.TranslateText = false;
        }

        private static void OnTextChanged(Object obj)
        {
            if (obj is TMP_Text label && label != null && label.GetComponent<LocalizedText>() == null) pending.Add(label);
        }

        private static bool IsTypedText(TMP_Text label)
        {
            foreach (var input in label.GetComponentsInParent<TMP_InputField>(true))
                if (input.textComponent == label) return true;
            return false;
        }

        private static bool IsUserContent(TMP_Text label)
        {
            var t = label.transform;
            for (int depth = 0; t != null && depth < 8; depth++, t = t.parent)
            {
                foreach (var behaviour in t.GetComponents<MonoBehaviour>())
                {
                    if (behaviour == null) continue;
                    var type = behaviour.GetType();
                    if (!UserContentFields.TryGetValue(type.Name, out var fields)) continue;
                    foreach (var name in fields)
                    {
                        var field = FindField(type, name);
                        if (field == null) continue;
                        var value = field.GetValue(behaviour);
                        if (ReferenceEquals(value, label)) return true;
                        if (value is TMP_Text[] array && Array.IndexOf(array, label) >= 0) return true;
                    }
                }
            }
            return false;
        }

        private static FieldInfo FindField(Type type, string name)
        {
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                var f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (f != null) return f;
            }
            return null;
        }

        private static readonly List<TMP_Text> batch = new List<TMP_Text>();

        internal static void Tick()
        {
            if (pending.Count > 0)
            {
                batch.Clear();
                batch.AddRange(pending);
                pending.Clear();
                foreach (var label in batch) Attach(label);
            }
            LocalizedText.CheckAll();
        }
    }
}
