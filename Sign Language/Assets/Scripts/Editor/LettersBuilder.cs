using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SawtakBeidak.Games;
using SawtakBeidak.Learning;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Learning.Quiz;
using SawtakBeidak.Roadmap;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SawtakBeidak.EditorTools
{
    public static class LettersBuilder
    {
        private const string Title = "Letters";
        private const string LibraryPath = "Assets/Art/Lesson/SignAnimationLibrary.asset";
        private const string SignsFolder = "Assets/Art/Lesson/Signs";
        private const string QuizScenePath = "Assets/Scenes/Quiz.unity";
        private const string RoadmapScenePath = "Assets/Scenes/Roadmap.unity";
        private const string VerifiedNote = "Created by the project owner for the Letters unit (connected 2026-11-13)";

        private static readonly (string font, string fallback)[] FontFallbacks =
        {
            ("Assets/Fonts/Fredoka-VariableFont_wdth,wght SDF.asset", "Assets/Fonts/Almarai-Bold SDF.asset"),
            ("Assets/Fonts/Comfortaa-VariableFont_wght SDF.asset", "Assets/Fonts/Almarai-Regular SDF.asset"),
        };

        private const float NodeStep = RoadmapLayoutRules.NodeStep;
        private const float ZigzagAmplitude = RoadmapLayoutRules.ZigzagAmplitude;
        private const float ZigzagFrequency = RoadmapLayoutRules.ZigzagFrequency;
        private const float DecorationX = 395f;
        private const int LettersUnit = 2;

        [MenuItem("Idak Sawtak/Letters/Apply Letters Patches (keeps your edits)", priority = 210)]
        public static void ApplyMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string returnTo = SceneManager.GetActiveScene().path;
            var report = new StringBuilder();
            try
            {
                PatchLibrary(report);
                PatchFonts(report);
                PatchQuizScene(report);
                PatchRoadmap(report);
                PatchLessonScene(report);
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                report.AppendLine("\nFAILED: " + e.Message);
            }
            if (!string.IsNullOrEmpty(returnTo) && File.Exists(returnTo) && SceneManager.GetActiveScene().path != returnTo)
                EditorSceneManager.OpenScene(returnTo, OpenSceneMode.Single);
            Debug.Log("[Letters] " + report);
            EditorUtility.DisplayDialog(Title, report.ToString(), "OK");
        }

        [MenuItem("Idak Sawtak/Letters/Check Letter Animations", priority = 211)]
        public static void CheckMenu()
        {
            var report = new StringBuilder();
            CheckLibrary(report);
            Debug.Log("[Letters] " + report);
            EditorUtility.DisplayDialog(Title, report.ToString(), "OK");
        }

        private static void PatchLibrary(StringBuilder report)
        {
            var library = AssetDatabase.LoadAssetAtPath<SignAnimationLibrary>(LibraryPath);
            if (library == null) { report.AppendLine("• Sign Animation Library not found at " + LibraryPath + "."); return; }
            int added = 0;
            var missing = new List<string>();
            var notHumanoid = new List<string>();
            foreach (var letter in LetterCatalog.All)
            {
                if (library.entries.Any(e => e != null && e.key == letter.Id)) continue;
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{SignsFolder}/Letter_{letter.Id}.anim");
                if (clip == null) { missing.Add(letter.Id); continue; }
                if (!clip.isHumanMotion) { notHumanoid.Add(letter.Id); continue; }
                library.entries.Add(new SignAnimationLibrary.Entry
                {
                    key = letter.Id, number = -1, clip = clip, verified = true, verifiedAgainst = VerifiedNote, holdLastFrame = true,
                });
                added++;
            }
            if (added > 0) EditorUtility.SetDirty(library);
            report.AppendLine(added > 0 ? $"• Animation library: added {added} letter clip(s)." : "• Animation library: letters already there.");
            if (missing.Count > 0) report.AppendLine("  MISSING clips (Sima won't demonstrate these): " + string.Join(", ", missing.Select(m => $"Letter_{m}.anim")));
            if (notHumanoid.Count > 0) report.AppendLine("  NOT humanoid (skipped): " + string.Join(", ", notHumanoid));
            CheckLibrary(report);
        }

        private static void CheckLibrary(StringBuilder report)
        {
            var library = AssetDatabase.LoadAssetAtPath<SignAnimationLibrary>(LibraryPath);
            if (library == null) { report.AppendLine("• Sign Animation Library not found."); return; }
            int ok = 0;
            var problems = new List<string>();
            var byContent = new Dictionary<string, List<string>>();
            foreach (var letter in LetterCatalog.All)
            {
                var entries = library.entries.Where(e => e != null && e.key == letter.Id).ToList();
                if (entries.Count == 0) { problems.Add($"{letter.Id} ({letter.Arabic}): no entry"); continue; }
                if (entries.Count > 1) problems.Add($"{letter.Id}: {entries.Count} entries (the first verified one is used)");
                var entry = library.GetVerified(letter.Id);
                if (entry == null) { problems.Add($"{letter.Id} ({letter.Arabic}): not verified or not humanoid"); continue; }
                if (entry.clip.name != "Letter_" + letter.Id) problems.Add($"{letter.Id}: uses clip '{entry.clip.name}'");
                ok++;
                string path = AssetDatabase.GetAssetPath(entry.clip);
                string hash = File.Exists(path)
                    ? Convert.ToBase64String(System.Security.Cryptography.MD5.Create().ComputeHash(
                        Encoding.UTF8.GetBytes(string.Join("\n", File.ReadAllLines(path).Where(l => !l.TrimStart().StartsWith("m_Name:"))))))
                    : path;
                if (!byContent.TryGetValue(hash, out var same)) byContent[hash] = same = new List<string>();
                same.Add(letter.Id);
            }
            report.AppendLine($"• Letter clips ready: {ok} of {LetterCatalog.All.Count}.");
            foreach (var p in problems) report.AppendLine("  - " + p);
            foreach (var group in byContent.Values.Where(g => g.Count > 1))
                report.AppendLine("  WARNING identical animations: " + string.Join(" = ", group) +
                                  " (Sima signs them the same way; please check the clips).");
        }

        private static void PatchFonts(StringBuilder report)
        {
            foreach (var (fontPath, fallbackPath) in FontFallbacks)
            {
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontPath);
                var fallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fallbackPath);
                if (font == null || fallback == null) { report.AppendLine($"• Font not found: {(font == null ? fontPath : fallbackPath)}"); continue; }
                if (font.fallbackFontAssetTable == null) font.fallbackFontAssetTable = new List<TMP_FontAsset>();
                if (font.fallbackFontAssetTable.Contains(fallback)) { report.AppendLine($"• {font.name}: Arabic fallback already set."); continue; }
                font.fallbackFontAssetTable.Add(fallback);
                EditorUtility.SetDirty(font);
                report.AppendLine($"• {font.name}: added {fallback.name} as the Arabic fallback.");
            }
        }

        private static void PatchQuizScene(StringBuilder report)
        {
            if (!File.Exists(QuizScenePath)) { report.AppendLine("• Quiz.unity not found: run Idak Sawtak > Quiz > Build Quiz Scene first."); return; }
            var scene = EditorSceneManager.OpenScene(QuizScenePath, OpenSceneMode.Single);
            var screen = Object.FindFirstObjectByType<QuizScreen>(FindObjectsInactive.Include);
            if (screen == null) { report.AppendLine("• Quiz.unity has no QuizScreen."); return; }
            var data = new SerializedObject(screen);
            var characterCard = data.FindProperty("characterCard").objectReferenceValue as GameObject;
            var cameraCard = data.FindProperty("cameraCard").objectReferenceValue as GameObject;
            var target = data.FindProperty("targetNumberLabel").objectReferenceValue as TMP_Text;
            bool changed = false;

            if (characterCard == null || cameraCard == null || characterCard.transform.parent != cameraCard.transform.parent)
                report.AppendLine("• Quiz.unity: the Sima and camera cards aren't under one Stage; the demo above the camera is off.");
            else
            {
                var stage = characterCard.transform.parent.gameObject;
                if (stage.GetComponent<VerticalLayoutGroup>() == null)
                {
                    characterCard.transform.SetSiblingIndex(0);
                    cameraCard.transform.SetSiblingIndex(1);
                    var layout = stage.AddComponent<VerticalLayoutGroup>();
                    layout.spacing = 16f;
                    layout.childControlWidth = layout.childControlHeight = true;
                    layout.childForceExpandWidth = layout.childForceExpandHeight = true;
                    layout.childAlignment = TextAnchor.UpperCenter;
                    changed = true;
                    report.AppendLine("• Quiz.unity: Stage now stacks Sima above the camera when both are shown.");
                }
                else report.AppendLine("• Quiz.unity: Stage layout already there.");
            }

            if (target != null && !target.enableAutoSizing)
            {
                target.enableAutoSizing = true;
                target.fontSizeMax = Mathf.Max(target.fontSize, 40f);
                target.fontSizeMin = 32f;
                EditorUtility.SetDirty(target);
                changed = true;
                report.AppendLine("• Quiz.unity: target badge text auto-sizes (two-letter signs like لا).");
            }

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        internal static void PatchRoadmap(StringBuilder report)
        {
            if (!File.Exists(RoadmapScenePath)) { report.AppendLine("• Roadmap.unity not found."); return; }
            PatchLevelNodePrefab(report);
            var scene = EditorSceneManager.OpenScene(RoadmapScenePath, OpenSceneMode.Single);
            bool changed = false;

            bool roadChanged = false;
            foreach (var group in AllNodes().GroupBy(n => (n.UnitNumber, n.LevelNumber)).Where(g => g.Count() > 1))
                foreach (var extra in group.Skip(1))
                {
                    report.AppendLine($"• Roadmap.unity: removed duplicate node {extra.name}.");
                    Object.DestroyImmediate(extra.gameObject);
                    changed = roadChanged = true;
                }

            for (int unit = 1; unit <= RoadmapLayoutRules.BuiltUnits; unit++)
            {
                int target = RoadmapLayoutRules.LevelsPerUnit[unit - 1];
                var unitNodes = AllNodes().Where(n => n.UnitNumber == unit).OrderBy(n => n.LevelNumber).ToList();
                if (unitNodes.Count == 0) { report.AppendLine($"• Roadmap.unity: no Unit {unit} nodes found."); continue; }
                foreach (var extra in unitNodes.Where(n => n.LevelNumber > target).OrderByDescending(n => n.LevelNumber).ToList())
                {
                    RemoveLevelNode(extra, report);
                    changed = roadChanged = true;
                }
                int have = AllNodes().Where(n => n.UnitNumber == unit).Select(n => n.LevelNumber).DefaultIfEmpty(0).Max();
                if (have < target)
                {
                    var last = AllNodes().Where(n => n.UnitNumber == unit).OrderBy(n => n.LevelNumber).Last();
                    AddUnitLevels(last, have, target - have, report);
                    changed = roadChanged = true;
                }
                if (have >= target) report.AppendLine($"• Roadmap.unity: Unit {unit} has {target} levels.");
            }
            RenumberRoadPoints();

            if (roadChanged)
            {
                if (PlaceUnitCards(report)) changed = true;
                if (RemoveOverlappingDecorations(report)) changed = true;
            }

            foreach (var node in AllNodes())
            {
                bool quiz = RoadmapLayoutRules.LastLevelIsQuiz(node.UnitNumber) &&
                            node.LevelNumber == RoadmapLayoutRules.LevelsPerUnit[node.UnitNumber - 1];
                if (node.IsQuiz == quiz) continue;
                node.SetQuiz(quiz);
                RecordOverrides(node.gameObject);
                changed = true;
            }

            var card = Object.FindObjectsByType<UnitCardView>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(c => c.UnitNumber == LettersUnit);
            if (card != null)
            {
                var cardData = new SerializedObject(card);
                if (cardData.FindProperty("subtitle").stringValue != "Letters")
                {
                    card.SetData(LettersUnit, "Unit 2", "Letters", false, null, InlineArabic.Fix("اب", ArabicShaper.Shape));
                    RecordOverrides(card.gameObject);
                    changed = true;
                    report.AppendLine("• Roadmap.unity: Unit 2 card shows \"Letters\" (اب icon).");
                }
            }

            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        private static List<LevelNodeView> AllNodes() =>
            Object.FindObjectsByType<LevelNodeView>(FindObjectsInactive.Include, FindObjectsSortMode.None).ToList();

        private static RectTransform RoadPoints(RectTransform content)
        {
            var path = content.GetComponentInChildren<RoadPath>(true);
            return path != null ? new SerializedObject(path).FindProperty("pointsRoot").objectReferenceValue as RectTransform : null;
        }

        private static RectTransform PointAt(RectTransform points, Vector2 position)
        {
            if (points == null) return null;
            RectTransform best = null;
            float bestDistance = 40f;
            foreach (Transform p in points)
            {
                float d = Vector2.Distance(((RectTransform)p).anchoredPosition, position);
                if (d < bestDistance) { bestDistance = d; best = (RectTransform)p; }
            }
            return best;
        }

        private static List<RectTransform> Movables(RectTransform content, RectTransform points)
        {
            var movable = new List<RectTransform>();
            foreach (Transform group in content)
            {
                foreach (Transform child in group) if (child is RectTransform r && child != points) movable.Add(r);
                if (points != null && group == points.parent)
                    foreach (Transform p in points) movable.Add((RectTransform)p);
            }
            return movable.Distinct().Where(r => r.anchorMin == r.anchorMax).ToList();
        }

        private static int ShiftAbove(RectTransform content, float y, float delta)
        {
            int moved = 0;
            foreach (var rect in Movables(content, RoadPoints(content)))
            {
                if (rect.anchoredPosition.y <= y + 1f) continue;
                Undo.RecordObject(rect, "Roadmap layout");
                rect.anchoredPosition += new Vector2(0f, delta);
                RecordOverrides(rect.gameObject);
                moved++;
            }
            content.sizeDelta += new Vector2(0f, delta);
            return moved;
        }

        private static void RemoveLevelNode(LevelNodeView node, StringBuilder report)
        {
            var rect = (RectTransform)node.transform;
            var content = (RectTransform)rect.parent.parent;
            float y = rect.anchoredPosition.y;
            var point = PointAt(RoadPoints(content), rect.anchoredPosition);
            if (point != null) Object.DestroyImmediate(point.gameObject);
            var removed = new List<string>();
            var decorations = content.Find("Decorations");
            if (decorations != null)
                foreach (var deco in decorations.Cast<Transform>().ToList())
                {
                    float dy = ((RectTransform)deco).anchoredPosition.y;
                    if (dy > y - NodeStep + 1f && dy <= y + 1f) { removed.Add(deco.name); Object.DestroyImmediate(deco.gameObject); }
                }
            string name = node.name;
            Object.DestroyImmediate(node.gameObject);
            int moved = ShiftAbove(content, y, -NodeStep);
            report.AppendLine($"• Roadmap.unity: removed {name} (no lesson){(removed.Count > 0 ? ", with " + string.Join(", ", removed) : "")}; " +
                              $"moved {moved} object(s) above it down {NodeStep:0} px.");
        }

        private static void RenumberRoadPoints()
        {
            var anyNode = AllNodes().FirstOrDefault();
            if (anyNode == null) return;
            var points = RoadPoints((RectTransform)anyNode.transform.parent.parent);
            if (points == null) return;
            for (int i = 0; i < points.childCount; i++) points.GetChild(i).name = $"RoadPoint_{i:00}";
        }

        private static bool PlaceUnitCards(StringBuilder report)
        {
            bool changed = false;
            var nodes = AllNodes();
            if (nodes.Count == 0) return false;
            var points = RoadPoints((RectTransform)nodes[0].transform.parent.parent);
            foreach (var card in Object.FindObjectsByType<UnitCardView>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                int unit = card.UnitNumber;
                var before = nodes.Where(n => n.UnitNumber == unit - 1).OrderBy(n => n.LevelNumber).LastOrDefault();
                var after = nodes.Where(n => n.UnitNumber == unit).OrderBy(n => n.LevelNumber).FirstOrDefault();
                if (unit < 2 || before == null || after == null) continue;
                var b = (RectTransform)before.transform;
                var a = (RectTransform)after.transform;
                var c = (RectTransform)card.transform;
                float side = RoadmapLayoutRules.CardSide(b.anchoredPosition.x, a.anchoredPosition.x);
                var position = new Vector2(side * Mathf.Max(Mathf.Abs(c.anchoredPosition.x), RoadmapLayoutRules.CardOffsetX),
                                           (b.anchoredPosition.y + a.anchoredPosition.y) * 0.5f);
                var size = c.sizeDelta.x > 0f ? c.sizeDelta : new Vector2(RoadmapLayoutRules.CardWidth, RoadmapLayoutRules.CardHeight);
                float dx = RoadmapLayoutRules.ClearanceShift(b.anchoredPosition, a.anchoredPosition, position.x, position.y,
                                                             size.x * c.localScale.x, size.y * c.localScale.y);
                if (Vector2.Distance(c.anchoredPosition, position) > 0.5f)
                {
                    Undo.RecordObject(c, "Roadmap layout");
                    c.anchoredPosition = position;
                    RecordOverrides(card.gameObject);
                    changed = true;
                }
                if (Mathf.Abs(dx) > 0.5f)
                {
                    foreach (var r in new[] { b, a })
                    {
                        var point = PointAt(points, r.anchoredPosition);
                        Undo.RecordObject(r, "Roadmap layout");
                        r.anchoredPosition += new Vector2(dx, 0f);
                        RecordOverrides(r.gameObject);
                        if (point != null) point.anchoredPosition += new Vector2(dx, 0f);
                    }
                    report.AppendLine($"• Roadmap.unity: {before.name} and {after.name} moved {dx:+0;-0} px so the road passes beside {card.name}.");
                    changed = true;
                }
            }
            return changed;
        }

        private static bool RemoveOverlappingDecorations(StringBuilder report)
        {
            var nodes = AllNodes();
            if (nodes.Count == 0) return false;
            var content = (RectTransform)nodes[0].transform.parent.parent;
            var decorations = content.Find("Decorations");
            if (decorations == null) return false;
            var solid = nodes.Select(n => (RectTransform)n.transform)
                .Concat(Object.FindObjectsByType<UnitCardView>(FindObjectsInactive.Include, FindObjectsSortMode.None).Select(c => (RectTransform)c.transform))
                .ToList();
            var goal = nodes[0].transform.parent.Find("Goal_Trophy");
            if (goal != null) solid.Add((RectTransform)goal);
            var removed = new List<string>();
            foreach (var deco in decorations.Cast<Transform>().ToList())
            {
                var box = Box((RectTransform)deco);
                if (solid.Any(s => Overlaps(box, Box(s)))) { removed.Add(deco.name); Object.DestroyImmediate(deco.gameObject); }
            }
            if (removed.Count > 0) report.AppendLine("• Roadmap.unity: removed decorations covering a level or card: " + string.Join(", ", removed));
            return removed.Count > 0;
        }

        private static Rect Box(RectTransform r)
        {
            var size = Vector2.Scale(r.sizeDelta, r.localScale);
            var min = r.anchoredPosition - Vector2.Scale(size, r.pivot);
            return new Rect(min, size);
        }

        private static bool Overlaps(Rect a, Rect b) => a.xMin < b.xMax && b.xMin < a.xMax && a.yMin < b.yMax && b.yMin < a.yMax;

        private static void PatchLevelNodePrefab(StringBuilder report)
        {
            const string path = "Assets/Prefabs/Roadmap/LevelNode.prefab";
            if (!File.Exists(path)) { report.AppendLine("• LevelNode.prefab not found."); return; }
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var view = root.GetComponent<LevelNodeView>();
                var data = new SerializedObject(view);
                if (data.FindProperty("quizBadge").objectReferenceValue != null) { report.AppendLine("• LevelNode.prefab: quiz badge already there."); return; }
                var face = data.FindProperty("face").objectReferenceValue as Image;
                if (face == null) { report.AppendLine("• LevelNode.prefab: no Face image; quiz badge not added."); return; }
                var badge = RoadmapBuilder.AddQuizBadge(face.transform, RoadmapSpriteFactory.Circle, RoadmapSpriteFactory.Trophy);
                data.FindProperty("quizBadge").objectReferenceValue = badge;
                data.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                report.AppendLine("• LevelNode.prefab: added the trophy badge for final quizzes.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void PatchLessonScene(StringBuilder report)
        {
            const string path = "Assets/Scenes/Lesson.unity";
            if (!File.Exists(path)) { report.AppendLine("• Lesson.unity not found."); return; }
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var screen = Object.FindFirstObjectByType<Learning.Lessons.LessonScreen>(FindObjectsInactive.Include);
            if (screen == null) { report.AppendLine("• Lesson.unity has no LessonScreen."); return; }
            bool changed = false;
            if (screen.HasReplayButton) report.AppendLine("• Lesson.unity: Replay button already there.");
            else if (screen.AddReplayButtonInEditor())
            {
                changed = true;
                report.AppendLine("• Lesson.unity: added a Replay button to Sima's card (every learning level).");
            }
            else report.AppendLine("• Lesson.unity: the saved lesson layout is missing; run Build Editable Screens first.");

            var badge = new SerializedObject(screen).FindProperty("numberLabel").objectReferenceValue as TMP_Text;
            if (badge != null && !badge.enableAutoSizing)
            {
                badge.enableAutoSizing = true;
                badge.fontSizeMax = Mathf.Max(badge.fontSize, 40f);
                badge.fontSizeMin = 32f;
                EditorUtility.SetDirty(badge);
                changed = true;
                report.AppendLine("• Lesson.unity: the sign badge auto-sizes (two-letter signs like لا).");
            }
            if (!changed) return;
            EditorUtility.SetDirty(screen);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void AddUnitLevels(LevelNodeView last, int have, int add, StringBuilder report)
        {
            var lastRect = (RectTransform)last.transform;
            var nodesRoot = lastRect.parent;
            var content = (RectTransform)nodesRoot.parent;
            float y0 = lastRect.anchoredPosition.y;
            float shift = add * NodeStep;
            int k0 = GlobalIndex(last);
            int unit = last.UnitNumber;

            var points = RoadPoints(content);
            var lastPoint = PointAt(points, lastRect.anchoredPosition);
            int pointIndex = lastPoint != null ? lastPoint.GetSiblingIndex() : -1;

            int moved = ShiftAbove(content, y0, shift);

            var prefab = PrefabUtility.GetCorrespondingObjectFromSource(last.gameObject);
            var newPositions = new List<Vector2>();
            for (int j = 1; j <= add; j++)
            {
                int k = k0 + j;
                var position = new Vector2(ZigzagAmplitude * Mathf.Sin(k * ZigzagFrequency), y0 + j * NodeStep);
                newPositions.Add(position);
                var go = prefab != null
                    ? (GameObject)PrefabUtility.InstantiatePrefab(prefab, nodesRoot)
                    : Object.Instantiate(last.gameObject, nodesRoot);
                go.name = $"Unit{unit}_Level{have + j}";
                var rect = (RectTransform)go.transform;
                rect.anchorMin = lastRect.anchorMin;
                rect.anchorMax = lastRect.anchorMax;
                rect.pivot = lastRect.pivot;
                rect.sizeDelta = lastRect.sizeDelta;
                rect.localScale = lastRect.localScale;
                rect.anchoredPosition = position;
                go.transform.SetSiblingIndex(last.transform.GetSiblingIndex() + j);
                go.GetComponent<LevelNodeView>().SetData(unit, have + j, LevelNodeState.Locked, 0);
                RecordOverrides(go);
            }

            if (pointIndex >= 0)
            {
                var template = points.GetChild(pointIndex).gameObject;
                for (int j = 0; j < newPositions.Count; j++)
                {
                    var point = Object.Instantiate(template, points);
                    ((RectTransform)point.transform).anchoredPosition = newPositions[j];
                    point.transform.SetSiblingIndex(pointIndex + 1 + j);
                }
                for (int i = 0; i < points.childCount; i++) points.GetChild(i).name = $"RoadPoint_{i:00}";
            }
            else report.AppendLine($"  (No road point at Unit {unit}'s last level; the road wasn't extended. Add RoadPoints by hand.)");

            int decorated = 0;
            var decorations = content.Find("Decorations");
            string[] types = { "Tree", "House", "Bush" };
            for (int j = 0; j < newPositions.Count && decorations != null; j++)
            {
                string type = types[j % types.Length];
                var source = decorations.Cast<Transform>().FirstOrDefault(t => t.name.StartsWith(type + "_"));
                if (source == null) continue;
                var sourcePrefab = PrefabUtility.GetCorrespondingObjectFromSource(source.gameObject);
                var deco = sourcePrefab != null
                    ? (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab, decorations)
                    : Object.Instantiate(source.gameObject, decorations);
                deco.name = $"{type}_U{unit}L{have + j + 1}";
                var r = (RectTransform)deco.transform;
                var s = (RectTransform)source;
                r.anchorMin = s.anchorMin;
                r.anchorMax = s.anchorMax;
                r.sizeDelta = s.sizeDelta;
                r.localScale = s.localScale;
                float side = newPositions[j].x >= 0 ? -1f : 1f;
                r.anchoredPosition = new Vector2(side * DecorationX, newPositions[j].y - 80f);
                RecordOverrides(deco);
                decorated++;
            }

            report.AppendLine($"• Roadmap.unity: added Unit {unit} Levels {have + 1}–{have + add}, moved {moved} object(s) above them up by " +
                              $"{shift:0} px, extended the road and added {decorated} decoration(s). Rearrange freely in the Scene view.");
        }

        private static int GlobalIndex(LevelNodeView node)
        {
            var all = Object.FindObjectsByType<LevelNodeView>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .OrderBy(n => n.UnitNumber).ThenBy(n => n.LevelNumber).ToList();
            return all.IndexOf(node);
        }

        private static void RecordOverrides(GameObject go)
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(go)) return;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                foreach (var c in t.GetComponents<Component>())
                    if (c != null) PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            }
        }
    }
}
