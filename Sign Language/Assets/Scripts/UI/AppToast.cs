using System.Collections;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.UI
{
    public class AppToast : MonoBehaviour
    {
        public const string PrefabResource = "UI/AppToast";
        private static AppToast instance;

        [SerializeField] private CanvasGroup group;
        [SerializeField] private TMP_Text label;
        [SerializeField, Min(0f)] private float fadeInSeconds = 0.25f;
        [SerializeField, Min(0f)] private float holdSeconds = 3.5f;
        [SerializeField, Min(0f)] private float fadeOutSeconds = 0.35f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        public static void ShowAfterNavigation(string message)
        {
            var toast = Ensure();
            toast.StopAllCoroutines();
            toast.StartCoroutine(toast.Run(message));
        }

        private IEnumerator Run(string message)
        {
            yield return null;
            while (SceneTransition.IsLoading) yield return null;
            LocalizedText.Set(label, message);
            yield return UIMotion.Tween(fadeInSeconds, t => group.alpha = Ease.OutCubic(t));
            yield return new WaitForSecondsRealtime(holdSeconds);
            yield return UIMotion.Tween(fadeOutSeconds, t => group.alpha = 1f - t);
        }

        private static AppToast Ensure()
        {
            if (instance != null) return instance;
            var prefab = Resources.Load<AppToast>(PrefabResource);
            instance = prefab != null ? Instantiate(prefab) : BuildDefault().GetComponent<AppToast>();
            instance.name = "[AppToast]";
            DontDestroyOnLoad(instance.gameObject);
            if (instance.group != null)
            {
                instance.group.alpha = 0f;
                instance.group.blocksRaycasts = false;
                instance.group.interactable = false;
            }
            return instance;
        }

        public static GameObject BuildDefault()
        {
            var style = AppUiStyle.Load();

            var go = new GameObject("AppToast", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue - 2;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var toast = go.AddComponent<AppToast>();
            toast.group = go.AddComponent<CanvasGroup>();
            toast.group.alpha = 0f;
            toast.group.blocksRaycasts = false;
            toast.group.interactable = false;

            var safe = new GameObject("SafeArea", typeof(RectTransform)).GetComponent<RectTransform>();
            safe.SetParent(go.transform, false);
            safe.anchorMin = Vector2.zero;
            safe.anchorMax = Vector2.one;
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            safe.gameObject.AddComponent<SafeAreaFitter>();

            var pill = new GameObject("Toast", typeof(RectTransform)).GetComponent<RectTransform>();
            pill.SetParent(safe, false);
            pill.anchorMin = new Vector2(0.06f, 0f);
            pill.anchorMax = new Vector2(0.94f, 0f);
            pill.pivot = new Vector2(0.5f, 0f);
            pill.anchoredPosition = new Vector2(0f, 120f);
            pill.sizeDelta = new Vector2(0f, 120f);
            var bg = pill.gameObject.AddComponent<Image>();
            if (style != null) bg.sprite = style.roundedRect;
            bg.type = Image.Type.Sliced;
            bg.color = UITheme.Surface;
            bg.raycastTarget = false;

            var text = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            text.rectTransform.SetParent(pill, false);
            text.rectTransform.anchorMin = Vector2.zero;
            text.rectTransform.anchorMax = Vector2.one;
            text.rectTransform.offsetMin = new Vector2(36f, 0f);
            text.rectTransform.offsetMax = new Vector2(-36f, 0f);
            if (style != null && style.bodyFont != null) text.font = style.bodyFont;
            text.fontSize = 34f;
            text.color = UITheme.Success;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            toast.label = text;
            return go;
        }
    }
}
