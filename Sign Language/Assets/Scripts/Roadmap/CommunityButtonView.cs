using System.Collections;
using SawtakBeidak.Community;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Roadmap
{
    public class CommunityButtonView : MonoBehaviour, IScreenShownHandler
    {
        [SerializeField] private Button button;
        [SerializeField] private GameObject badge;
        [SerializeField] private TMP_Text badgeLabel;
        [SerializeField, Tooltip("On = this button opens Community itself. Off = badge only (bottom navigation).")]
        private bool opensCommunity;

        private CommunityLive subscribed;
        private Coroutine refreshRoutine;

        private void Awake()
        {
            if (button == null) button = GetComponent<Button>();
            if (opensCommunity && button != null) button.onClick.AddListener(() => SceneTransition.LoadScene(SceneNames.Community));
            if (badge != null) badge.SetActive(false);
        }

        private async void Start()
        {
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this != null) Refresh();
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime) Refresh();
        }

        private void OnDisable() => Unsubscribe();

        private void OnEnable()
        {
            if (subscribed == null && CommunityLive.Current != null) Subscribe(CommunityLive.Current);
        }

        private void Subscribe(CommunityLive live)
        {
            subscribed = live;
            live.MessageReceived += OnLiveChange;
            live.MessageUpdated += OnLiveChange;
            live.Resynced += Refresh;
        }

        private void Unsubscribe()
        {
            if (subscribed == null) return;
            subscribed.MessageReceived -= OnLiveChange;
            subscribed.MessageUpdated -= OnLiveChange;
            subscribed.Resynced -= Refresh;
            subscribed = null;
        }

        private void OnLiveChange(ChatMessageDto message)
        {
            if (!isActiveAndEnabled) return;
            if (refreshRoutine != null) StopCoroutine(refreshRoutine);
            refreshRoutine = StartCoroutine(RefreshSoon());
        }

        private IEnumerator RefreshSoon()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            refreshRoutine = null;
            Refresh();
        }

        private async void Refresh()
        {
            if (subscribed == null && CommunityLive.Current != null && isActiveAndEnabled) Subscribe(CommunityLive.Current);
            var repository = CommunityRepository.CreateDefault();
            if (repository == null || Supabase.SupabaseClient.Shared?.Auth.CurrentSession == null) return;

            var result = await repository.GetBadgesAsync();
            if (this == null || badge == null) return;
            int total = result.Success ? result.Value.unread_messages + result.Value.incoming_requests : 0;
            badge.SetActive(total > 0);
            if (badgeLabel != null) badgeLabel.text = total > 99 ? "99+" : total.ToString();
        }
    }
}
