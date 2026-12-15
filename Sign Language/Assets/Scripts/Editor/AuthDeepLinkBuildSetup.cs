using System;
using System.IO;
using System.Linq;
using System.Xml;
using SawtakBeidak.Supabase;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    public class AuthDeepLinkBuildSetup : IPreprocessBuildWithReport, IPostGenerateGradleAndroidProject
    {
        private const string AndroidNs = "http://schemas.android.com/apk/res/android";

        public int callbackOrder => 900;

        private static (string scheme, string host) RedirectParts()
        {
            var settings = AssetDatabase.LoadAssetAtPath<SupabaseSettings>(SupabaseSettings.AssetPath);
            string url = settings != null ? settings.AuthRedirectUrl : SupabaseSettings.DefaultAuthRedirectUrl;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme == "http" || uri.Scheme == "https")
                throw new BuildFailedException($"[DeepLinks] AuthRedirectUrl '{url}' must be a custom app link such as sawtakbeidak://auth-callback.");
            return (uri.Scheme, uri.Host);
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform == BuildTarget.iOS) ApplyIosScheme();
        }

        [MenuItem("Idak Sawtak/Supabase/Apply Deep Link Settings (iOS scheme)", priority = 75)]
        public static void ApplyIosScheme()
        {
            var (scheme, host) = RedirectParts();
            var schemes = PlayerSettings.iOS.iOSUrlSchemes ?? Array.Empty<string>();
            if (!schemes.Contains(scheme, StringComparer.OrdinalIgnoreCase))
            {
                PlayerSettings.iOS.iOSUrlSchemes = schemes.Concat(new[] { scheme }).ToArray();
                AssetDatabase.SaveAssets();
            }
            Debug.Log($"[DeepLinks] iOS URL scheme '{scheme}' is registered. Confirmation links return to {scheme}://{host}. " +
                      "Android's intent filter is added automatically when the Android project is generated.");
        }

        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            var (scheme, host) = RedirectParts();
            var candidates = new[]
            {
                Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml"),
                Path.Combine(unityLibraryPath, "..", "launcher", "src", "main", "AndroidManifest.xml"),
            };

            foreach (string manifestPath in candidates)
            {
                if (!File.Exists(manifestPath)) continue;
                var doc = new XmlDocument();
                doc.Load(manifestPath);
                var activity = FindLauncherActivity(doc);
                if (activity == null) continue;

                if (!HasFilter(activity, scheme, host))
                {
                    activity.AppendChild(CreateFilter(doc, scheme, host));
                    doc.Save(manifestPath);
                }
                Debug.Log($"[DeepLinks] Android intent filter for {scheme}://{host} added to {activity.GetAttribute("name", AndroidNs)}.");
                return;
            }
            throw new BuildFailedException("[DeepLinks] Couldn't find the launcher activity in the generated Android manifest, " +
                                           "so email confirmation links wouldn't open the app.");
        }

        private static XmlElement FindLauncherActivity(XmlDocument doc)
        {
            foreach (XmlElement activity in doc.GetElementsByTagName("activity"))
                foreach (XmlElement action in activity.GetElementsByTagName("action"))
                    if (action.GetAttribute("name", AndroidNs) == "android.intent.action.MAIN")
                        return activity;
            return null;
        }

        private static bool HasFilter(XmlElement activity, string scheme, string host)
        {
            foreach (XmlElement data in activity.GetElementsByTagName("data"))
                if (data.GetAttribute("scheme", AndroidNs) == scheme && data.GetAttribute("host", AndroidNs) == host)
                    return true;
            return false;
        }

        private static XmlElement CreateFilter(XmlDocument doc, string scheme, string host)
        {
            var filter = doc.CreateElement("intent-filter");
            filter.AppendChild(Element(doc, "action", ("name", "android.intent.action.VIEW")));
            filter.AppendChild(Element(doc, "category", ("name", "android.intent.category.DEFAULT")));
            filter.AppendChild(Element(doc, "category", ("name", "android.intent.category.BROWSABLE")));
            filter.AppendChild(Element(doc, "data", ("scheme", scheme), ("host", host)));
            return filter;
        }

        private static XmlElement Element(XmlDocument doc, string name, params (string key, string value)[] attributes)
        {
            var element = doc.CreateElement(name);
            foreach (var (key, value) in attributes)
            {
                var attribute = doc.CreateAttribute("android", key, AndroidNs);
                attribute.Value = value;
                element.Attributes.Append(attribute);
            }
            return element;
        }
    }
}
