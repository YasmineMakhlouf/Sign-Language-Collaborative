using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SawtakBeidak.Learning;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Roadmap;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SawtakBeidak.EditorTools
{
    public static class HealthBuilder
    {
        private const string Title = "Health";
        private const string LibraryPath = "Assets/Art/Lesson/SignAnimationLibrary.asset";
        private const string SignsFolder = "Assets/Art/Lesson/Signs";
        private const string RoadmapScenePath = "Assets/Scenes/Roadmap.unity";
        private const string LessonScenePath = "Assets/Scenes/Lesson.unity";
        private const string QuizScenePath = "Assets/Scenes/Quiz.unity";
        private const string VerifiedNote = "Created by the project owner for the Health unit (connected 2026-11-16)";
        private const int HealthUnit = 3;
        private const float MinWordFontSize = 18f;

        [MenuItem("Idak Sawtak/Health/Apply Health Unit (keeps your edits)", priority = 220)]
        public static void ApplyMenu()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorUtility.DisplayDialog(Title, "Exit Play mode first.", "OK"); return; }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            string returnTo = SceneManager.GetActiveScene().path;
            var report = new StringBuilder();
            try
            {
                PatchLibrary(report);
                LettersBuilder.PatchRoadmap(report);
                PatchRoadmapCard(report);
                foreach (var scene in SimaScenes) CheckSimaStage(scene, report);
                PatchWordFit(LessonScenePath, report);
                PatchWordFit(QuizScenePath, report);
                AssetDatabase.SaveAssets();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                report.AppendLine("\nFAILED: " + e.Message);
            }
            if (!string.IsNullOrEmpty(returnTo) && File.Exists(returnTo) && SceneManager.GetActiveScene().path != returnTo)
                EditorSceneManager.OpenScene(returnTo, OpenSceneMode.Single);
            Debug.Log("[Health] " + report);
            EditorUtility.DisplayDialog(Title, report.ToString(), "OK");
        }

        [MenuItem("Idak Sawtak/Health/Check Health Animations", priority = 221)]
        public static void CheckMenu()
        {
            var report = new StringBuilder();
            CheckLibrary(report);
            if (!EditorApplication.isPlayingOrWillChangePlaymode && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                string returnTo = SceneManager.GetActiveScene().path;
                foreach (var scene in SimaScenes) CheckSimaStage(scene, report, repair: false);
                if (!string.IsNullOrEmpty(returnTo) && File.Exists(returnTo) && SceneManager.GetActiveScene().path != returnTo)
                    EditorSceneManager.OpenScene(returnTo, OpenSceneMode.Single);
            }
            Debug.Log("[Health] " + report);
            EditorUtility.DisplayDialog(Title, report.ToString(), "OK");
        }

        private static void PatchLibrary(StringBuilder report)
        {
            var library = AssetDatabase.LoadAssetAtPath<SignAnimationLibrary>(LibraryPath);
            if (library == null) { report.AppendLine("• Sign Animation Library not found at " + LibraryPath + "."); return; }
            int added = 0;
            var missing = new List<string>();
            var notHumanoid = new List<string>();
            foreach (var sign in HealthCatalog.All)
            {
                if (library.entries.Any(e => e != null && e.key == sign.Id)) continue;
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{SignsFolder}/{HealthCatalog.ClipName(sign.Id)}.anim");
                if (clip == null) { missing.Add(sign.Id); continue; }
                if (!clip.isHumanMotion) { notHumanoid.Add(sign.Id); continue; }
                library.entries.Add(new SignAnimationLibrary.Entry
                {
                    key = sign.Id, number = -1, clip = clip, verified = true, verifiedAgainst = VerifiedNote, holdLastFrame = true,
                });
                added++;
            }
            if (added > 0) EditorUtility.SetDirty(library);
            report.AppendLine(added > 0 ? $"• Animation library: added {added} Health clip(s)." : "• Animation library: Health signs already there.");
            if (missing.Count > 0)
                report.AppendLine("  MISSING clips (Sima won't demonstrate these): " + string.Join(", ", missing.Select(m => HealthCatalog.ClipName(m) + ".anim")));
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
            foreach (var sign in HealthCatalog.All)
            {
                var entries = library.entries.Where(e => e != null && e.key == sign.Id).ToList();
                if (entries.Count == 0) { problems.Add($"{sign.Id}: no entry"); continue; }
                if (entries.Count > 1) problems.Add($"{sign.Id}: {entries.Count} entries (the first verified one is used)");
                var entry = library.GetVerified(sign.Id);
                if (entry == null) { problems.Add($"{sign.Id}: not verified or not humanoid"); continue; }
                if (entry.clip.name != HealthCatalog.ClipName(sign.Id)) problems.Add($"{sign.Id}: uses clip '{entry.clip.name}'");
                string path = AssetDatabase.GetAssetPath(entry.clip);
                string text = File.Exists(path) ? File.ReadAllText(path) : "";
                int nameLine = text.IndexOf("m_Name:", StringComparison.Ordinal);
                if (nameLine >= 0) { int end = text.IndexOf('\n', nameLine); if (end > nameLine) text = text.Remove(nameLine, end - nameLine); }
                string hash = Convert.ToBase64String(System.Security.Cryptography.MD5.Create().ComputeHash(Encoding.UTF8.GetBytes(text)));
                if (!byContent.TryGetValue(hash, out var list)) byContent[hash] = list = new List<string>();
                list.Add(sign.Id);
                ok++;
            }
            foreach (var same in byContent.Values.Where(v => v.Count > 1))
                problems.Add("identical clips: " + string.Join(" = ", same));
            report.AppendLine($"• Health signs with a verified clip: {ok} / {HealthCatalog.All.Count}.");
            foreach (var p in problems) report.AppendLine("  " + p);
        }

        private static readonly string[] SimaScenes = { LessonScenePath, QuizScenePath, "Assets/Scenes/Games.unity" };

        private static void CheckSimaStage(string scenePath, StringBuilder report, bool repair = true)
        {
            string name = Path.GetFileName(scenePath);
            if (!File.Exists(scenePath)) { report.AppendLine($"• {name} not found."); return; }
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var controllers = Object.FindObjectsByType<SignCharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (controllers.Length != 1)
            {
                report.AppendLine($"• {name}: {controllers.Length} Sima controllers (expected 1) - not changed.");
                return;
            }
            var data = new SerializedObject(controllers[0]);
            var problems = new List<string>();
            bool changed = false;
            var library = AssetDatabase.LoadAssetAtPath<SignAnimationLibrary>(LibraryPath);
            var signs = data.FindProperty("signs");
            if (signs.objectReferenceValue != library)
            {
                if (repair && library != null) { signs.objectReferenceValue = library; changed = true; report.AppendLine($"• {name}: Sima now uses the Sign Animation Library."); }
                else problems.Add("Sign Animation Library not assigned");
            }
            var sima = data.FindProperty("sceneCharacter").objectReferenceValue as GameObject;
            var cam = data.FindProperty("sceneCamera").objectReferenceValue as Camera;
            var texture = data.FindProperty("sceneTexture").objectReferenceValue as RenderTexture;
            int layer = data.FindProperty("characterLayer").intValue;
            if (sima == null) problems.Add("no Sima assigned (Scene Character)");
            else
            {
                if (!sima.activeInHierarchy) problems.Add("Sima is inactive");
                if (sima.layer != layer) problems.Add($"Sima is on layer {sima.layer}, not {layer}");
                var animator = sima.GetComponentInChildren<Animator>(true);
                if (animator == null || animator.avatar == null || !animator.avatar.isHuman) problems.Add("Sima has no humanoid Animator");
                else if (animator.runtimeAnimatorController != null) problems.Add("Sima's Animator has a controller (signs are played by the library; remove it)");
                if (sima.GetComponentsInChildren<Renderer>(true).Length == 0) problems.Add("Sima has no renderers");
            }
            if (cam == null) problems.Add("no character camera assigned");
            else
            {
                if ((cam.cullingMask & (1 << layer)) == 0)
                {
                    if (repair) { cam.cullingMask |= 1 << layer; EditorUtility.SetDirty(cam); changed = true; report.AppendLine($"• {name}: the character camera draws the Character layer again."); }
                    else problems.Add("the character camera doesn't draw the Character layer");
                }
                if (texture == null) problems.Add("no RenderTexture assigned");
                else if (cam.targetTexture != null && cam.targetTexture != texture) problems.Add("the camera draws into another RenderTexture");
            }
            if (changed)
            {
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(controllers[0]);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            report.AppendLine(problems.Count == 0 ? $"• {name}: Sima's stage is complete (Sima, camera, RenderTexture, library, Character layer)."
                                                  : $"• {name}: Sima PROBLEMS: " + string.Join("; ", problems));
        }

        private static void PatchRoadmapCard(StringBuilder report)
        {
            if (!File.Exists(RoadmapScenePath)) return;
            var scene = EditorSceneManager.OpenScene(RoadmapScenePath, OpenSceneMode.Single);
            var card = Object.FindObjectsByType<UnitCardView>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(c => c.UnitNumber == HealthUnit);
            if (card == null) { report.AppendLine("• Roadmap.unity: no Unit 3 card found."); return; }
            var data = new SerializedObject(card);
            var icon = RoadmapSpriteFactory.HealthCross;
            if (data.FindProperty("subtitle").stringValue == "Health" && data.FindProperty("iconSprite").objectReferenceValue == icon
                && string.IsNullOrEmpty(data.FindProperty("iconText").stringValue))
            {
                report.AppendLine("• Roadmap.unity: Unit 3 card already shows \"Health\".");
                return;
            }
            card.SetData(HealthUnit, "Unit 3", "Health", false, icon, null);
            PrefabUtility.RecordPrefabInstancePropertyModifications(card);
            EditorUtility.SetDirty(card);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            report.AppendLine("• Roadmap.unity: Unit 3 card shows \"Health\" (medical-cross icon).");
        }

        private static void PatchWordFit(string scenePath, StringBuilder report)
        {
            if (!File.Exists(scenePath)) { report.AppendLine($"• {Path.GetFileName(scenePath)} not found."); return; }
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var labels = new List<TMP_Text>();
            var lesson = Object.FindFirstObjectByType<Learning.Lessons.LessonScreen>(FindObjectsInactive.Include);
            if (lesson != null) AddLabel(labels, new SerializedObject(lesson).FindProperty("numberLabel"));
            var quiz = Object.FindFirstObjectByType<Learning.Quiz.QuizScreen>(FindObjectsInactive.Include);
            if (quiz != null)
            {
                var data = new SerializedObject(quiz);
                AddLabel(labels, data.FindProperty("targetNumberLabel"));
                var buttons = data.FindProperty("numberLabels");
                if (buttons != null) for (int i = 0; i < buttons.arraySize; i++) AddLabel(labels, buttons.GetArrayElementAtIndex(i));
            }
            if (labels.Count == 0) { report.AppendLine($"• {Path.GetFileName(scenePath)}: no sign labels found (build the screen first)."); return; }
            int changed = 0;
            foreach (var label in labels)
            {
                bool needs = !label.enableAutoSizing || label.fontSizeMin > MinWordFontSize || label.textWrappingMode != TextWrappingModes.NoWrap;
                if (!needs) continue;
                float max = label.enableAutoSizing ? label.fontSizeMax : label.fontSize;
                label.enableAutoSizing = true;
                label.fontSizeMax = max;
                label.fontSizeMin = Mathf.Min(MinWordFontSize, max);
                label.textWrappingMode = TextWrappingModes.NoWrap;
                EditorUtility.SetDirty(label);
                PrefabUtility.RecordPrefabInstancePropertyModifications(label);
                changed++;
            }
            if (changed == 0) { report.AppendLine($"• {Path.GetFileName(scenePath)}: sign labels already fit Health words."); return; }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            report.AppendLine($"• {Path.GetFileName(scenePath)}: {changed} sign label(s) shrink to fit words like \"Oxygen\".");
        }

        private static void AddLabel(List<TMP_Text> labels, SerializedProperty property)
        {
            if (property?.objectReferenceValue is TMP_Text label && !labels.Contains(label)) labels.Add(label);
        }
    }
}
