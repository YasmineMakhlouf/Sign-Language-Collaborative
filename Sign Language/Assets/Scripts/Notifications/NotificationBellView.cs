using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Notifications
{
    public class NotificationBellView : MonoBehaviour, IScreenShownHandler
    {
        [SerializeField] private Button button;
        [SerializeField] private GameObject badge;
        [SerializeField] private TMP_Text badgeLabel;

        private NotificationCenter center;

        private void Awake()
        {
            if (button == null) button = GetComponent<Button>();
            if (button != null) button.onClick.AddListener(Open);
            Show(0);
        }

        private async void Start()
        {
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;
            Attach();
            Gamification.AchievementCelebration.CheckSoon(1.2f);
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime) Attach();
            center?.QueueRefresh(immediate: true);
            if (!firstTime) Gamification.AchievementCelebration.CheckSoon();
        }

        private void Attach()
        {
            var next = NotificationCenter.EnsureStarted();
            if (next == center) return;
            if (center != null) center.UnreadChanged -= Show;
            center = next;
            if (center == null) return;
            center.UnreadChanged += Show;
            Show(center.Unread);
        }

        private void OnDestroy()
        {
            if (center != null) center.UnreadChanged -= Show;
        }

        private void Open()
        {
            if (SceneTransition.IsLoading) return;
            if (Application.CanStreamedLevelBeLoaded(SceneNames.Notifications)) SceneTransition.Push(SceneNames.Notifications);
            else Debug.LogWarning("[Notifications] Notifications.unity isn't in Build Settings (Idak Sawtak > Gamification).");
        }

        private void Show(int unread)
        {
            if (badge != null) badge.SetActive(unread > 0);
            if (badgeLabel != null) badgeLabel.text = unread > 9 ? "9+" : unread.ToString();
            var label = GetComponent<UI.AccessibleLabel>();
            if (label != null) label.Text = unread > 0 ? $"Notifications, {unread} unread" : "Notifications";
        }
    }
}
