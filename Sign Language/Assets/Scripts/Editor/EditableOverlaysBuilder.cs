using System.IO;
using SawtakBeidak.UI;
using UnityEditor;
using UnityEngine;

namespace SawtakBeidak.EditorTools
{
    public static class EditableOverlaysBuilder
    {
        private const string ToastPrefabPath = "Assets/Resources/" + AppToast.PrefabResource + ".prefab";

        [MenuItem("Idak Sawtak/UI/Create Toast Prefab (keeps your edits)", priority = 270)]
        public static void CreateToastPrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(ToastPrefabPath);
            if (existing != null)
            {
                Selection.activeObject = existing;
                EditorGUIUtility.PingObject(existing);
                EditorUtility.DisplayDialog("Toast Prefab",
                    ToastPrefabPath + " already exists, so nothing was changed.\n\nIt is selected now: double-click it to edit.", "OK");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ToastPrefabPath));
            var root = AppToast.BuildDefault();
            var group = root.GetComponent<CanvasGroup>();
            if (group != null) group.alpha = 1f;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, ToastPrefabPath);
            Object.DestroyImmediate(root);
            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
            EditorUtility.DisplayDialog("Toast Prefab",
                "Created " + ToastPrefabPath + ".\n\nDouble-click it to change the pill, colours, font, size and position. " +
                "Timing is on the AppToast component. The app uses this prefab from now on.", "OK");
        }
    }
}
