using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using SawtakBeidak.Games;
using SawtakBeidak.Supabase;
using SawtakBeidak.Supabase.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SawtakBeidak.SignUniverse.UI
{
    public class SignUniverseScreen : MonoBehaviour, IScreenShownHandler
    {
        [Header("3D")]
        [SerializeField] private UniverseOrbit orbit;
        [SerializeField] private UniverseView view;
        [SerializeField] private UniverseTouchSurface touch;
        [SerializeField] private UniverseLabels labels;
        [SerializeField] private UniversePointCloud points;

        [Header("Header / footer")]
        [SerializeField] private Button backButton;
        [SerializeField] private Button addButton;
        [SerializeField] private TMP_Text addLabel;
        [SerializeField] private Button findMeButton;
        [SerializeField] private TMP_Text membersLabel;

        [Header("States")]
        [SerializeField] private GameObject loadingState;
        [SerializeField] private GameObject errorState;
        [SerializeField] private Button retryButton;
        [SerializeField] private GameObject emptyState;
        [SerializeField] private GameObject signedOutState;
        [SerializeField] private GameObject toast;
        [SerializeField] private TMP_Text toastLabel;

        [Header("Name card (tap a name)")]
        [SerializeField] private GameObject infoCard;
        [SerializeField] private TMP_Text infoName;
        [SerializeField] private TMP_Text infoSubtitle;
        [SerializeField] private Button infoWatchButton;
        [SerializeField] private Button infoCloseButton;

        [Header("My name")]
        [SerializeField] private GameObject myPanel;
        [SerializeField] private TMP_Text myName;
        [SerializeField] private Toggle myPublicToggle;
        [SerializeField] private Button myChangeButton;
        [SerializeField] private Button myRemoveButton;
        [SerializeField] private Button myCloseButton;
        [SerializeField] private GameObject myConfirm;
        [SerializeField] private Button myConfirmYes;
        [SerializeField] private Button myConfirmNo;

        [Header("Extra names - app owner only (Apply Sign Universe adds these)")]
        [SerializeField, Tooltip("\"إدارة الأسماء\": shown only when the server says this account is the app owner.")] private Button manageNamesButton;
        [SerializeField] private AdminNamesPanel adminNames;

        [Header("Panels")]
        [SerializeField] private NameSubmissionPanel submission;
        [SerializeField] private NamePlaybackPanel playback;

        [Header("Loading budget")]
        [SerializeField, Tooltip("Names loaded in join order and kept (base).")] private int baseBudget = 3000;
        [SerializeField, Tooltip("Names per request.")] private int pageSize = 500;
        [SerializeField, Tooltip("Extra names loaded for the region you zoom into.")] private int regionBudget = 1500;
        [SerializeField, Range(0f, 1f), Tooltip("Zoom (0 far … 1 near) from which regions load their names.")] private float regionZoom = 0.5f;

        [Header("Developer (Editor only)")]
        [SerializeField, Tooltip("Editor only: fill the sphere with this many SYNTHETIC names instead of the database (0 = off). Nothing is written anywhere.")]
        private int syntheticUsers = 0;
        [SerializeField, Tooltip("Shows frame time, labels, points, requests.")] private bool showStats = false;
        [SerializeField] private TMP_Text statsLabel;

        private SignUniverseRepository repository;
        private UniverseStore store;
        private readonly UniverseLive live = new UniverseLive();
        private string myUserId;
        private UniverseItem mine;
        private bool hiddenByModerator;
        private bool isAdmin;
        private long changeCursor;
        private bool loading, fetchingChanges, changesPending, fetchingRegion;
        private float changesAt, nextRegionCheck, toastUntil, overviewAt = -1f;
        private int selectedSlot = -1;
        private string selectedUserId;
        private readonly Dictionary<int, float> regionRequested = new Dictionary<int, float>();
        private readonly List<int> regionTiles = new List<int>();
        private readonly HashSet<int> visibleTiles = new HashSet<int>();
        private float smoothedFrameMs;
        private bool started;

        private void Awake()
        {
            store = new UniverseStore(1024, ArabicShaper.Shape);
            if (backButton != null) backButton.onClick.AddListener(GoBack);
            if (addButton != null) addButton.onClick.AddListener(OnAddPressed);
            if (findMeButton != null) findMeButton.onClick.AddListener(FindMe);
            if (retryButton != null) retryButton.onClick.AddListener(() => _ = LoadAsync());
            if (infoCloseButton != null) infoCloseButton.onClick.AddListener(CloseInfo);
            if (infoWatchButton != null) infoWatchButton.onClick.AddListener(() => _ = WatchSelectedAsync());
            if (myCloseButton != null) myCloseButton.onClick.AddListener(() => myPanel.SetActive(false));
            if (myChangeButton != null) myChangeButton.onClick.AddListener(() => { myPanel.SetActive(false); OpenSubmission(); });
            if (myRemoveButton != null) myRemoveButton.onClick.AddListener(() => myConfirm.SetActive(true));
            if (myConfirmNo != null) myConfirmNo.onClick.AddListener(() => myConfirm.SetActive(false));
            if (myConfirmYes != null) myConfirmYes.onClick.AddListener(() => _ = RemoveMineAsync());
            if (myPublicToggle != null) myPublicToggle.onValueChanged.AddListener(on => _ = SetPublicAsync(on));
            if (touch != null) touch.Tapped += OnTapped;
            if (submission != null) submission.Completed += OnJoined;
            if (submission != null) submission.GuestCompleted += OnGuestSigned;
            if (manageNamesButton != null) manageNamesButton.onClick.AddListener(OpenAdminNames);
            if (adminNames != null)
            {
                adminNames.Changed += () => { changesPending = true; changesAt = Time.unscaledTime + 0.3f; };
                adminNames.FocusRequested += FocusEntry;
                adminNames.SignGuestRequested += (id, name) =>
                {
                    if (submission != null && repository != null) submission.OpenGuest(repository, id, name);
                };
                adminNames.gameObject.SetActive(false);
            }
            live.Changed += () => { changesPending = true; changesAt = Time.unscaledTime + 0.8f; };
            if (labels != null) labels.Bind(store);
            foreach (var panel in new[] { infoCard, myPanel, myConfirm, errorState, emptyState, signedOutState })
                if (panel != null) panel.SetActive(false);
            if (submission != null) submission.gameObject.SetActive(false);
            if (playback != null) playback.gameObject.SetActive(false);
            if (ToastRoot != null) ToastRoot.SetActive(false);
            if (statsLabel != null) statsLabel.gameObject.SetActive(showStats);
        }

        private void Start()
        {
            started = true;
            _ = LoadAsync();
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime && started && !loading) _ = RefreshOverviewAsync();
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused) live.OnResume();
        }

        private void OnDestroy()
        {
            live.Dispose();
        }

        private async Task LoadAsync()
        {
            if (loading) return;
            loading = true;
            SetState(loadingState);
            store.Clear();
            regionRequested.Clear();
            mine = null;

#if UNITY_EDITOR
            if (syntheticUsers > 0)
            {
                LoadSynthetic(syntheticUsers);
                loading = false;
                return;
            }
#endif
            var auth = AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;
            var client = SupabaseClient.Shared;
            myUserId = client?.Auth.CurrentSession?.userId;
            if (string.IsNullOrEmpty(myUserId))
            {
                loading = false;
                SetState(signedOutState);
                RefreshButtons();
                return;
            }
            repository = new SignUniverseRepository(client.Database);

            var overview = await repository.OverviewAsync();
            if (this == null) return;
            if (!overview.Success) { loading = false; Fail(overview.Error); return; }
            ApplyOverview(overview.Value);
            changeCursor = overview.Value.change_seq;

            var mineResult = await repository.MineAsync();
            if (this == null) return;
            if (mineResult.Success)
            {
                hiddenByModerator = mineResult.Value.hidden_by_moderator;
                isAdmin = mineResult.Value.can_manage_names;
                mine = mineResult.Value.joined && mineResult.Value.entry != null && !mineResult.Value.entry.IsEmpty ? mineResult.Value.entry : null;
            }

            long after = 0;
            while (store.Count < baseBudget)
            {
                var page = await repository.ListAsync(after, Mathf.Min(pageSize, baseBudget - store.Count));
                if (this == null) return;
                if (!page.Success) { if (store.Count == 0) { loading = false; Fail(page.Error); return; } break; }
                foreach (var item in page.Value.items ?? new UniverseItem[0]) Upsert(item, false);
                after = page.Value.next_after;
                points?.Refresh(store);
                SetState(null);
                if (!page.Value.has_more) break;
            }
            if (mine != null) Upsert(mine, false);
            loading = false;
            points?.Refresh(store, true);
            SetState(store.TotalVisible == 0 && mine == null ? emptyState : null);
            RefreshButtons();
            live.Start(myUserId);
        }

        private void ApplyOverview(UniverseOverview overview)
        {
            var totals = new List<KeyValuePair<int, int>>();
            if (overview.tiles != null) foreach (var t in overview.tiles) totals.Add(new KeyValuePair<int, int>(t.t, t.n));
            store.SetTileTotals(totals, overview.total);
            if (membersLabel != null) ArabicText.Apply(membersLabel, UniverseText.Members(overview.total));
            if (overview.mine != null && !overview.mine.IsEmpty) mine = overview.mine;
        }

        private async Task RefreshOverviewAsync()
        {
            if (repository == null) return;
            overviewAt = -1f;
            var overview = await repository.OverviewAsync();
            if (this == null || !overview.Success) return;
            ApplyOverview(overview.Value);
            if (emptyState != null && emptyState.activeSelf && store.TotalVisible > 0) SetState(null);
        }

        private int Upsert(UniverseItem item, bool asRegion)
        {
            if (item == null || item.IsEmpty) return -1;
            bool me = !item.IsCurated && (item.me || item.user_id == myUserId);
            if (me) mine = item;
            return store.Upsert(item.Key, item.name, item.lat, item.lon, item.tile, item.seq, me, asRegion, item.IsCurated, item.IsGuest);
        }

        private void Fail(SupabaseError error)
        {
            SetState(errorState);
            Toast(UniverseText.Error(error));
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            if (changesPending && !fetchingChanges && now >= changesAt && repository != null && !loading) _ = FetchChangesAsync();
            if (overviewAt > 0f && now >= overviewAt && !loading) _ = RefreshOverviewAsync();
            if (now >= nextRegionCheck) { nextRegionCheck = now + 0.6f; _ = LoadRegionAsync(); }
            points?.Refresh(store);
            if (ToastRoot != null && ToastRoot.activeSelf && now > toastUntil) ToastRoot.SetActive(false);
            if (labels != null) labels.HighlightSlot = selectedSlot >= 0 ? selectedSlot : -1;
            if (showStats && statsLabel != null) UpdateStats();
            SyncSpherePause();
            HandleBackKey();
        }

        private bool spherePausedForSubmission;

        private void SyncSpherePause()
        {
            var cam = view != null ? view.ViewCamera : null;
            if (cam == null) return;
            bool open = submission != null && submission.IsOpen;
            if (open && cam.enabled) { cam.enabled = false; spherePausedForSubmission = true; }
            else if (!open && spherePausedForSubmission) { cam.enabled = true; spherePausedForSubmission = false; }
        }

        private void OnDisable()
        {
            if (!spherePausedForSubmission) return;
            var cam = view != null ? view.ViewCamera : null;
            if (cam != null) cam.enabled = true;
            spherePausedForSubmission = false;
        }

        private async Task FetchChangesAsync()
        {
            fetchingChanges = true;
            changesPending = false;
            try
            {
                for (int guard = 0; guard < 10; guard++)
                {
                    var page = await repository.ChangesAsync(changeCursor);
                    if (this == null) return;
                    if (!page.Success) return;
                    foreach (var item in page.Value.items ?? new UniverseItem[0])
                    {
                        if (item.visible)
                        {
                            if (store.SlotOf(item.Key) >= 0 || store.Count < baseBudget || visibleTiles.Contains(item.tile))
                                Upsert(item, store.SlotOf(item.Key) < 0 && store.Count >= baseBudget);
                        }
                        else
                        {
                            if (!item.IsCurated && item.user_id == myUserId) mine = null;
                            int slot = store.SlotOf(item.Key);
                            if (slot == selectedSlot) CloseInfo();
                            store.Remove(item.Key);
                        }
                    }
                    changeCursor = page.Value.next_after;
                    if (!page.Value.has_more) break;
                }
                overviewAt = Time.unscaledTime + 1.5f;
                RefreshButtons();
            }
            finally
            {
                fetchingChanges = false;
            }
        }

        private async Task LoadRegionAsync()
        {
            if (orbit == null || repository == null || loading || fetchingRegion) return;
            visibleTiles.Clear();
            if (orbit.ZoomT < regionZoom || !store.HasUnloaded) return;
            Vector3 dir = orbit.CameraDirectionLocal();
            regionTiles.Clear();
            float now = Time.unscaledTime;
            for (int t = 0; t < UniversePlacement.TileCount; t++)
            {
                if (store.TileTotal(t) == 0) continue;
                UniversePlacement.TileCenter(t, out double lat, out double lon);
                UniversePlacement.ToUnit(lat, lon, out float x, out float y, out float z);
                if (x * dir.x + y * dir.y + z * dir.z < 0.75f) continue;
                visibleTiles.Add(t);
                if (store.TileLoaded(t) >= store.TileTotal(t)) continue;
                if (regionRequested.TryGetValue(t, out float at) && now - at < 20f) continue;
                regionTiles.Add(t);
                if (regionTiles.Count >= 12) break;
            }
            if (regionTiles.Count == 0) return;
            fetchingRegion = true;
            try
            {
                foreach (int t in regionTiles) regionRequested[t] = now;
                store.EvictRegion(Mathf.Max(0, regionBudget - pageSize), visibleTiles);
                var page = await repository.ListAsync(0, pageSize, regionTiles);
                if (this == null || !page.Success) return;
                foreach (var item in page.Value.items ?? new UniverseItem[0])
                    if (store.SlotOf(item.Key) < 0) Upsert(item, true);
            }
            finally
            {
                fetchingRegion = false;
            }
        }

        private void OnTapped(Vector2 viewPixels)
        {
            if (labels == null || AnyPanelOpen()) return;
            int slot = labels.Pick(viewPixels);
            if (slot < 0) { if (infoCard != null && infoCard.activeSelf) CloseInfo(); return; }
            selectedSlot = slot;
            selectedUserId = store.UserId(slot);
            if (infoCard != null) infoCard.SetActive(true);
            if (infoName != null) ArabicText.ApplyAuto(infoName, store.Name(slot));
            if (infoSubtitle != null)
            {
                bool curated = store.IsCurated(slot);
                infoSubtitle.gameObject.SetActive(curated || store.IsMine(slot));
                ArabicText.Apply(infoSubtitle, !curated ? UniverseText.ThisIsYou
                    : store.IsGuest(selectedSlot) ? UniverseText.GuestName : UniverseText.CuratedName);
            }
        }

        private void CloseInfo()
        {
            selectedSlot = -1;
            selectedUserId = null;
            if (infoCard != null) infoCard.SetActive(false);
        }

        private async Task WatchSelectedAsync()
        {
            if (selectedUserId == null || playback == null) return;
            string name = store.Name(selectedSlot);
            IReadOnlyList<string> letters;
#if UNITY_EDITOR
            if (syntheticUsers > 0 || repository == null)
            {
                letters = ArabicNameSpeller.Spell(name).Letters;
                playback.Show(name, letters);
                return;
            }
#endif
            if (repository == null) return;
            if (infoWatchButton != null) infoWatchButton.interactable = false;
            var result = store.IsCurated(selectedSlot) ? await repository.GetCuratedAsync(selectedUserId) : await repository.GetAsync(selectedUserId);
            if (this == null) return;
            if (infoWatchButton != null) infoWatchButton.interactable = true;
            if (!result.Success || result.Value.entry == null || result.Value.entry.letters == null)
            {
                Toast(UniverseText.Error(result.Success ? null : result.Error));
                return;
            }
            playback.Show(result.Value.entry.name, result.Value.entry.letters);
        }

        private void OnAddPressed()
        {
            if (string.IsNullOrEmpty(myUserId) && syntheticUsers <= 0) { Toast(UniverseText.SignedOut); return; }
            if (hiddenByModerator) { Toast(UniverseText.Hidden); return; }
            if (mine != null) OpenMyPanel();
            else OpenSubmission();
        }

        private void OpenSubmission()
        {
            CloseInfo();
            if (submission == null || repository == null) return;
            bool isPublic = mine == null || (myPublicToggle != null ? myPublicToggle.isOn : mine.is_public);
            submission.Open(repository, mine?.name ?? string.Empty, isPublic);
        }

        private void OpenMyPanel()
        {
            if (myPanel == null || mine == null) return;
            CloseInfo();
            myPanel.SetActive(true);
            if (myConfirm != null) myConfirm.SetActive(false);
            if (myName != null) ArabicText.ApplyAuto(myName, mine.name);
            if (myPublicToggle != null) myPublicToggle.interactable = false;
            _ = RefreshMineAsync();
        }

        private async Task RefreshMineAsync()
        {
            if (repository == null) return;
            var result = await repository.MineAsync();
            if (this == null || !result.Success) return;
            hiddenByModerator = result.Value.hidden_by_moderator;
            isAdmin = result.Value.can_manage_names;
            RefreshButtons();
            if (result.Value.joined && result.Value.entry != null && !result.Value.entry.IsEmpty)
            {
                mine = result.Value.entry;
                if (myPublicToggle != null)
                {
                    myPublicToggle.SetIsOnWithoutNotify(mine.is_public);
                    myPublicToggle.interactable = true;
                }
            }
        }

        private void OnJoined(UniverseItem entry)
        {
            if (entry == null || entry.IsEmpty) return;
            int slot = Upsert(entry, false);
            SetState(null);
            RefreshButtons();
            overviewAt = Time.unscaledTime + 0.5f;
            if (slot >= 0) Focus(slot, highlight: true);
        }

        private void FindMe()
        {
            if (mine == null) return;
            int slot = store.SlotOf(mine.Key);
            if (slot < 0) slot = Upsert(mine, false);
            if (slot >= 0) Focus(slot, highlight: true);
        }

        private void Focus(int slot, bool highlight)
        {
            if (orbit != null) orbit.Focus(new Vector3(store.X(slot), store.Y(slot), store.Z(slot)));
            if (highlight) selectedSlot = slot;
            if (labels != null) labels.RequestReselect();
        }

        private async Task SetPublicAsync(bool on)
        {
            if (repository == null || mine == null) return;
            var result = await repository.SetPublicAsync(on);
            if (this == null) return;
            if (!result.Success)
            {
                Toast(UniverseText.Error(result.Error));
                if (myPublicToggle != null) myPublicToggle.SetIsOnWithoutNotify(!on);
                return;
            }
            mine.is_public = on;
            Toast(on ? UniverseText.NowPublic : UniverseText.NowPrivate);
        }

        private async Task RemoveMineAsync()
        {
            if (repository == null || mine == null) return;
            var result = await repository.RemoveAsync();
            if (this == null) return;
            if (!result.Success) { Toast(UniverseText.Error(result.Error)); return; }
            store.Remove(mine.Key);
            mine = null;
            if (myPanel != null) myPanel.SetActive(false);
            CloseInfo();
            RefreshButtons();
            overviewAt = Time.unscaledTime + 0.5f;
            Toast(UniverseText.Removed);
        }

        private void OpenAdminNames()
        {
            if (!isAdmin || adminNames == null || repository == null) return;
            CloseInfo();
            adminNames.Open(repository);
        }

        private void OnGuestSigned(UniverseItem entry)
        {
            if (adminNames != null) adminNames.OnGuestSaved(renamed: adminNames.EditingId != null);
            changesPending = true;
            changesAt = Time.unscaledTime + 0.3f;
            if (adminNames != null && adminNames.IsOpen) adminNames.Close();
            FocusEntry(entry);
        }

        private void FocusEntry(UniverseItem item)
        {
            if (item == null || item.IsEmpty) return;
            int slot = store.SlotOf(item.Key);
            bool hasPosition = item.lat != 0 || item.lon != 0;
            if (slot < 0 && hasPosition) slot = Upsert(item, false);
            if (slot >= 0) Focus(slot, highlight: true);
        }

        private void RefreshButtons()
        {
            if (addLabel != null) ArabicText.Apply(addLabel, mine != null ? UniverseText.MyName : UniverseText.AddName);
            if (findMeButton != null) findMeButton.gameObject.SetActive(mine != null);
            if (manageNamesButton != null) manageNamesButton.gameObject.SetActive(isAdmin && adminNames != null);
        }

        private void SetState(GameObject state)
        {
            foreach (var s in new[] { loadingState, errorState, emptyState, signedOutState })
                if (s != null) s.SetActive(s == state);
        }

        private void Toast(string message)
        {
            if (toastLabel == null || string.IsNullOrEmpty(message)) return;
            ToastRoot.SetActive(true);
            ArabicText.Apply(toastLabel, message);
            toastUntil = Time.unscaledTime + 3f;
        }

        private GameObject ToastRoot => toast != null ? toast : toastLabel != null ? toastLabel.gameObject : null;

        private bool AnyPanelOpen() =>
            (submission != null && submission.IsOpen) || (playback != null && playback.IsOpen) || (myPanel != null && myPanel.activeSelf)
            || (adminNames != null && adminNames.IsOpen);

        private void HandleBackKey()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame || SceneTransition.BackHandledThisFrame) return;
            SceneTransition.MarkBackHandled();
            GoBack();
        }

        private void GoBack()
        {
            if (playback != null && playback.IsOpen) { playback.Close(); return; }
            if (submission != null && submission.IsOpen) { submission.HandleBack(); return; }
            if (adminNames != null && adminNames.IsOpen) { adminNames.HandleBack(); return; }
            if (myPanel != null && myPanel.activeSelf) { if (myConfirm != null && myConfirm.activeSelf) myConfirm.SetActive(false); else myPanel.SetActive(false); return; }
            if (infoCard != null && infoCard.activeSelf) { CloseInfo(); return; }
            live.Stop();
            if (SceneTransition.CanPop) SceneTransition.Pop();
            else SceneTransition.LoadScene(SceneNames.Community);
        }

        private void UpdateStats()
        {
            float ms = Time.unscaledDeltaTime * 1000f;
            smoothedFrameMs = smoothedFrameMs <= 0f ? ms : Mathf.Lerp(smoothedFrameMs, ms, 0.05f);
            var sb = new StringBuilder();
            sb.Append($"{1000f / Mathf.Max(0.1f, smoothedFrameMs):0} fps  {smoothedFrameMs:0.0} ms\n");
            sb.Append($"loaded {store.Count} / {store.TotalVisible}  region {store.RegionCount}\n");
            if (labels != null) sb.Append($"labels {labels.ActiveLabels} (pool {labels.PoolSize}, candidates {labels.CandidateCount}, select {labels.LastSelectMilliseconds:0.00} ms)\n");
            if (points != null) sb.Append($"points {points.PointCount} (region {points.RegionPointCount})\n");
            sb.Append($"requests {(repository != null ? repository.RequestCount : 0)}  live {live.State}\n");
            sb.Append($"mono {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / (1024 * 1024)} MB");
            statsLabel.isRightToLeftText = false;
            statsLabel.text = sb.ToString();
        }

#if UNITY_EDITOR
        private static readonly string[] SampleNames =
        {
            "ياسمين", "نور", "سارة", "محمد", "علي", "ليان", "عمر", "مريم", "جاد", "رامي", "لينا", "تالا", "كريم", "هلا", "زينة", "يوسف",
        };

        private void LoadSynthetic(int count)
        {
            var tileCounts = new int[UniversePlacement.TileCount];
            var ids = new string[count];
            for (int i = 0; i < count; i++)
            {
                ids[i] = System.Guid.NewGuid().ToString();
                UniversePlacement.FromUserId(ids[i], out _, out _, out int tile);
                tileCounts[tile]++;
            }
            var totals = new List<KeyValuePair<int, int>>();
            for (int t = 0; t < tileCounts.Length; t++) if (tileCounts[t] > 0) totals.Add(new KeyValuePair<int, int>(t, tileCounts[t]));
            store.SetTileTotals(totals, count);
            for (int i = 0; i < count && store.Count < baseBudget; i++)
            {
                UniversePlacement.FromUserId(ids[i], out double lat, out double lon, out int tile);
                store.Upsert(ids[i], SampleNames[i % SampleNames.Length], lat, lon, tile, i + 1, i == 0);
            }
            if (membersLabel != null) ArabicText.Apply(membersLabel, UniverseText.Members(count));
            points?.Refresh(store, true);
            SetState(null);
            RefreshButtons();
            Debug.Log($"[Sign Universe] Synthetic community: {count} names ({store.Count} loaded, the rest as region points). Nothing was written to the database.");
        }
#endif
    }
}
