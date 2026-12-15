#if UNITY_IOS
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace SawtakBeidak.EditorTools
{
    /// <summary>
    /// Links Security.framework into the Xcode project so the Keychain plugin
    /// (Assets/Plugins/iOS/SawtakSecureStorage.mm) always builds.
    /// </summary>
    public static class IOSKeychainBuildStep
    {
        [PostProcessBuild(100)]
        public static void OnPostProcessBuild(BuildTarget target, string buildPath)
        {
            if (target != BuildTarget.iOS) return;

            string projectPath = PBXProject.GetPBXProjectPath(buildPath);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);
            project.AddFrameworkToProject(project.GetUnityFrameworkTargetGuid(), "Security.framework", false);
            project.WriteToFile(projectPath);
        }
    }
}
#endif
