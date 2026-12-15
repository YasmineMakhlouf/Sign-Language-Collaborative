using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SawtakBeidak.UI
{
    public static class TextScaler
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AppPreferences.Changed -= ApplyToAllScenes;
            AppPreferences.Changed += ApplyToAllScenes;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyToScene(scene);

        public static void ApplyToAllScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded) ApplyToScene(scene);
            }
        }

        private static void ApplyToScene(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects()) Apply(root);
        }

        public static void Apply(GameObject root)
        {
            if (root == null) return;
            float scale = AppPreferences.TextScale;
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                var marker = text.GetComponent<ScaledText>();
                if (marker == null)
                {
                    if (Mathf.Approximately(scale, 1f)) continue;
                    marker = text.gameObject.AddComponent<ScaledText>();
                    marker.Remember(text);
                }
                marker.Apply(text, scale);
            }
        }
    }
}
