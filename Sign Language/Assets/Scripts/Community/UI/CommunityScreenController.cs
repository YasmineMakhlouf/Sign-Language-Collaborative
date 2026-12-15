using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using SawtakBeidak.Localization;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using SawtakBeidak.Supabase.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class CommunityScreenController : MonoBehaviour, IScreenShownHandler, IBackHandler
    {
        [Header("Header")]
        [SerializeField] private Button backButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Image connectionDot;
        [SerializeField] private TMP_Text connectionLabel;

        [Header("Tabs")]
        [SerializeField] private Button chatsTab;
        [SerializeField] private Button discoverTab;
        [SerializeField] private Image chatsTabBackground;
        [SerializeField] private Image discoverTabBackground;
        [SerializeField] private TMP_Text chatsTabLabel;
        [SerializeField] private TMP_Text discoverTabLabel;
        [SerializeField] private GameObject chatsBadge;
        [SerializeField] private TMP_Text chatsBadgeLabel;
        [SerializeField] private GameObject discoverBadge;
        [SerializeField] private TMP_Text discoverBadgeLabel;
        [SerializeField] private GameObject chatsPage;
        [SerializeField] private GameObject discoverPage;

        [Header("Chats")]
        [SerializeField] private TMP_InputField chatSearch;
        [SerializeField] private RectTransform conversationsRoot;
        [SerializeField] private ConversationRowView conversationRowPrefab;
        [SerializeField] private GameObject chatsLoading;
        [SerializeField] private GameObject chatsEmpty;
        [SerializeField] private TMP_Text chatsEmptyLabel;
        [SerializeField] private Button chatsEmptyButton;
        [SerializeField] private GameObject chatsError;
        [SerializeField] private TMP_Text chatsErrorLabel;
        [SerializeField] private Button chatsRetryButton;
        [SerializeField] private Button newChatButton;

        [Header("Discover")]
        [SerializeField] private TMP_InputField userSearch;
        [SerializeField] private GameObject usernameBanner;
        [SerializeField] private Button usernameBannerButton;
        [SerializeField] private GameObject searchSection;
        [SerializeField] private RectTransform searchRoot;
        [SerializeField] private TMP_Text searchHint;
        [SerializeField] private GameObject incomingSection;
        [SerializeField] private RectTransform incomingRoot;
        [SerializeField] private GameObject outgoingSection;
        [SerializeField] private RectTransform outgoingRoot;
        [SerializeField] private GameObject suggestionsSection;
        [SerializeField] private RectTransform suggestionsRoot;
        [SerializeField, Tooltip("Shows loading / empty / error text for suggestions.")] private TMP_Text suggestionsEmpty;
        [SerializeField, Tooltip("Shows the next suggested learners (Idak Sawtak > Fixes > Apply App Fixes adds it).")]
        private Button suggestionsRefreshButton;
        [SerializeField] private GameObject friendsSection;
        [SerializeField] private RectTransform friendsRoot;
        [SerializeField] private TMP_Text friendsEmpty;
        [SerializeField] private TMP_Text friendsHeaderLabel;
        [SerializeField] private GameObject discoverLoading;
        [SerializeField] private GameObject discoverError;
        [SerializeField] private TMP_Text discoverErrorLabel;
        [SerializeField] private Button discoverRetryButton;
        [SerializeField] private UserCardView userCardPrefab;

        [Header("New chat picker")]
        [SerializeField] private GameObject pickerPanel;
        [SerializeField] private RectTransform pickerRoot;
        [SerializeField] private TMP_Text pickerEmpty;
        [SerializeField] private Button pickerCloseButton;

        [Header("Panels")]
        [SerializeField] private ConversationPanel conversationPanel;
        [SerializeField] private UserProfilePanel profilePanel;
        [SerializeField, Tooltip("Followers / Following / Friends list (added by Community > Apply Followers).")]
        private FollowListPanel followListPanel;
        [SerializeField] private CommunitySettingsPanel settingsPanel;
        [SerializeField] private ReportPanel reportPanel;
        [SerializeField] private ConfirmPanel confirmPanel;
        [SerializeField] private GameObject signedOutState;
        [SerializeField] private ToastView toast;

        [Header("Colors")]
        [SerializeField] private Color tabSelected = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        [SerializeField] private Color tabNormal = new Color32(0x00, 0x00, 0x00, 0x00);
        [SerializeField] private Color tabTextSelected = Color.white;
        [SerializeField] private Color tabTextNormal = new Color32(0xD7, 0xCC, 0xF0, 0xFF);
        [SerializeField] private Color liveColor = new Color32(0x7E, 0xE2, 0xA8, 0xFF);
        [SerializeField] private Color connectingColor = new Color32(0xFF, 0xC8, 0x57, 0xFF);
        [SerializeField] private Color offlineColor = new Color32(0xFF, 0x7A, 0x8A, 0xFF);

        private CommunityRepository repository;
        private UserProfileRepository profiles;
        private CommunityLive live;
        private string myUserId;
        private bool hasUsername;
        private bool discoverSelected;
        private FriendsOverview overview;
        private int suggestionsVersion;
        private int suggestionsNextOffset;
        private bool suggestionsHasMore;
        private bool suggestionsLoaded;
        private bool suggestionsBusy;
        private readonly HashSet<string> suggestionRound = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<ConversationRowView> rows = new List<ConversationRowView>();
        private int chatsVersion, searchVersion, discoverVersion;
        private Coroutine chatSearchRoutine, userSearchRoutine, refreshChatsRoutine, discoverRefreshRoutine;

        private void Awake()
        {
            backButton.onClick.AddListener(GoBack);
            settingsButton.onClick.AddListener(() => OpenSettings(false));
            chatsTab.onClick.AddListener(() => SelectTab(false));
            discoverTab.onClick.AddListener(() => SelectTab(true));
            chatsRetryButton.onClick.AddListener(() => _ = LoadChatsAsync());
            chatsEmptyButton.onClick.AddListener(() => SelectTab(true));
            newChatButton.onClick.AddListener(OpenPicker);
            discoverRetryButton.onClick.AddListener(() => _ = LoadDiscoverAsync());
            if (suggestionsRefreshButton != null)
                suggestionsRefreshButton.onClick.AddListener(() => _ = LoadSuggestionsAsync(true));
            usernameBannerButton.onClick.AddListener(() => OpenSettings(true));
            pickerCloseButton.onClick.AddListener(() => pickerPanel.SetActive(false));
            chatSearch.onValueChanged.AddListener(text => Debounce(ref chatSearchRoutine, () => _ = LoadChatsAsync()));
            userSearch.onValueChanged.AddListener(text => Debounce(ref userSearchRoutine, () => _ = SearchUsersAsync()));
            userSearch.onValidateInput = (text, index, c) => char.IsLetterOrDigit(c) || c == '_' || c == '@' ? c : '\0';

            conversationPanel.Closed += () => _ = LoadChatsAsync();
            conversationPanel.ProfileRequested += OpenProfile;
            conversationPanel.ReportUserRequested += OpenReportUser;
            conversationPanel.ReportMessageRequested += OpenReportMessage;
            conversationPanel.BlockRequested += ConfirmBlock;
            conversationPanel.Toast += message => Toast(message, ToastView.Kind.Error);

            profilePanel.PrimaryClicked += user => _ = PrimaryActionAsync(user, null);
            profilePanel.SecondaryClicked += user => _ = SecondaryActionAsync(user, null);
            profilePanel.RemoveFriendClicked += ConfirmRemove;
            profilePanel.ReportClicked += OpenReportUser;
            profilePanel.BlockClicked += ConfirmBlock;
            profilePanel.CountsClicked += OpenFollowList;
            if (followListPanel != null)
            {
                followListPanel.UserSelected += OpenFollowListUser;
                followListPanel.Toast += message => Toast(message, ToastView.Kind.Info);
                followListPanel.RelationshipChanged += changedUserId => Debounce(ref discoverRefreshRoutine, () => _ = LoadDiscoverAsync());
                followListPanel.gameObject.SetActive(false);
            }

            settingsPanel.Saved += OnSettingsSaved;
            settingsPanel.UnblockRequested += card => _ = PrimaryActionAsync(card.User, card);

            foreach (var panel in new[] { conversationPanel.gameObject, profilePanel.gameObject, settingsPanel.gameObject,
                         reportPanel.gameObject, confirmPanel.gameObject, pickerPanel })
                panel.SetActive(false);
        }

        private async void Start()
        {
            var auth = AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;

            var client = SupabaseClient.Shared;
            myUserId = client?.Auth.CurrentSession?.userId;
            signedOutState.SetActive(myUserId == null);
            if (myUserId == null)
            {
                SetConnection(RealtimeState.Offline);
                return;
            }

            repository = new CommunityRepository(client.Database);
            profiles = new UserProfileRepository(client.Database, client.Settings.ProfilesTable);
            conversationPanel.Initialize(repository, myUserId);
            settingsPanel.Initialize(profiles, repository, myUserId, userCardPrefab);
            RelationshipCache.UseAccount(myUserId);
            if (followListPanel != null) followListPanel.Init(repository);

            live = CommunityLive.EnsureStarted();
            if (live != null)
            {
                live.StateChanged += SetConnection;
                live.MessageReceived += OnLiveMessage;
                live.MessageUpdated += OnLiveMessage;
                live.ReadMarkerChanged += OnReadMarker;
                live.Resynced += OnResynced;
                SetConnection(live.State);
            }

            SelectTab(false);
            _ = LoadReportCategoriesAsync();
            await CheckUsernameAsync();
            if (this == null) return;
            _ = LoadChatsAsync();
            _ = LoadDiscoverAsync();
            ConsumeNavigation();
        }

        private void ConsumeNavigation()
        {
            if (repository == null || !Notifications.CommunityNavigation.TryConsume(out var target, out _, out var userId, out var messageId)) return;
            if (target == Notifications.CommunityNavigation.Target.Chat && !string.IsNullOrEmpty(userId))
            {
                SelectTab(false);
                conversationPanel.Open(new CommunityUser { user_id = userId }, messageId);
                conversationPanel.transform.SetAsLastSibling();
            }
            else if (target == Notifications.CommunityNavigation.Target.Discover || target == Notifications.CommunityNavigation.Target.Profile)
            {
                if (conversationPanel.IsOpen) conversationPanel.Close();
                SelectTab(true);
                if (target == Notifications.CommunityNavigation.Target.Profile && !string.IsNullOrEmpty(userId) && userId != myUserId)
                {
                    if (followListPanel != null && followListPanel.IsOpen) followListPanel.Close();
                    _ = OpenProfileByIdAsync(userId);
                }
            }
        }

        private void OnDestroy()
        {
            if (live == null) return;
            live.StateChanged -= SetConnection;
            live.MessageReceived -= OnLiveMessage;
            live.MessageUpdated -= OnLiveMessage;
            live.ReadMarkerChanged -= OnReadMarker;
            live.Resynced -= OnResynced;
        }

        public void OnScreenShown(bool firstTime)
        {
            if (firstTime || repository == null) return;
            _ = LoadChatsAsync();
            _ = LoadDiscoverAsync();
            ConsumeNavigation();
        }

        public bool HandleBack()
        {
            if (confirmPanel.IsOpen) confirmPanel.Close();
            else if (reportPanel.IsOpen) reportPanel.Close();
            else if (followListPanel != null && followListPanel.IsOpen && IsAbove(followListPanel.transform, profilePanel)) followListPanel.Close();
            else if (profilePanel.IsOpen) profilePanel.Close();
            else if (followListPanel != null && followListPanel.IsOpen) followListPanel.Close();
            else if (settingsPanel.IsOpen) settingsPanel.Close();
            else if (pickerPanel.activeSelf) pickerPanel.SetActive(false);
            else if (conversationPanel.IsOpen) conversationPanel.Close();
            else return false;
            return true;
        }

        private void GoBack()
        {
            if (HandleBack()) return;
            if (SceneTransition.CanPop) SceneTransition.Pop();
            else SceneTransition.LoadScene(SceneNames.Roadmap);
        }

        private void SelectTab(bool discover)
        {
            discoverSelected = discover;
            chatsPage.SetActive(!discover);
            discoverPage.SetActive(discover);
            chatsTabBackground.color = discover ? tabNormal : tabSelected;
            discoverTabBackground.color = discover ? tabSelected : tabNormal;
            chatsTabLabel.color = discover ? tabTextNormal : tabTextSelected;
            discoverTabLabel.color = discover ? tabTextSelected : tabTextNormal;
        }

        private void SetConnection(RealtimeState state)
        {
            switch (state)
            {
                case RealtimeState.Live:
                    connectionDot.color = liveColor;
                    connectionLabel.text = "Live";
                    break;
                case RealtimeState.Offline:
                    connectionDot.color = offlineColor;
                    connectionLabel.text = "Offline";
                    break;
                default:
                    connectionDot.color = connectingColor;
                    connectionLabel.text = state == RealtimeState.Reconnecting ? "Reconnecting…" : "Connecting…";
                    break;
            }
        }

        private void UpdateBadges(int unreadMessages)
        {
            chatsBadge.SetActive(unreadMessages > 0);
            chatsBadgeLabel.text = unreadMessages > 99 ? "99+" : unreadMessages.ToString();
            int requests = overview?.incoming?.Length ?? 0;
            discoverBadge.SetActive(requests > 0);
            discoverBadgeLabel.text = requests > 99 ? "99+" : requests.ToString();
        }

        private async Task CheckUsernameAsync()
        {
            var row = await profiles.GetAsync(myUserId);
            if (this == null) return;
            hasUsername = row.Success && row.Value != null && !string.IsNullOrEmpty(row.Value.username);
            usernameBanner.SetActive(!hasUsername);
        }

        private void OnSettingsSaved(ProfileRow row)
        {
            hasUsername = !string.IsNullOrEmpty(row.username);
            usernameBanner.SetActive(!hasUsername);
            Toast("Community profile saved.", ToastView.Kind.Success);
            _ = LoadDiscoverAsync();
        }

        private async Task LoadReportCategoriesAsync()
        {
            var result = await repository.GetReportCategoriesAsync();
            if (this != null && result.Success && result.Value.items != null) reportPanel.SetCategories(result.Value.items);
        }

        private void OpenSettings(bool focusUsername)
        {
            if (repository == null) return;
            settingsPanel.Show(overview?.blocked, focusUsername);
        }

        private async Task LoadChatsAsync()
        {
            if (repository == null) return;
            int version = ++chatsVersion;
            bool firstLoad = rows.Count == 0;
            if (firstLoad) ShowChatsState(loading: true);

            var result = await repository.ListConversationsAsync(chatSearch.text);
            if (this == null || version != chatsVersion) return;
            if (!result.Success)
            {
                if (firstLoad) ShowChatsState(error: CommunityText.Error(result.Error));
                else Toast(CommunityText.Error(result.Error), ToastView.Kind.Error);
                return;
            }

            var items = result.Value.items ?? Array.Empty<ConversationSummary>();
            var now = DateTimeOffset.UtcNow;
            int unread = 0;
            for (int i = 0; i < items.Length; i++)
            {
                if (i >= rows.Count)
                {
                    var row = Instantiate(conversationRowPrefab, conversationsRoot);
                    row.name = "ConversationRow";
                    row.Clicked += r => conversationPanel.Open(r.Summary);
                    Theming.ThemeManager.ApplyTo(row.gameObject);
                    rows.Add(row);
                }
                rows[i].gameObject.SetActive(true);
                rows[i].Bind(items[i], myUserId, now);
                unread += items[i].unread;
                if (items[i].last_message != null) live?.NoteSeen(items[i].last_message.created_at);
            }
            for (int i = items.Length; i < rows.Count; i++) rows[i].gameObject.SetActive(false);

            bool searching = !string.IsNullOrWhiteSpace(chatSearch.text);
            ShowChatsState(empty: items.Length == 0);
            chatsEmptyLabel.text = searching ? "No chats match your search." : "No chats yet.\nFollow each other in Discover to become friends, then say hi!";
            chatsEmptyButton.gameObject.SetActive(!searching);
            if (!searching) UpdateBadges(unread);
        }

        private void ShowChatsState(bool loading = false, string error = null, bool empty = false)
        {
            chatsLoading.SetActive(loading);
            chatsError.SetActive(error != null);
            if (error != null) chatsErrorLabel.text = error;
            chatsEmpty.SetActive(empty && !loading && error == null);
        }

        private void OnLiveMessage(ChatMessageDto message)
        {
            if (refreshChatsRoutine != null) StopCoroutine(refreshChatsRoutine);
            refreshChatsRoutine = StartCoroutine(RefreshChatsSoon());
        }

        private void OnReadMarker(string conversationId, string userId, string lastReadAt)
        {
            if (userId == myUserId) OnLiveMessage(null);
        }

        private void OnResynced()
        {
            _ = LoadChatsAsync();
            _ = LoadDiscoverAsync();
        }

        private IEnumerator RefreshChatsSoon()
        {
            yield return new WaitForSecondsRealtime(0.4f);
            refreshChatsRoutine = null;
            _ = LoadChatsAsync();
        }

        private void OpenPicker()
        {
            pickerPanel.SetActive(true);
            pickerPanel.transform.SetAsLastSibling();
            var friends = overview?.friends ?? Array.Empty<CommunityUser>();
            Fill(pickerRoot, friends, null, true);
            pickerEmpty.gameObject.SetActive(friends.Length == 0);
        }

        private async Task LoadDiscoverAsync()
        {
            if (repository == null) return;
            int version = ++discoverVersion;
            bool firstLoad = overview == null;
            if (firstLoad) ShowDiscoverState(loading: true);

            if (!suggestionsLoaded) _ = LoadSuggestionsAsync(false);
            var overviewResult = await repository.GetFriendsOverviewAsync();
            if (this == null || version != discoverVersion) return;

            if (!overviewResult.Success)
            {
                if (firstLoad) ShowDiscoverState(error: CommunityText.Error(overviewResult.Error));
                else Toast(CommunityText.Error(overviewResult.Error), ToastView.Kind.Error);
                return;
            }
            ShowDiscoverState();
            overview = overviewResult.Value;

            var incoming = overview.incoming ?? Array.Empty<CommunityUser>();
            var outgoing = overview.outgoing ?? Array.Empty<CommunityUser>();
            var friends = overview.friends ?? Array.Empty<CommunityUser>();
            incomingSection.SetActive(incoming.Length > 0);
            Fill(incomingRoot, incoming, null);
            outgoingSection.SetActive(outgoing.Length > 0);
            Fill(outgoingRoot, outgoing, null);
            friendsHeaderLabel.text = friends.Length == 0 ? "Friends" : "Friends (" + friends.Length + ")";
            Fill(friendsRoot, friends, null);
            friendsEmpty.gameObject.SetActive(friends.Length == 0);


            if (settingsPanel.IsOpen) settingsPanel.ShowBlocked(overview.blocked);
            UpdateBadges(CountUnread());
            if (!string.IsNullOrWhiteSpace(userSearch.text)) _ = SearchUsersAsync();
        }

        private async Task LoadSuggestionsAsync(bool refresh)
        {
            if (repository == null || suggestionsBusy) return;
            suggestionsBusy = true;
            int version = ++suggestionsVersion;
            suggestionsLoaded = true;
            if (!refresh) suggestionRound.Clear();
            foreach (var id in VisibleSuggestionIds()) suggestionRound.Add(id);
            if (suggestionsRefreshButton != null) suggestionsRefreshButton.interactable = false;
            SetSuggestionsStatus(refresh ? "Looking for other learners…" : "Finding learners for you…");
            var exclude = refresh ? new List<string>(suggestionRound) : new List<string>();
            var result = await repository.SuggestUsersRefreshAsync(exclude, refresh && suggestionsHasMore ? suggestionsNextOffset : 0);
            if (this == null) return;
            suggestionsBusy = false;
            if (suggestionsRefreshButton != null) suggestionsRefreshButton.interactable = true;
            if (version != suggestionsVersion) return;
            bool haveCards = suggestionsRoot.childCount > 0;
            if (!result.Success)
            {
                if (haveCards) { SetSuggestionsStatus(null); Toast(CommunityText.Error(result.Error), ToastView.Kind.Error); }
                else SetSuggestionsStatus("Couldn't load suggestions. Tap Refresh to try again.");
                return;
            }
            var items = result.Value.items ?? Array.Empty<CommunityUser>();
            suggestionsHasMore = result.Value.has_more;
            suggestionsNextOffset = result.Value.next_offset;
            if (items.Length == 0)
            {
                if (refresh && haveCards)
                {
                    suggestionRound.Clear();
                    foreach (var id in VisibleSuggestionIds()) suggestionRound.Add(id);
                    SetSuggestionsStatus("No other suggestions right now. You've seen everyone who matches.");
                }
                else SetSuggestionsStatus("No suggestions right now. Check back later.");
                return;
            }
            for (int i = suggestionsRoot.childCount - 1; i >= 0; i--) Destroy(suggestionsRoot.GetChild(i).gameObject);
            var added = new HashSet<string>(StringComparer.Ordinal);
            foreach (var user in items)
            {
                if (user == null || string.IsNullOrEmpty(user.user_id) || user.user_id == myUserId || !added.Add(user.user_id)) continue;
                suggestionRound.Add(user.user_id);
                var card = Instantiate(userCardPrefab, suggestionsRoot);
                card.name = "SuggestionCard";
                card.BindSuggestion(user);
                card.Opened += c => OpenProfile(c.User);
                card.PrimaryClicked += c => _ = PrimaryActionAsync(c.User, c);
                card.SecondaryClicked += c => _ = SecondaryActionAsync(c.User, c);
                Theming.ThemeManager.ApplyTo(card.gameObject);
            }
            SetSuggestionsStatus(null);
        }

        private IEnumerable<string> VisibleSuggestionIds()
        {
            for (int i = 0; i < suggestionsRoot.childCount; i++)
            {
                var card = suggestionsRoot.GetChild(i).GetComponent<UserCardView>();
                if (card != null && card.User != null && !string.IsNullOrEmpty(card.User.user_id)) yield return card.User.user_id;
            }
        }

        private void RemoveSuggestionCard(string userId)
        {
            for (int i = suggestionsRoot.childCount - 1; i >= 0; i--)
            {
                var card = suggestionsRoot.GetChild(i).GetComponent<UserCardView>();
                if (card == null || card.User?.user_id != userId) continue;
                card.transform.SetParent(null);
                Destroy(card.gameObject);
            }
            if (suggestionsLoaded && suggestionsRoot.childCount == 0) SetSuggestionsStatus("No more suggestions here. Tap Refresh to see others.");
        }

        private void SetSuggestionsStatus(string text)
        {
            suggestionsEmpty.gameObject.SetActive(text != null);
            if (text != null) suggestionsEmpty.text = text;
        }

        private async Task SendSuggestedRequestAsync(CommunityUser user, UserCardView card)
        {
            if (!hasUsername)
            {
                Toast("Create a username first so friends can find you.", ToastView.Kind.Info);
                OpenSettings(true);
                return;
            }
            card.SetBusy(true);
            var result = await repository.FollowAsync(user.user_id);
            if (this == null) return;
            if (card != null) card.SetBusy(false);
            if (!result.Success)
            {
                Toast(CommunityText.Error(result.Error), ToastView.Kind.Error);
                return;
            }
            Apply(user, result.Value);
            if (result.Value.is_friend)
            {
                Toast(Loc.T("You and {0} are now friends!", user.Handle), ToastView.Kind.Success);
                if (card != null) Destroy(card.gameObject);
            }
            else
            {
                if (card != null) card.BindSuggestion(user);
                Toast(Loc.T("You're following {0}.", user.Handle), ToastView.Kind.Success);
            }
            _ = LoadDiscoverAsync();
        }

        private async Task DismissSuggestionAsync(CommunityUser user, UserCardView card)
        {
            card.SetBusy(true);
            var result = await repository.DismissSuggestionAsync(user.user_id);
            if (this == null) return;
            if (!result.Success)
            {
                if (card != null) card.SetBusy(false);
                Toast(CommunityText.Error(result.Error), ToastView.Kind.Error);
                return;
            }
            if (card != null)
            {
                card.transform.SetParent(null);
                Destroy(card.gameObject);
            }
            if (suggestionsRoot.childCount == 0) SetSuggestionsStatus("No more suggestions here. Tap Refresh to see others.");
        }

        private int CountUnread()
        {
            int total = 0;
            foreach (var row in rows) if (row.gameObject.activeSelf && row.Summary != null) total += row.Summary.unread;
            return total;
        }

        private void ShowDiscoverState(bool loading = false, string error = null)
        {
            discoverLoading.SetActive(loading);
            discoverError.SetActive(error != null);
            if (error != null) discoverErrorLabel.text = error;
        }

        private async Task SearchUsersAsync()
        {
            if (repository == null) return;
            int version = ++searchVersion;
            string query = (userSearch.text ?? string.Empty).Trim().TrimStart('@');
            if (query.Length == 0)
            {
                searchSection.SetActive(false);
                return;
            }
            searchSection.SetActive(true);
            if (query.Length < 2)
            {
                Fill(searchRoot, Array.Empty<CommunityUser>(), null);
                searchHint.text = "Type at least 2 characters.";
                searchHint.gameObject.SetActive(true);
                return;
            }

            searchHint.text = "Searching…";
            searchHint.gameObject.SetActive(true);
            var result = await repository.SearchUsersAsync(query);
            if (this == null || version != searchVersion) return;
            if (!result.Success)
            {
                searchHint.text = CommunityText.Error(result.Error);
                return;
            }
            var items = result.Value.items ?? Array.Empty<CommunityUser>();
            Fill(searchRoot, items, null);
            searchHint.gameObject.SetActive(items.Length == 0);
            searchHint.text = "No learners found. Some learners can only be found by their exact username.";
        }

        private void Fill(RectTransform root, IReadOnlyList<CommunityUser> users, string detail, bool chatPicker = false)
        {
            for (int i = root.childCount - 1; i >= 0; i--) Destroy(root.GetChild(i).gameObject);
            var added = new HashSet<string>(StringComparer.Ordinal);
            foreach (var user in users)
            {
                if (user == null || string.IsNullOrEmpty(user.user_id) || !added.Add(user.user_id)) continue;
                var card = Instantiate(userCardPrefab, root);
                card.name = "UserCard";
                if (chatPicker) card.BindChat(user);
                else card.Bind(user, detail);
                card.Opened += c => OpenProfile(c.User);
                if (chatPicker) card.PrimaryClicked += c => OpenChat(c.User);
                else card.PrimaryClicked += c => _ = PrimaryActionAsync(c.User, c);
                card.SecondaryClicked += c => _ = SecondaryActionAsync(c.User, c);
                Theming.ThemeManager.ApplyTo(card.gameObject);
            }
        }

        private void OpenChat(CommunityUser user)
        {
            if (user == null) return;
            if (!CommunityText.CanMessage(user))
            {
                Toast(CommunityText.MessageNotice(user), ToastView.Kind.Info);
                return;
            }
            profilePanel.Close();
            pickerPanel.SetActive(false);
            if (followListPanel != null && followListPanel.IsOpen) followListPanel.Close();
            conversationPanel.Open(user);
            conversationPanel.transform.SetAsLastSibling();
        }

        private void OpenProfile(CommunityUser user)
        {
            if (user == null) return;
            profilePanel.Show(user);
            _ = RefreshProfileAsync(user.user_id);
        }

        private async Task OpenProfileByIdAsync(string userId)
        {
            profilePanel.ShowLoading(userId);
            var result = await repository.GetProfileAsync(userId);
            if (this == null || !profilePanel.IsOpen || profilePanel.User?.user_id != userId) return;
            if (result.Success && result.Value.user != null)
            {
                profilePanel.Bind(result.Value.user);
                return;
            }
            profilePanel.Close();
            Toast(result.Success || result.Error.Code == "not_found" ? "This user isn't available." : CommunityText.Error(result.Error), ToastView.Kind.Info);
        }

        private void OpenFollowList(string userId, string kind)
        {
            if (followListPanel == null || string.IsNullOrEmpty(userId)) return;
            followListPanel.Show(userId, kind);
        }

        private void OpenFollowListUser(FollowListItem item)
        {
            if (item == null) return;
            OpenProfile(new CommunityUser
            {
                user_id = item.user_id, username = item.username, display_name = item.display_name, avatar_path = item.avatar_path,
                i_follow = item.i_follow, follows_me = item.follows_me, is_friend = item.is_friend,
                relation = item.is_self ? Relation.Self : item.is_friend ? Relation.Friend : item.i_follow ? Relation.Outgoing
                    : item.follows_me ? Relation.Incoming : Relation.None,
            });
        }

        private static bool IsAbove(Transform panel, UserProfilePanel other) =>
            !other.IsOpen || panel.GetSiblingIndex() > other.transform.GetSiblingIndex();

        private async Task RefreshProfileAsync(string userId)
        {
            var result = await repository.GetProfileAsync(userId);
            if (this == null || !profilePanel.IsOpen || profilePanel.User?.user_id != userId) return;
            if (result.Success) profilePanel.Bind(result.Value.user);
            else if (result.Error.Code == "not_found")
            {
                profilePanel.Close();
                Toast("This user isn't available.", ToastView.Kind.Info);
            }
        }

        private async Task PrimaryActionAsync(CommunityUser user, UserCardView card)
        {
            if (user == null) return;
            if (card != null && card.IsSuggestion)
            {
                if (user.relation == Relation.None || user.relation == Relation.Incoming) await SendSuggestedRequestAsync(user, card);
                return;
            }
            switch (user.relation)
            {
                case Relation.None:
                case Relation.Incoming:
                    if (!hasUsername)
                    {
                        Toast("Create a username first so friends can find you.", ToastView.Kind.Info);
                        OpenSettings(true);
                        return;
                    }
                    await RunAction(card, AsAction(user, repository.FollowAsync(user.user_id)), user,
                        r => r.status == "friends" ? Loc.T("You and {0} are now friends!", user.Handle) : Loc.T("You're following {0}.", user.Handle));
                    break;
                case Relation.Outgoing:
                    await RunAction(card, AsAction(user, repository.UnfollowAsync(user.user_id)), user, _ => Loc.T("You unfollowed {0}.", user.Handle));
                    break;
                case Relation.Friend:
                    ConfirmRemove(user);
                    break;
                case Relation.Blocked:
                    await RunAction(card, repository.UnblockAsync(user.user_id), user, _ => user.Handle + " is unblocked.");
                    break;
            }
        }

        private async Task SecondaryActionAsync(CommunityUser user, UserCardView card)
        {
            if (user == null) return;
            if (card != null && card.IsSuggestion)
            {
                if (user.relation == Relation.None || user.relation == Relation.Incoming) await DismissSuggestionAsync(user, card);
                return;
            }
            if (user.relation == Relation.Friend) OpenChat(user);
        }

        private void ConfirmRemove(CommunityUser user)
        {
            confirmPanel.Show(Loc.T("Unfollow {0}?", user.Handle),
                Loc.T("{0} won't be told. You'll stop being friends and can't message each other until you follow each other again.", user.Handle),
                "Unfollow", () => _ = RunAction(null, AsAction(user, repository.UnfollowAsync(user.user_id)), user, _ => Loc.T("You unfollowed {0}.", user.Handle)));
        }

        private static void Apply(CommunityUser user, RelationshipResult state)
        {
            if (user == null || state == null) return;
            user.i_follow = state.i_follow;
            user.follows_me = state.follows_me;
            user.is_friend = state.is_friend;
            user.relation = state.is_friend ? Relation.Friend : state.i_follow ? Relation.Outgoing : state.follows_me ? Relation.Incoming : Relation.None;
            if (state.counts == null) return;
            user.followers = state.counts.followers;
            user.following = state.counts.following;
            user.friends = state.counts.friends;
        }

        private static async Task<SupabaseResult<ActionResult>> AsAction(CommunityUser user, Task<SupabaseResult<RelationshipResult>> call)
        {
            var result = await call;
            if (!result.Success) return SupabaseResult<ActionResult>.Fail(result.Error);
            Apply(user, result.Value);
            return SupabaseResult<ActionResult>.Ok(new ActionResult { ok = true, status = result.Value.status });
        }

        private void ConfirmBlock(CommunityUser user)
        {
            confirmPanel.Show("Block " + user.Handle + "?",
                "They won't be able to find you, follow you or message you. Following is removed in both directions. You can unblock them later in Community settings.",
                "Block", () => _ = RunAction(null, repository.BlockAsync(user.user_id), user, _ =>
                {
                    RemoveSuggestionCard(user.user_id);
                    return user.Handle + " is blocked.";
                }));
        }

        private void OpenReportUser(CommunityUser user)
        {
            reportPanel.Show("Report " + user.Handle, "Reports are private. Our team reviews them; " + user.Handle + " won't know who reported.",
                false, (reason, details, block, context) => _ = SubmitReportAsync(repository.ReportUserAsync(user.user_id, reason, details, block), user, block));
        }

        private void OpenReportMessage(CommunityUser user, ChatEntry entry)
        {
            string preview = entry.Body.Length > 80 ? entry.Body.Substring(0, 80) + "…" : entry.Body;
            reportPanel.Show("Report message", "\"" + preview + "\" from " + user.Handle,
                true, (reason, details, block, context) => _ = SubmitReportAsync(repository.ReportMessageAsync(entry.Id, reason, details, block, context), user, block));
        }

        private async Task SubmitReportAsync(Task<SupabaseResult<ActionResult>> call, CommunityUser user, bool block)
        {
            reportPanel.SetBusy(true);
            var result = await call;
            if (this == null) return;
            reportPanel.SetBusy(false);
            if (!result.Success)
            {
                reportPanel.ShowError(CommunityText.Error(result.Error));
                return;
            }
            reportPanel.Close();
            Toast(block ? "Thanks. Report sent and " + user.Handle + " is blocked." : "Thanks. Your report was sent.", ToastView.Kind.Success);
            if (!block) return;
            RemoveSuggestionCard(user.user_id);
            await AfterRelationChangedAsync(user.user_id);
        }

        private async Task RunAction(UserCardView card, Task<SupabaseResult<ActionResult>> call, CommunityUser user,
            Func<ActionResult, string> success)
        {
            if (card != null) card.SetBusy(true);
            profilePanel.SetBusy(true);
            var result = await call;
            if (this == null) return;
            if (card != null) card.SetBusy(false);
            profilePanel.SetBusy(false);
            if (!result.Success)
            {
                Toast(CommunityText.Error(result.Error), ToastView.Kind.Error);
                return;
            }
            Toast(success(result.Value), ToastView.Kind.Success);
            await AfterRelationChangedAsync(user.user_id);
        }

        private async Task AfterRelationChangedAsync(string userId)
        {
            _ = LoadDiscoverAsync();
            var profile = await repository.GetProfileAsync(userId);
            if (this == null) return;
            if (profile.Success)
            {
                if (profilePanel.IsOpen && profilePanel.User?.user_id == userId) profilePanel.Bind(profile.Value.user);
                conversationPanel.UpdateOther(profile.Value.user);
            }
            else
            {
                if (profilePanel.IsOpen && profilePanel.User?.user_id == userId) profilePanel.Close();
                if (conversationPanel.IsOpen && conversationPanel.Other?.user_id == userId)
                    conversationPanel.UpdateOther(new CommunityUser
                    {
                        user_id = userId, username = conversationPanel.Other.username, display_name = conversationPanel.Other.display_name,
                        relation = Relation.Blocked, can_message = false,
                    });
            }
            _ = LoadChatsAsync();
        }

        private void Debounce(ref Coroutine routine, Action action)
        {
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(After(0.4f, action));
        }

        private static IEnumerator After(float seconds, Action action)
        {
            yield return new WaitForSecondsRealtime(seconds);
            action();
        }

        private void Toast(string message, ToastView.Kind kind)
        {
            if (toast == null) return;
            toast.transform.SetAsLastSibling();
            toast.Show(message, kind);
        }
    }
}
