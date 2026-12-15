using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SawtakBeidak.Notifications
{
    public class NotificationsScreenController : MonoBehaviour, IScreenShownHandler
    {
        private const int PageSize = 30;

        [Header("Header")]
        [SerializeField] private Button backButton;
        [SerializeField] private Button markAllButton;
        [SerializeField] private Button preferencesButton;

        [Header("List")]
        [SerializeField] private RectTransform listRoot;
        [SerializeField] private NotificationRowView rowPrefab;
        [SerializeField] private Button loadMoreButton;
        [SerializeField] private GameObject loadingState;
        [SerializeField] private GameObject emptyState;
        [SerializeField] private GameObject errorState;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private Button retryButton;
        [SerializeField] private ToastView toast;

        private readonly List<NotificationRowView> rows = new List<NotificationRowView>();
        private readonly HashSet<string> shownIds = new HashSet<string>(StringComparer.Ordinal);
        private NotificationRepository repository;
        private NotificationCenter center;
        private int version;
        private bool loadingMore;
        private bool markingAll;
        private bool reloadQueued;
        private int unread;

        private void Awake()
        {
            backButton.onClick.AddListener(GoBack);
            markAllButton.onClick.AddListener(() => _ = MarkAllAsync());
            loadMoreButton.onClick.AddListener(() => _ = LoadMoreAsync());
            retryButton.onClick.AddListener(() => _ = ReloadAsync());
            if (preferencesButton != null) preferencesButton.onClick.AddListener(NotificationSettingsScreenController.Open);
        }

        private async void Start()
        {
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;
            repository = NotificationRepository.CreateDefault();
            if (repository == null || SupabaseClient.Shared?.Auth.CurrentSession == null)
            {
                ShowError("Please log in to see your notifications.", false);
                return;
            }
            center = NotificationCenter.EnsureStarted();
            if (center != null) center.Received += OnReceived;
            await ReloadAsync();
        }

        private void OnDestroy()
        {
            if (center != null) center.Received -= OnReceived;
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime && repository != null) _ = ReloadAsync();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame || SceneTransition.BackHandledThisFrame) return;
            GoBack();
        }

        private void GoBack()
        {
            if (SceneTransition.IsLoading) return;
            if (SceneTransition.CanPop) SceneTransition.Pop();
            else SceneTransition.LoadScene(SceneNames.Roadmap);
        }

        private void OnReceived(RealtimeNotification _)
        {
            if (reloadQueued || !isActiveAndEnabled) return;
            reloadQueued = true;
            StartCoroutine(ReloadSoon());
        }

        private IEnumerator ReloadSoon()
        {
            yield return new WaitForSecondsRealtime(0.8f);
            reloadQueued = false;
            _ = ReloadAsync();
        }

        private async Task ReloadAsync()
        {
            if (repository == null) return;
            int v = ++version;
            if (rows.Count == 0) ShowState(loading: true);
            var result = await repository.GetPageAsync(null, null, PageSize);
            if (this == null || v != version) return;
            if (!result.Success)
            {
                if (rows.Count == 0) ShowError(Community.CommunityText.Error(result.Error), true);
                else Toast("Couldn't refresh. Check your connection.", ToastView.Kind.Error);
                return;
            }
            Clear();
            Bind(result.Value);
        }

        private async Task LoadMoreAsync()
        {
            if (loadingMore || rows.Count == 0) return;
            loadingMore = true;
            loadMoreButton.interactable = false;
            var last = rows[rows.Count - 1].Item;
            int v = version;
            var result = await repository.GetPageAsync(last.created_at, last.id, PageSize);
            loadingMore = false;
            if (this == null || v != version) return;
            loadMoreButton.interactable = true;
            if (!result.Success)
            {
                Toast("Couldn't load more. Check your connection.", ToastView.Kind.Error);
                return;
            }
            Bind(result.Value);
        }

        private void Bind(NotificationPage page)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var item in page.items ?? Array.Empty<NotificationItem>())
            {
                if (item == null || (!string.IsNullOrEmpty(item.id) && !shownIds.Add(item.id))) continue;
                var row = Instantiate(rowPrefab, listRoot);
                row.name = "Notification";
                Theming.ThemeManager.ApplyTo(row.gameObject);
                row.Bind(item, now);
                row.Clicked += OnRowClicked;
                rows.Add(row);
            }
            loadMoreButton.gameObject.SetActive(page.has_more);
            loadMoreButton.transform.SetAsLastSibling();
            SetUnread(page.unread);
            ShowState(empty: rows.Count == 0);
        }

        private void OnRowClicked(NotificationRowView row)
        {
            var item = row.Item;
            if (item == null) return;
            if (!item.read)
            {
                row.SetRead(true);
                SetUnread(unread - 1);
                _ = MarkReadAsync(row, item);
            }
            NotificationRouter.Open(item);
        }

        private async Task MarkReadAsync(NotificationRowView row, NotificationItem item)
        {
            SupabaseResult<NotificationSummary> result;
            try { result = await repository.MarkReadAsync(new[] { item.id }); }
            catch (Exception e) { Debug.LogException(e); result = SupabaseResult<NotificationSummary>.Fail(SupabaseErrorKind.Unknown, e.Message); }
            if (result.Success)
            {
                if (this != null && result.Value.unread >= 0) unread = result.Value.unread;
                (center != null ? center : NotificationCenter.Current)?.ApplyServerUnread(result.Value.unread);
                return;
            }
            Debug.LogWarning("[Notifications] Couldn't mark as read: " + result.Error);
            if (this == null) { NotificationCenter.Current?.QueueRefresh(true); return; }
            if (row != null) row.SetRead(false);
            SetUnread(unread + 1);
            Toast("Couldn't mark it as read. Check your connection.", ToastView.Kind.Error);
        }

        private async Task MarkAllAsync()
        {
            if (markingAll || repository == null || unread == 0) return;
            markingAll = true;
            var wereUnread = new List<NotificationRowView>();
            foreach (var row in rows) if (row != null && row.Item != null && !row.Item.read) wereUnread.Add(row);
            int previous = unread;
            foreach (var row in wereUnread) row.SetRead(true);
            SetUnread(0);
            SupabaseResult<NotificationSummary> result;
            try { result = await repository.MarkAllReadAsync(); }
            catch (Exception e) { Debug.LogException(e); result = SupabaseResult<NotificationSummary>.Fail(SupabaseErrorKind.Unknown, e.Message); }
            if (this == null) { if (!result.Success) NotificationCenter.Current?.QueueRefresh(true); return; }
            markingAll = false;
            if (!result.Success)
            {
                foreach (var row in wereUnread) if (row != null) row.SetRead(false);
                SetUnread(previous);
                Toast("Couldn't mark them as read. Try again.", ToastView.Kind.Error);
                return;
            }
            if (center != null) center.ApplyServerUnread(0);
            Toast("All caught up!", ToastView.Kind.Success);
        }

        private void SetUnread(int value)
        {
            unread = Mathf.Max(0, value);
            markAllButton.interactable = unread > 0 && !markingAll;
            center?.SetUnreadLocally(unread);
        }

        private void ShowState(bool loading = false, bool empty = false)
        {
            if (loadingState != null) loadingState.SetActive(loading);
            if (emptyState != null) emptyState.SetActive(empty);
            if (errorState != null) errorState.SetActive(false);
        }

        private void ShowError(string message, bool canRetry)
        {
            if (loadingState != null) loadingState.SetActive(false);
            if (emptyState != null) emptyState.SetActive(false);
            if (errorState != null) errorState.SetActive(true);
            if (errorLabel != null) errorLabel.text = message;
            if (retryButton != null) retryButton.gameObject.SetActive(canRetry);
        }

        private void Clear()
        {
            foreach (var row in rows) if (row != null) Destroy(row.gameObject);
            rows.Clear();
            shownIds.Clear();
        }

        private void Toast(string message, ToastView.Kind kind)
        {
            if (toast != null) toast.Show(message, kind);
        }
    }
}
