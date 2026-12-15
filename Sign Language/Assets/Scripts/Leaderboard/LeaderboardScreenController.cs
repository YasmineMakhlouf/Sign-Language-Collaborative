using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SawtakBeidak.Leaderboard
{
    public class LeaderboardScreenController : MonoBehaviour, IScreenShownHandler
    {
        private const int PageSize = 50;
        private const float RefreshSeconds = 60f;

        [Header("Header")]
        [SerializeField] private Button backButton;
        [SerializeField] private Button thisWeekTab;
        [SerializeField] private Button lastWeekTab;
        [SerializeField] private Image thisWeekBackground;
        [SerializeField] private Image lastWeekBackground;
        [SerializeField] private TMP_Text thisWeekLabel;
        [SerializeField] private TMP_Text lastWeekLabel;
        [SerializeField] private TMP_Text countdownLabel;

        [Header("My position")]
        [SerializeField] private TMP_Text myRankLabel;
        [SerializeField] private TMP_Text myXpLabel;
        [SerializeField] private AvatarView myAvatar;
        [SerializeField] private ToggleSwitch visibleSwitch;
        [SerializeField] private TMP_Text visibleLabel;

        [Header("List")]
        [SerializeField] private RectTransform listRoot;
        [SerializeField] private LeaderboardRowView rowPrefab;
        [SerializeField] private Button loadMoreButton;
        [SerializeField] private GameObject loadingState;
        [SerializeField] private GameObject emptyState;
        [SerializeField] private TMP_Text emptyLabel;
        [SerializeField] private GameObject errorState;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private Button retryButton;
        [SerializeField] private ToastView toast;

        [Header("Tab colors")]
        [SerializeField] private Color selectedTab = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        [SerializeField] private Color selectedText = Color.white;
        [SerializeField] private Color idleText = new Color32(0xD7, 0xCC, 0xF0, 0xFF);

        private readonly List<LeaderboardRowView> rows = new List<LeaderboardRowView>();
        private readonly HashSet<string> shownUserIds = new HashSet<string>(StringComparer.Ordinal);
        private LeaderboardRepository repository;
        private int week;
        private int loaded;
        private int version;
        private bool loadingMore;
        private bool savingVisibility;
        private DateTimeOffset? resetAt;
        private TimeSpan clockSkew;
        private float lastLoad;
        private int reloadsInFlight;
        private bool ready;
        private Coroutine tickRoutine;

        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private bool Alive => this != null && !lifetime.IsCancellationRequested;

        private void Awake()
        {
            backButton.onClick.AddListener(GoBack);
            thisWeekTab.onClick.AddListener(() => SelectWeek(0));
            lastWeekTab.onClick.AddListener(() => SelectWeek(-1));
            loadMoreButton.onClick.AddListener(() => Run(LoadMoreAsync()));
            retryButton.onClick.AddListener(() => Run(ReloadAsync()));
            if (visibleSwitch != null) visibleSwitch.Toggle.onValueChanged.AddListener(OnVisibleChanged);
            week = Notifications.LeaderboardNavigation.RequestedWeek;
            Notifications.LeaderboardNavigation.RequestedWeek = 0;
        }

        // Unity calls Start as async void: exceptions are caught and logged here instead of escaping to the
        // synchronization context (the old "AsyncMethodBuilderCore.ThrowAsync" trace).
        private async void Start()
        {
            try { await StartAsync(); }
            catch (OperationCanceledException) { }
            catch (Exception e) { if (Alive) Debug.LogException(e, this); else Debug.LogException(e); }
        }

        private async Task StartAsync()
        {
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (!Alive) return;
            var client = SupabaseClient.Shared;
            if (client?.Auth.CurrentSession == null)
            {
                ShowError("Please log in to see the leaderboard.", false);
                return;
            }
            repository = new LeaderboardRepository(client.Database);
            BindTabs();
            var avatarTask = Profile.AvatarService.LoadOwnAvatarAsync();
            var reload = ReloadAsync();
            ready = true;
            EnsureTicking();
            await reload;
            var sprite = await avatarTask;
            if (Alive && myAvatar != null && sprite != null) myAvatar.SetSprite(sprite);
        }

        private void OnEnable()
        {
            if (ready) EnsureTicking();
        }

        private void OnDisable()
        {
            tickRoutine = null; // Unity stops a disabled behaviour's coroutines; OnEnable starts the clock again.
        }

        private void OnDestroy()
        {
            lifetime.Cancel();
            lifetime.Dispose();
            if (visibleSwitch != null) visibleSwitch.Toggle.onValueChanged.RemoveListener(OnVisibleChanged);
        }

        private void EnsureTicking()
        {
            if (tickRoutine == null && Alive && isActiveAndEnabled) tickRoutine = StartCoroutine(Tick());
        }

        private async void Run(Task task)
        {
            try { await task; }
            catch (OperationCanceledException) { }
            catch (Exception e) { Debug.LogException(e); }
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime && repository != null && Time.unscaledTime - lastLoad > 10f && reloadsInFlight == 0) Run(ReloadAsync());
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
            else SceneTransition.LoadScene(SceneNames.Progress);
        }

        private void SelectWeek(int value)
        {
            if (week == value) return;
            week = value;
            BindTabs();
            Run(ReloadAsync());
        }

        private void BindTabs()
        {
            bool current = week == 0;
            if (thisWeekBackground != null) thisWeekBackground.color = current ? selectedTab : Color.clear;
            if (lastWeekBackground != null) lastWeekBackground.color = current ? Color.clear : selectedTab;
            if (thisWeekLabel != null) { thisWeekLabel.color = current ? selectedText : idleText; thisWeekLabel.fontStyle = current ? FontStyles.Bold : FontStyles.Normal; }
            if (lastWeekLabel != null) { lastWeekLabel.color = current ? idleText : selectedText; lastWeekLabel.fontStyle = current ? FontStyles.Normal : FontStyles.Bold; }
        }

        private async Task ReloadAsync()
        {
            if (repository == null || !Alive) return;
            int v = ++version;
            lastLoad = Time.unscaledTime;
            if (rows.Count == 0) ShowState(loading: true);
            SupabaseResult<LeaderboardPage> result;
            reloadsInFlight++;
            try { result = await repository.GetAsync(week, 0, Mathf.Max(PageSize, loaded)); }
            finally { reloadsInFlight--; }
            if (!Alive || v != version) return;
            if (!result.Success)
            {
                if (rows.Count == 0) ShowError(Community.CommunityText.Error(result.Error), true);
                else Toast("Couldn't refresh the leaderboard.", ToastView.Kind.Error);
                return;
            }
            ClearRows();
            Bind(result.Value, append: false);
        }

        private async Task LoadMoreAsync()
        {
            if (loadingMore || repository == null || !Alive) return;
            loadingMore = true;
            loadMoreButton.interactable = false;
            int v = version;
            SupabaseResult<LeaderboardPage> result;
            try { result = await repository.GetAsync(week, loaded, PageSize); }
            finally { loadingMore = false; }
            if (!Alive) return;
            loadMoreButton.interactable = true;
            if (v != version) return;
            if (!result.Success)
            {
                Toast("Couldn't load more. Check your connection.", ToastView.Kind.Error);
                return;
            }
            Bind(result.Value, append: true);
        }

        private void Bind(LeaderboardPage page, bool append)
        {
            if (ServerTime(page.server_now, out var serverNow)) clockSkew = serverNow - DateTimeOffset.UtcNow;
            if (ServerTime(page.next_reset_at, out var reset)) resetAt = reset;

            var items = page.items ?? Array.Empty<LeaderboardEntry>();
            foreach (var item in items)
            {
                if (item == null || (!string.IsNullOrEmpty(item.user_id) && !shownUserIds.Add(item.user_id))) continue;
                var row = Instantiate(rowPrefab, listRoot);
                row.name = "Rank_" + item.rank;
                Theming.ThemeManager.ApplyTo(row.gameObject);
                row.Bind(item);
                rows.Add(row);
            }
            loaded = append ? loaded + items.Length : items.Length;
            loadMoreButton.gameObject.SetActive(page.has_more);
            loadMoreButton.transform.SetAsLastSibling();

            int myRank = page.me != null ? page.me.rank : 0;
            int myXp = page.me != null ? page.me.weekly_xp : 0;
            if (myRankLabel != null) myRankLabel.text = myRank > 0 ? "#" + myRank : "–";
            if (myXpLabel != null)
                myXpLabel.text = myRank > 0
                    ? $"{myXp} XP {(week == 0 ? "this week" : "last week")} · {page.total} ranked"
                    : week == 0 ? "Earn XP in a lesson or game to join this week's ranking." : "You didn't earn XP last week.";
            if (visibleSwitch != null && !savingVisibility) visibleSwitch.SetIsOnWithoutNotify(page.visible);
            UpdateVisibleLabel(page.visible);

            if (!append && rows.Count == 0)
            {
                ShowState(empty: true);
                if (emptyLabel != null)
                    emptyLabel.text = week == 0 ? "No one has earned XP this week yet.\nComplete a lesson or play a game to be first!" : "No rankings for last week.";
            }
            else ShowState();
            UpdateCountdown();
        }

        private void OnVisibleChanged(bool visible) => Run(SaveVisibilityAsync(visible));

        private async Task SaveVisibilityAsync(bool visible)
        {
            if (repository == null || savingVisibility || !Alive) return;
            savingVisibility = true;
            visibleSwitch.Toggle.interactable = false;
            SupabaseResult<bool> result;
            try { result = await repository.SetVisibleAsync(visible); }
            finally { savingVisibility = false; }
            if (!Alive) return;
            visibleSwitch.Toggle.interactable = true;
            if (!result.Success)
            {
                visibleSwitch.SetIsOnWithoutNotify(!visible);
                Toast("Couldn't save. Check your connection and try again.", ToastView.Kind.Error);
                return;
            }
            UpdateVisibleLabel(visible);
            Toast(visible ? "Other learners can see you on the leaderboard." : "You're hidden from other learners.", ToastView.Kind.Success);
            Run(ReloadAsync());
        }

        private void UpdateVisibleLabel(bool visible)
        {
            if (visibleLabel != null) visibleLabel.text = visible ? "Shown to other learners" : "Hidden from other learners";
        }

        private IEnumerator Tick()
        {
            var wait = new WaitForSecondsRealtime(1f);
            while (Alive)
            {
                UpdateCountdown();
                if (reloadsInFlight == 0)
                {
                    if (Time.unscaledTime - lastLoad > RefreshSeconds) Run(ReloadAsync());
                    else if (resetAt.HasValue && DateTimeOffset.UtcNow + clockSkew >= resetAt.Value.AddSeconds(2) && Time.unscaledTime - lastLoad > 5f)
                        Run(ReloadAsync());
                }
                yield return wait;
            }
        }

        private void UpdateCountdown()
        {
            if (countdownLabel == null) return;
            if (week != 0)
            {
                countdownLabel.text = "Final results of last week";
                return;
            }
            if (!resetAt.HasValue)
            {
                countdownLabel.text = "Resets every Monday 00:00 UTC";
                return;
            }
            var left = resetAt.Value - (DateTimeOffset.UtcNow + clockSkew);
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            countdownLabel.text = left.TotalDays >= 1
                ? $"New week in {(int)left.TotalDays}d {left.Hours}h {left.Minutes}m"
                : $"New week in {left.Hours}h {left.Minutes}m {left.Seconds}s";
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

        private void ClearRows()
        {
            foreach (var row in rows) if (row != null) Destroy(row.gameObject);
            rows.Clear();
            shownUserIds.Clear();
            loaded = 0;
        }

        private void Toast(string message, ToastView.Kind kind)
        {
            if (toast != null) toast.Show(message, kind);
        }

        private static bool ServerTime(string value, out DateTimeOffset time) =>
            DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);
    }
}
