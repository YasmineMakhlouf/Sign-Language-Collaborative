using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SawtakBeidak.Localization;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.iOS.Xcode;
using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    [InitializeOnLoad]
    public static class BrandingBuildSetup
    {
        public const string EnglishCameraUsage = "Idak Sawtak uses the camera so you can practice signs.";
        public const string ArabicCameraUsage = "يستخدم تطبيق إيدك صوتك الكاميرا لتتدرّب على الإشارات.";

        private static readonly Regex LegacyName =
            new Regex(@"Sawtak|Beidak|Sawt\s+Al-Aydeen|\bIshara\b|صوت الإيدين|صوتك بإيدك|^\s*Sign\s+Language\s*$", RegexOptions.IgnoreCase);

        static BrandingBuildSetup() => EditorApplication.delayCall += () => Apply(false);

        [MenuItem("Idak Sawtak/Branding/Apply App Name to Player Settings", priority = 262)]
        public static void ApplyFromMenu() => Apply(true);

        private static void Apply(bool fromMenu)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool changed = false;
            string product = PlayerSettings.productName;
            if (product != Loc.EnglishAppName && (fromMenu || LegacyName.IsMatch(product ?? "")))
            {
                string android = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
                string ios = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS);
                PlayerSettings.productName = Loc.EnglishAppName;
                if (!string.IsNullOrEmpty(android)) PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, android);
                if (!string.IsNullOrEmpty(ios)) PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, ios);
                Debug.Log($"[Branding] Product Name \"{product}\" → \"{Loc.EnglishAppName}\" (Android id {android}, iOS id {ios} kept).");
                changed = true;
            }
            string camera = PlayerSettings.iOS.cameraUsageDescription;
            if (camera != EnglishCameraUsage && (fromMenu || string.IsNullOrEmpty(camera) || LegacyName.IsMatch(camera)))
            {
                PlayerSettings.iOS.cameraUsageDescription = EnglishCameraUsage;
                changed = true;
            }
            if (changed) AssetDatabase.SaveAssets();
            if (fromMenu)
                EditorUtility.DisplayDialog(Loc.EnglishAppName,
                    $"Product Name: {PlayerSettings.productName}\n\nInstalled app name: \"{Loc.EnglishAppName}\" on English phones and " +
                    $"\"{Loc.ArabicAppName}\" on Arabic phones (added to the Android and iOS builds automatically).", "OK");
        }
    }

    public sealed class IosAppNameBuildStep : IPostprocessBuildWithReport
    {
        public int callbackOrder => 100;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.iOS) return;
            string root = report.summary.outputPath;
            string projectPath = PBXProject.GetPBXProjectPath(root);
            if (!File.Exists(projectPath)) return;

            var project = new PBXProject();
            project.ReadFromFile(projectPath);
            string target = project.GetUnityMainTargetGuid();
            AddStrings(root, project, target, "en", Loc.EnglishAppName, BrandingBuildSetup.EnglishCameraUsage);
            AddStrings(root, project, target, "ar", Loc.ArabicAppName, BrandingBuildSetup.ArabicCameraUsage);
            project.WriteToFile(projectPath);

            string plistPath = Path.Combine(root, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString("CFBundleDisplayName", Loc.EnglishAppName);
            var languages = plist.root.CreateArray("CFBundleLocalizations");
            languages.AddString("en");
            languages.AddString("ar");
            plist.WriteToFile(plistPath);
        }

        private static void AddStrings(string root, PBXProject project, string target, string language, string name, string camera)
        {
            string folder = language + ".lproj";
            string full = Path.Combine(root, folder);
            Directory.CreateDirectory(full);
            File.WriteAllText(Path.Combine(full, "InfoPlist.strings"),
                $"\"CFBundleDisplayName\" = \"{name}\";\n\"CFBundleName\" = \"{name}\";\n\"NSCameraUsageDescription\" = \"{camera}\";\n",
                new UTF8Encoding(false));
            string guid = project.FindFileGuidByProjectPath(folder);
            if (guid == null) guid = project.AddFolderReference(full, folder);
            project.AddFileToBuild(target, guid);
        }
    }
}
