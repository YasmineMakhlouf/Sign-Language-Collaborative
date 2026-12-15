using System.Collections;
using SawtakBeidak.Core;
using UnityEngine;

namespace SawtakBeidak.Roadmap
{
    public class BottomNavigationView : MonoBehaviour, IScreenShownHandler
    {
        public const float IndicatorDuration = 0.22f;

        [SerializeField] private NavButtonView[] buttons;
        [SerializeField, Tooltip("Index of the button for the current screen (0 = Learn, 1 = Games, 2 = Community, 3 = Progress, 4 = Profile).")]
        private int selectedIndex;

        private static int moveFrom = -1;
        private static int moveTo = -1;
        private static float moveStart;

        private Coroutine indicatorRoutine;
        private RectTransform movingIndicator;
        private Vector3 indicatorHome;

        public int SelectedIndex => selectedIndex;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => moveFrom = moveTo = -1;

        public static void BeginIndicatorMove(int from, int to)
        {
            moveFrom = from;
            moveTo = to;
            moveStart = Time.unscaledTime;
        }

        private void Awake()
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null) continue;
                buttons[i].SetSelected(i == selectedIndex);
                buttons[i].Clicked += OnButtonClicked;
            }
        }

        private void OnDisable() => StopIndicator();

        public void PreviewSelection(int index) => ShowSelection(index);

        public void OnScreenShown(bool firstTime) => ShowSelection(selectedIndex);

        private void OnButtonClicked(NavButtonView button)
        {
            if (SceneTransition.IsLoading) return;
            int index = System.Array.IndexOf(buttons, button);
            if (index == selectedIndex) return;

            string scene = SceneFor(button.Label);
            if (scene == SceneNames.Profile && Application.CanStreamedLevelBeLoaded(scene))
                ProfileNavigation.OpenOwnProfile();
            else if (scene != null && Application.CanStreamedLevelBeLoaded(scene))
                SceneTransition.LoadScene(scene);
            else if (scene != null)
                Debug.LogWarning($"[Navigation] Scene '{scene}' isn't in Build Settings.");
            else
                Debug.Log($"[Navigation] '{button.Label}' screen isn't implemented yet.");
        }

        private void ShowSelection(int index)
        {
            StopIndicator();
            for (int i = 0; i < buttons.Length; i++)
                if (buttons[i] != null) buttons[i].SetSelected(i == index);

            bool moving = index == moveTo && moveFrom >= 0 && moveFrom != index && moveFrom < buttons.Length
                          && index >= 0 && index < buttons.Length
                          && Time.unscaledTime - moveStart < IndicatorDuration;
            if (!moving || !isActiveAndEnabled || buttons[index] == null || buttons[moveFrom] == null) return;

            var indicator = buttons[index].Indicator;
            if (indicator == null) return;
            indicatorRoutine = StartCoroutine(SlideIndicator(indicator, buttons[index].transform, buttons[moveFrom].transform));
        }

        private IEnumerator SlideIndicator(RectTransform indicator, Transform to, Transform from)
        {
            movingIndicator = indicator;
            indicatorHome = indicator.localPosition;
            while (true)
            {
                float t = (Time.unscaledTime - moveStart) / IndicatorDuration;
                if (t >= 1f) break;
                Vector3 offset = indicator.parent.InverseTransformVector(from.position - to.position);
                offset.z = 0f;
                indicator.localPosition = indicatorHome + offset * (1f - Ease.OutCubic(t));
                yield return null;
            }
            indicatorRoutine = null;
            StopIndicator();
        }

        private void StopIndicator()
        {
            if (indicatorRoutine != null) StopCoroutine(indicatorRoutine);
            indicatorRoutine = null;
            if (movingIndicator != null) movingIndicator.localPosition = indicatorHome;
            movingIndicator = null;
        }

        private static string SceneFor(string label)
        {
            switch (label)
            {
                case "Learn": return SceneNames.Roadmap;
                case "Games": return SceneNames.Games;
                case "Community": return SceneNames.Community;
                case "Progress": return SceneNames.Progress;
                case "Profile": return SceneNames.Profile;
                default: return null;
            }
        }
    }
}
