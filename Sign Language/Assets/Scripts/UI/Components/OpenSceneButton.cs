using SawtakBeidak.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.UI
{
    [RequireComponent(typeof(Button))]
    public class OpenSceneButton : MonoBehaviour
    {
        [SerializeField] private string sceneName = SceneNames.Leaderboard;
        [SerializeField] private bool push = true;

        private void Awake() => GetComponent<Button>().onClick.AddListener(Open);

        private void Open()
        {
            if (SceneTransition.IsLoading) return;
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogWarning($"[Navigation] '{sceneName}' isn't in Build Settings (Idak Sawtak > Gamification).");
                return;
            }
            if (sceneName == SceneNames.Leaderboard) Notifications.LeaderboardNavigation.RequestedWeek = 0;
            if (push) SceneTransition.Push(sceneName);
            else SceneTransition.LoadScene(sceneName);
        }
    }
}
