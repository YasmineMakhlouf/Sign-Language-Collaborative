using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    public static class PoseToHumanoidClip
    {
        private const string Folder = "Assets/Art/Lesson/Signs";
        private const float HoldSeconds = 0.5f;

        private static readonly Regex FingerMuscle =
            new Regex(@"^(Left|Right) (Thumb|Index|Middle|Ring|Little) (1 Stretched|2 Stretched|3 Stretched|Spread)$");

        [MenuItem("Idak Sawtak/Lessons/Save Sima Pose as Clip…", priority = 95)]
        private static void SaveSelectedPose()
        {
            const string title = "Save Sima Pose as Clip";
            var selected = Selection.activeGameObject;
            Animator animator = null;
            if (selected != null)
            {
                animator = selected.GetComponentInChildren<Animator>();
                if (animator == null) animator = selected.GetComponentInParent<Animator>();
            }
            if (animator == null || animator.avatar == null || !animator.isHuman)
            {
                EditorUtility.DisplayDialog(title,
                    "Select Sima in the Hierarchy first (your workspace: Assets/Scenes/Editing/SignEditing.unity).", "OK");
                return;
            }
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog(title, "Exit Play Mode first: save the pose you set up in Edit Mode.", "OK");
                return;
            }

            EnsureFolder(Folder);
            string path = EditorUtility.SaveFilePanelInProject(title, "Number_0", "anim",
                "Name the clip after the number it signs (e.g. Number_0).", Folder);
            if (string.IsNullOrEmpty(path)) return;

            var pose = new HumanPose();
            using (var handler = new HumanPoseHandler(animator.avatar, animator.transform))
                handler.GetHumanPose(ref pose);

            var clip = new AnimationClip { name = Path.GetFileNameWithoutExtension(path), frameRate = 30f };
            for (int i = 0; i < HumanTrait.MuscleCount; i++)
                SetHeld(clip, ClipMuscleName(HumanTrait.MuscleName[i]), pose.muscles[i]);
            SetHeld(clip, "RootT.x", pose.bodyPosition.x);
            SetHeld(clip, "RootT.y", pose.bodyPosition.y);
            SetHeld(clip, "RootT.z", pose.bodyPosition.z);
            SetHeld(clip, "RootQ.x", pose.bodyRotation.x);
            SetHeld(clip, "RootQ.y", pose.bodyRotation.y);
            SetHeld(clip, "RootQ.z", pose.bodyRotation.z);
            SetHeld(clip, "RootQ.w", pose.bodyRotation.w);

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            settings.loopBlendOrientation = true;
            settings.loopBlendPositionY = true;
            settings.loopBlendPositionXZ = true;
            settings.keepOriginalOrientation = true;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            if (File.Exists(path) && !EditorUtility.DisplayDialog(title, path + " already exists. Replace it?", "Replace", "Cancel"))
                return;
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(clip, path);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path);

            var saved = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            int curves = saved != null ? AnimationUtility.GetCurveBindings(saved).Length : 0;
            bool ok = saved != null && saved.isHumanMotion && curves >= HumanTrait.MuscleCount;
            string report = $"{path}\nHumanoid clip: {(saved != null && saved.isHumanMotion ? "yes" : "NO")}\n" +
                            $"Curves: {curves} (muscles: {HumanTrait.MuscleCount} + 7 root)\nLength: {(saved != null ? saved.length : 0f):0.00} s";
            Debug.Log("[Lessons] Saved pose clip. " + report.Replace("\n", " | "));
            if (saved != null)
            {
                Selection.activeObject = saved;
                EditorGUIUtility.PingObject(saved);
            }
            EditorUtility.DisplayDialog(title, (ok ? "Saved and checked.\n\n" : "Saved, but the check FAILED. Don't use this clip yet.\n\n") +
                report + "\n\nThe scene was not changed. Preview the clip at the bottom of the Inspector.", "OK");
        }

        private static string ClipMuscleName(string muscle)
        {
            var m = FingerMuscle.Match(muscle);
            if (!m.Success) return muscle;
            string part = m.Groups[3].Value == "Spread" ? "Spread" : m.Groups[3].Value;
            return $"{m.Groups[1].Value}Hand.{m.Groups[2].Value}.{part}";
        }

        private static void SetHeld(AnimationClip clip, string property, float value)
        {
            var curve = new AnimationCurve(new Keyframe(0f, value), new Keyframe(HoldSeconds, value));
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), property), curve);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
