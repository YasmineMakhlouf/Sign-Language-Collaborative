using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using SawtakBeidak.Localization;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    public class PushAndroidBuildSetup : IPreprocessBuildWithReport, IPostGenerateGradleAndroidProject
    {
        private const string AndroidNs = "http://schemas.android.com/apk/res/android";
        private const string IconName = "ic_stat_sawt";
        private const string ColorName = "sawt_notification";
        private const string ColorValue = "#6C55A6";
        private const string DefaultChannel = "general";
        private const string MessagingActivity = "com.google.firebase.MessagingUnityPlayerActivity";
        private const string ForwardingService = "com.google.firebase.messaging.MessageForwardingService";
        private const string IconSource = "Assets/Scripts/Editor/Push/AndroidResources";
        private const string GoogleServicesPath = "Assets/google-services.json";
        private static readonly string[] Densities = { "mdpi", "hdpi", "xhdpi", "xxhdpi", "xxxhdpi" };

        public int callbackOrder => 950;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;
            foreach (string problem in ConfigurationProblems())
                Debug.LogWarning("[Push] " + problem);
        }

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            string manifestPath = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath)) throw new BuildFailedException("[Push] The generated unityLibrary manifest is missing.");

            var doc = new XmlDocument();
            doc.Load(manifestPath);
            var manifest = doc.DocumentElement;
            var application = manifest["application"];
            if (application == null) throw new BuildFailedException("[Push] The generated manifest has no <application> element.");

            EnsurePermission(doc, manifest, "android.permission.POST_NOTIFICATIONS");
            EnsureMetaData(doc, application, "com.google.firebase.messaging.default_notification_channel_id", "value", DefaultChannel);
            EnsureMetaData(doc, application, "com.google.firebase.messaging.default_notification_icon", "resource", "@drawable/" + IconName);
            EnsureMetaData(doc, application, "com.google.firebase.messaging.default_notification_color", "resource", "@color/" + ColorName);

            string messagingActivitySource = Path.Combine(Application.dataPath, "Plugins", "Android", "MessagingUnityPlayerActivity.java");
            var launcher = FindLauncherActivity(doc);
            if (launcher != null && File.Exists(messagingActivitySource))
                launcher.SetAttribute("name", AndroidNs, MessagingActivity);
            else if (launcher != null)
                Debug.LogWarning("[Push] Firebase's MessagingUnityPlayerActivity wasn't generated; taps on notifications may lose their destination while the app is in the background.");
            if (launcher != null && string.IsNullOrEmpty(launcher.GetAttribute("exported", AndroidNs)))
                launcher.SetAttribute("exported", AndroidNs, "true");
            if (launcher != null && PlayerSettings.Android.applicationEntry.HasFlag(AndroidApplicationEntry.GameActivity))
                EnsureActivityMetaData(doc, launcher, "android.app.lib_name", "game");
            RemoveAppService(application, ForwardingService);
            doc.Save(manifestPath);

            CopyIcons(Path.Combine(unityLibraryPath, "src", "main", "res"));
            WriteColor(Path.Combine(unityLibraryPath, "src", "main", "res", "values", "sawt_push.xml"));
            SetAppLabel(Path.Combine(unityLibraryPath, "..", "launcher", "src", "main", "res"));
            Debug.Log("[Push] Android notification setup applied (permission, channel defaults, icon, app name).");
        }

        [MenuItem("Idak Sawtak/Push/Check Android Push Setup", priority = 261)]
        public static void CheckSetup()
        {
            var problems = ConfigurationProblems().ToList();
            string message = problems.Count == 0
                ? "Firebase Messaging is installed and google-services.json matches the Android package name."
                : "Push notifications aren't ready yet:\n\n• " + string.Join("\n• ", problems);
            Debug.Log("[Push] " + message.Replace("\n", " "));
            EditorUtility.DisplayDialog("Push notifications", message, "OK");
        }

        private static IEnumerable<string> ConfigurationProblems()
        {
            var packages = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();
            if (!packages.Any(p => p.name == "com.google.firebase.messaging"))
                yield return "The Firebase Messaging package isn't installed (Packages/com.google.firebase.messaging-14.2.0.tgz).";

            const string mainTemplate = "Assets/Plugins/Android/mainTemplate.gradle";
            if (!File.Exists(mainTemplate) || File.ReadAllText(mainTemplate).IndexOf("com.google.firebase:firebase-messaging", StringComparison.Ordinal) < 0)
                yield return "Firebase's Android libraries aren't resolved yet. Enable Player Settings > Android > Publishing Settings > Custom Main Gradle Template and Custom Gradle Properties Template, then run Assets > External Dependency Manager > Android Resolver > Force Resolve.";

            string packageName = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            if (!File.Exists(GoogleServicesPath))
            {
                yield return $"Assets/google-services.json is missing. Download it from the Firebase console for the Android app '{packageName}'.";
                yield break;
            }

            string json = File.ReadAllText(GoogleServicesPath, Encoding.UTF8);
            if (json.IndexOf("\"package_name\": \"" + packageName + "\"", StringComparison.Ordinal) < 0 &&
                json.IndexOf("\"package_name\":\"" + packageName + "\"", StringComparison.Ordinal) < 0)
                yield return $"google-services.json has no Android app with the package name '{packageName}'.";

            if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel23)
                yield return "Firebase Messaging needs Android 6.0 (API 23) or newer as the minimum API level.";
        }

        private static void EnsurePermission(XmlDocument doc, XmlElement manifest, string permission)
        {
            foreach (XmlElement existing in manifest.GetElementsByTagName("uses-permission"))
                if (existing.GetAttribute("name", AndroidNs) == permission) return;
            var element = doc.CreateElement("uses-permission");
            element.SetAttribute("name", AndroidNs, permission);
            manifest.InsertBefore(element, manifest["application"]);
        }

        private static void EnsureMetaData(XmlDocument doc, XmlElement application, string name, string attribute, string value)
        {
            XmlElement target = null;
            foreach (XmlElement existing in application.GetElementsByTagName("meta-data"))
                if (existing.ParentNode == application && existing.GetAttribute("name", AndroidNs) == name) target = existing;
            if (target == null)
            {
                target = doc.CreateElement("meta-data");
                target.SetAttribute("name", AndroidNs, name);
                application.AppendChild(target);
            }
            target.SetAttribute(attribute, AndroidNs, value);
        }

        private static void EnsureActivityMetaData(XmlDocument doc, XmlElement activity, string name, string value)
        {
            foreach (XmlElement existing in activity.GetElementsByTagName("meta-data"))
                if (existing.GetAttribute("name", AndroidNs) == name) return;
            var element = doc.CreateElement("meta-data");
            element.SetAttribute("name", AndroidNs, name);
            element.SetAttribute("value", AndroidNs, value);
            activity.AppendChild(element);
        }

        private static void RemoveAppService(XmlElement application, string name)
        {
            var copies = new List<XmlElement>();
            foreach (XmlElement existing in application.GetElementsByTagName("service"))
                if (existing.ParentNode == application && existing.GetAttribute("name", AndroidNs) == name) copies.Add(existing);
            foreach (var copy in copies) application.RemoveChild(copy);
            if (copies.Count > 0)
                Debug.Log("[Push] Removed the app's own " + name + " declaration; Firebase's firebase-messaging-cpp library declares it.");
        }

        private static XmlElement FindLauncherActivity(XmlDocument doc)
        {
            foreach (XmlElement activity in doc.GetElementsByTagName("activity"))
                foreach (XmlElement action in activity.GetElementsByTagName("action"))
                    if (action.GetAttribute("name", AndroidNs) == "android.intent.action.MAIN")
                        return activity;
            return null;
        }

        private static void CopyIcons(string resPath)
        {
            foreach (string density in Densities)
            {
                string source = Path.Combine(IconSource, "drawable-" + density, IconName + ".png");
                if (!File.Exists(source)) throw new BuildFailedException("[Push] Missing notification icon " + source);
                string folder = Path.Combine(resPath, "drawable-" + density);
                Directory.CreateDirectory(folder);
                File.Copy(source, Path.Combine(folder, IconName + ".png"), true);
            }
        }

        private static void WriteColor(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<resources>\n    <color name=\"" + ColorName + "\">" + ColorValue + "</color>\n</resources>\n",
                new UTF8Encoding(false));
        }

        private static void SetAppLabel(string launcherResPath)
        {
            if (!Directory.Exists(launcherResPath)) return;
            foreach (string strings in Directory.GetFiles(launcherResPath, "strings.xml", SearchOption.AllDirectories))
            {
                string folder = Path.GetFileName(Path.GetDirectoryName(strings));
                SetAppName(strings, folder == "values-ar" || folder.StartsWith("values-ar-") ? Loc.ArabicAppName : Loc.EnglishAppName);
            }
            string arabic = Path.Combine(launcherResPath, "values-ar", "strings.xml");
            if (!File.Exists(arabic))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(arabic));
                File.WriteAllText(arabic,
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<resources>\n    <string name=\"app_name\">" + Loc.ArabicAppName + "</string>\n</resources>\n",
                    new UTF8Encoding(false));
            }
        }

        private static void SetAppName(string stringsPath, string name)
        {
            var doc = new XmlDocument();
            doc.Load(stringsPath);
            bool changed = false;
            foreach (XmlElement item in doc.GetElementsByTagName("string"))
                if (item.GetAttribute("name") == "app_name" && item.InnerText != name)
                {
                    item.InnerText = name;
                    changed = true;
                }
            if (!changed) return;
            using (var writer = new XmlTextWriter(stringsPath, new UTF8Encoding(false)) { Formatting = Formatting.Indented })
                doc.Save(writer);
        }
    }
}
