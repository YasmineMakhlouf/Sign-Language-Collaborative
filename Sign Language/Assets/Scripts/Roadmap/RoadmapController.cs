using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Learning;
using SawtakBeidak.Supabase;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.Roadmap
{
    public class RoadmapController : MonoBehaviour, IScreenShownHandler
    {
        [SerializeField] private ScrollRect scrollRect;
        [SerializeField] private RectTransform levelNodesRoot;
        [SerializeField] private RectTransform unitCardsRoot;
        [SerializeField, Tooltip("Open at the bottom of the path (first levels).")]
        private bool startAtBottom = true;

        private readonly Dictionary<LevelNodeView, RoadmapLesson> lessonByNode = new Dictionary<LevelNodeView, RoadmapLesson>();
        private readonly Dictionary<UnitCardView, RoadmapUnit> unitByCard = new Dictionary<UnitCardView, RoadmapUnit>();
        private LearningService learning;
        private RoadmapData data;
        private bool loading;
        private Coroutine unlockRoutine;

        private void Awake()
        {
            if (levelNodesRoot != null)
                foreach (var node in levelNodesRoot.GetComponentsInChildren<LevelNodeView>(true))
                {
                    node.Clicked += OnLevelClicked;
                    node.SetData(node.UnitNumber, node.LevelNumber, LevelNodeState.Locked, 0);
                }

            if (unitCardsRoot != null)
                foreach (var card in unitCardsRoot.GetComponentsInChildren<UnitCardView>(true))
                    card.Clicked += OnUnitClicked;
        }

        private static float? savedScrollPosition;
        private static string savedScrollUser;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSavedPosition()
        {
            savedScrollPosition = null;
            savedScrollUser = null;
        }

        private static string CurrentUserId => SupabaseClient.Shared?.Auth.CurrentSession?.userId;

        private IEnumerator Start()
        {
            learning = LearningService.Create();
            _ = LoadAsync();

            if (scrollRect == null) yield break;
            yield return null;
            Canvas.ForceUpdateCanvases();
            scrollRect.StopMovement();
            if (savedScrollPosition.HasValue && savedScrollUser == CurrentUserId)
                scrollRect.verticalNormalizedPosition = savedScrollPosition.Value;
            else if (startAtBottom)
                scrollRect.verticalNormalizedPosition = 0f;
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime) _ = LoadAsync();
        }

        private void OnDestroy()
        {
            if (scrollRect == null) return;
            savedScrollPosition = Mathf.Clamp01(scrollRect.verticalNormalizedPosition);
            savedScrollUser = CurrentUserId;
        }

        private async Task LoadAsync()
        {
            if (loading || learning == null) return;
            loading = true;
            try
            {
                var result = await learning.LoadRoadmapAsync();
                if (this == null) return;
                if (result.Success) Bind(result.Value);
                else if (result.Error.Kind == SupabaseErrorKind.NotSignedIn)
                    Debug.LogWarning("[Roadmap] Nobody is signed in, so no lessons were loaded and every level stays empty. " +
                                     "Start Play from the Splash (MainMenu) scene and log in.");
                else
                    Debug.LogWarning($"[Roadmap] Couldn't load units/lessons; levels stay locked until they load. {result.Error}");
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                loading = false;
            }
        }

        private void Bind(RoadmapData loaded)
        {
            data = loaded;
            lessonByNode.Clear();
            unitByCard.Clear();

            if (unitCardsRoot != null)
                foreach (var card in unitCardsRoot.GetComponentsInChildren<UnitCardView>(true))
                {
                    int index = card.UnitNumber - 1;
                    if (index >= 0 && index < data.Units.Count)
                    {
                        var unit = data.Units[index];
                        unitByCard[card] = unit;
                        card.SetContent(Loc.T("Unit {0}", card.UnitNumber), unit.Unit.Title, unit.Unlocked);
                    }
                    else card.SetContent(Loc.T("Unit {0}", card.UnitNumber), "Coming soon", false);
                }

            int shown = 0;
            if (levelNodesRoot != null)
                foreach (var node in levelNodesRoot.GetComponentsInChildren<LevelNodeView>(true))
                {
                    RoadmapLesson lesson = null;
                    int unitIndex = node.UnitNumber - 1;
                    int lessonIndex = node.LevelNumber - 1;
                    if (unitIndex >= 0 && unitIndex < data.Units.Count && lessonIndex >= 0 && lessonIndex < data.Units[unitIndex].Lessons.Count)
                        lesson = data.Units[unitIndex].Lessons[lessonIndex];

                    if (lesson == null)
                    {
                        node.SetData(node.UnitNumber, node.LevelNumber, LevelNodeState.Locked, 0);
                        continue;
                    }
                    shown++;
                    lessonByNode[node] = lesson;
                    node.SetQuiz(lesson.Lesson.IsQuiz);
                    node.SetData(node.UnitNumber, node.LevelNumber, StateFor(lesson), lesson.Stars);
                }

            int total = 0;
            foreach (var unit in data.Units) total += unit.Lessons.Count;
            if (shown < total)
                Debug.LogWarning($"[Roadmap] {total - shown} published lesson(s) have no node in the Roadmap scene " +
                                 "(the scene has fixed slots per unit). Add nodes to show them.");
            if (data.Units.Count == 0)
                Debug.LogWarning("[Roadmap] No published units are visible. Either none are published, or the database " +
                                 "doesn't let signed-in users read units/lessons (check their RLS SELECT policies).");
            if (!data.ProgressLoaded) Debug.LogWarning("[Roadmap] Progress couldn't be loaded: lessons show as not started.");
            else QueueUnlocks();
        }

        private void QueueUnlocks()
        {
            string user = CurrentUserId;
            if (user == null || unlockRoutine != null) return;
            var ordered = new List<(LevelNodeView node, RoadmapLesson lesson)>();
            foreach (var pair in lessonByNode)
                if (pair.Value.Availability != LessonAvailability.Locked) ordered.Add((pair.Key, pair.Value));
            ordered.Sort((a, b) => a.node.UnitNumber != b.node.UnitNumber ? a.node.UnitNumber.CompareTo(b.node.UnitNumber)
                                                                          : a.node.LevelNumber.CompareTo(b.node.LevelNumber));
            var seen = LevelUnlockMemory.Load(user);
            var open = ordered.ConvertAll(x => x.lesson.Lesson.Id);
            if (seen == null)
            {
                LevelUnlockMemory.Save(user, open);
                return;
            }
            var fresh = new List<LevelNodeView>();
            foreach (var x in ordered)
            {
                if (seen.Contains(x.lesson.Lesson.Id)) continue;
                if (x.lesson.Availability == LessonAvailability.Available) fresh.Add(x.node);
                else seen.Add(x.lesson.Lesson.Id);
            }
            LevelUnlockMemory.Save(user, seen);
            if (fresh.Count > 0) unlockRoutine = StartCoroutine(PlayUnlocks(fresh, user));
        }

        private IEnumerator PlayUnlocks(List<LevelNodeView> nodes, string user)
        {
            foreach (var node in nodes)
            {
                if (node == null || !lessonByNode.TryGetValue(node, out var lesson)) continue;
                while (this != null && (SceneTransition.IsLoading || !IsVisible(node))) yield return null;
                if (this == null) yield break;
                var seen = LevelUnlockMemory.Load(user) ?? new HashSet<string>();
                seen.Add(lesson.Lesson.Id);
                LevelUnlockMemory.Save(user, seen);
                UI.ScreenReaderBridge.Announce(Loc.T("New level unlocked!"));
                yield return node.PlayUnlock();
                yield return new WaitForSecondsRealtime(0.2f);
            }
            unlockRoutine = null;
        }

        private readonly Vector3[] corners = new Vector3[4];

        private bool IsVisible(LevelNodeView node)
        {
            if (scrollRect == null || scrollRect.viewport == null) return true;
            if (!node.isActiveAndEnabled) return false;
            ((RectTransform)node.transform).GetWorldCorners(corners);
            float nodeMin = corners[0].y, nodeMax = corners[1].y;
            scrollRect.viewport.GetWorldCorners(corners);
            float margin = (nodeMax - nodeMin) * 0.25f;
            return nodeMin + margin >= corners[0].y && nodeMax - margin <= corners[1].y;
        }

        private static LevelNodeState StateFor(RoadmapLesson lesson)
        {
            switch (lesson.Availability)
            {
                case LessonAvailability.Completed: return LevelNodeState.Completed;
                case LessonAvailability.Available: return LevelNodeState.Current;
                default: return LevelNodeState.Locked;
            }
        }

        private async void OnLevelClicked(LevelNodeView node)
        {
            if (!lessonByNode.TryGetValue(node, out var lesson))
            {
                if (data == null)
                    Debug.LogWarning($"[Roadmap] Unit {node.UnitNumber}, level {node.LevelNumber}: no lessons are loaded " +
                                     "(not signed in, or loading failed; see the [Roadmap] message above).");
                else
                    Debug.Log($"[Roadmap] Unit {node.UnitNumber}, level {node.LevelNumber} has no published lesson yet.");
                return;
            }
            if (lesson.Availability == LessonAvailability.Locked)
            {
#if UNITY_EDITOR
                if (Learning.Lessons.LessonNavigation.IsSupported(data, lesson))
                {
                    Debug.LogWarning($"[Roadmap] '{lesson.Lesson.Title}' is locked; opening it anyway (DEVELOPMENT unlock).");
                    Learning.Lessons.LessonNavigation.Open(lesson.Lesson);
                    return;
                }
#endif
                Debug.Log($"[Roadmap] '{lesson.Lesson.Title}' is locked: complete the previous lesson first.");
                return;
            }

            if (Learning.Lessons.LessonNavigation.IsSupported(data, lesson))
            {
                Learning.Lessons.LessonNavigation.Open(lesson.Lesson);
                return;
            }

            var result = await learning.Content.GetLessonContentAsync(lesson.Lesson.Id);
            if (this == null) return;
            if (!result.Success) Debug.LogWarning($"[Roadmap] Couldn't load '{lesson.Lesson.Title}': {result.Error}");
            else if (result.Value == null) Debug.LogWarning($"[Roadmap] '{lesson.Lesson.Title}' is no longer published.");
            else
                Debug.Log($"[Roadmap] '{lesson.Lesson.Title}' loaded: {result.Value.Exercises.Count} exercise(s) " +
                          $"({result.Value.GradedCount} graded), {result.Value.SkippedExercises} skipped. " +
                          "The lesson screen isn't implemented yet.");
        }

        private void OnUnitClicked(UnitCardView card)
        {
            if (unitByCard.TryGetValue(card, out var unit))
                Debug.Log($"[Roadmap] Unit '{unit.Unit.Title}': {unit.Lessons.Count} lesson(s), " +
                          $"{(unit.Unlocked ? "unlocked" : "locked")}{(unit.Completed ? ", completed" : "")}.");
            else
                Debug.Log($"[Roadmap] Unit {card.UnitNumber} card tapped ({(card.Unlocked ? "unlocked" : "locked")}).");
        }
    }
}
