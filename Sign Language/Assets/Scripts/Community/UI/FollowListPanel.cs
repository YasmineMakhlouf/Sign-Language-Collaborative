using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class FollowListPanel : MonoBehaviour
    {
        [SerializeField] private Button closeButton;
        [SerializeField] private Button backdropButton;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private Button followersTab;
        [SerializeField] private Button followingTab;
        [SerializeField] private Button friendsTab;
        [SerializeField, Tooltip("Optional underline / highlight objects shown under the selected tab, in the order Followers, Following, Friends.")]
        private GameObject[] tabHighlights = new GameObject[3];
        [SerializeField] private TMP_InputField searchInput;
        [SerializeField] private RectTransform listRoot;
        [SerializeField] private FollowRowView rowPrefab;
        [SerializeField] private Button loadMoreButton;
        [SerializeField] private GameObject loadingIndicator;
        [SerializeField] private TMP_Text stateLabel;
        [SerializeField] private TMP_Text totalLabel;
        [SerializeField, Range(5, 100)] private int pageSize = 30;
        [SerializeField] private float searchDelay = 0.4f;
        [SerializeField] private string followersTitle = "Followers";
        [SerializeField] private string followingTitle = "Following";
        [SerializeField] private string friendsTitle = "Friends";
        [SerializeField] private string emptyFollowers = "No followers yet.";
        [SerializeField] private string emptyFollowing = "Not following anyone yet.";
        [SerializeField] private string emptyFriends = "No friends yet. Friends are people who follow each other.";
        [SerializeField] private string emptySearch = "No one matches your search.";
        [SerializeField] private string privateText = "This account is private. Only friends can see these lists.";
        [SerializeField] private string totalFormat = "{0} people";
        [SerializeField] private string totalOne = "1 person";

        private readonly Dictionary<string, FollowRowView> rowsByUserId = new Dictionary<string, FollowRowView>(StringComparer.Ordinal);
        private CommunityRepository repository;
        private string userId;
        private string kind = FollowKind.Followers;
        private int nextOffset;
        private bool hasMore;
        private int requestVersion;
        private Coroutine searchRoutine;

        public bool IsOpen => gameObject.activeSelf;
        public string UserId => userId;

        public event Action<FollowListItem> UserSelected;
        public event Action<string> Toast;
        public event Action<string> RelationshipChanged;

        private void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (backdropButton != null) backdropButton.onClick.AddListener(Close);
            if (followersTab != null) followersTab.onClick.AddListener(() => SwitchKind(FollowKind.Followers));
            if (followingTab != null) followingTab.onClick.AddListener(() => SwitchKind(FollowKind.Following));
            if (friendsTab != null) friendsTab.onClick.AddListener(() => SwitchKind(FollowKind.Friends));
            if (loadMoreButton != null) loadMoreButton.onClick.AddListener(() => _ = LoadAsync(false));
            if (searchInput != null)
            {
                searchInput.onValidateInput = (text, index, c) => char.IsControl(c) ? '\0' : c;
                searchInput.characterLimit = 40;
                searchInput.onValueChanged.AddListener(_ => DebounceSearch());
            }
        }

        private void OnEnable() => RelationshipCache.Changed += OnCacheChanged;

        private void OnDisable()
        {
            RelationshipCache.Changed -= OnCacheChanged;
            if (searchRoutine != null) StopCoroutine(searchRoutine);
            searchRoutine = null;
        }

        public void Init(CommunityRepository repo) => repository = repo;

        public void Show(string targetUserId, string listKind)
        {
            repository ??= CommunityRepository.CreateDefault();
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            userId = targetUserId;
            if (searchInput != null) searchInput.SetTextWithoutNotify(string.Empty);
            SwitchKind(listKind, true);
        }

        public void Close()
        {
            requestVersion++;
            gameObject.SetActive(false);
        }

        private void SwitchKind(string listKind, bool force = false)
        {
            if (!force && listKind == kind) return;
            if (listKind == FollowKind.Friends && (friendsTab == null || !friendsTab.gameObject.activeSelf)) listKind = FollowKind.Followers;
            kind = listKind == FollowKind.Following || listKind == FollowKind.Friends ? listKind : FollowKind.Followers;
            if (titleLabel != null) titleLabel.text = kind == FollowKind.Following ? followingTitle : kind == FollowKind.Friends ? friendsTitle : followersTitle;
            for (int i = 0; i < tabHighlights.Length; i++)
                if (tabHighlights[i] != null) tabHighlights[i].SetActive(i == KindIndex(kind));
            _ = LoadAsync(true);
        }

        private static int KindIndex(string k) => k == FollowKind.Following ? 1 : k == FollowKind.Friends ? 2 : 0;

        private void DebounceSearch()
        {
            if (!isActiveAndEnabled) return;
            if (searchRoutine != null) StopCoroutine(searchRoutine);
            searchRoutine = StartCoroutine(SearchAfterDelay());
        }

        private IEnumerator SearchAfterDelay()
        {
            yield return new WaitForSecondsRealtime(searchDelay);
            searchRoutine = null;
            _ = LoadAsync(true);
        }

        private string Query => searchInput == null ? null : searchInput.text?.Trim().TrimStart('@');

        private async Task LoadAsync(bool reset)
        {
            if (repository == null || string.IsNullOrEmpty(userId)) return;
            int version = ++requestVersion;
            if (reset)
            {
                ClearRows();
                nextOffset = 0;
                hasMore = false;
            }
            SetLoading(true);
            SetState(null);
            string query = Query;
            var result = await repository.GetFollowListAsync(userId, kind, query, pageSize, nextOffset);
            if (this == null || version != requestVersion) return;
            SetLoading(false);
            if (!result.Success)
            {
                hasMore = false;
                UpdateFooter(0);
                SetState(result.Error.Code == "private" ? Localization.Loc.T(privateText) : CommunityText.Error(result.Error));
                return;
            }
            var page = result.Value;
            foreach (var item in page.items ?? Array.Empty<FollowListItem>())
            {
                if (item == null || string.IsNullOrEmpty(item.user_id) || rowsByUserId.ContainsKey(item.user_id)) continue;
                var row = Instantiate(rowPrefab, listRoot);
                row.name = "Row_" + item.user_id;
                row.Bind(item);
                row.Opened += r => UserSelected?.Invoke(r.Item);
                row.FollowClicked += r => _ = ToggleFollowAsync(r);
                rowsByUserId[item.user_id] = row;
                Theming.ThemeManager.ApplyTo(row.gameObject);
            }
            hasMore = page.has_more;
            nextOffset = page.next_offset;
            UpdateFooter(page.total);
            if (rowsByUserId.Count == 0)
                SetState(!string.IsNullOrEmpty(query) ? emptySearch
                    : kind == FollowKind.Following ? emptyFollowing : kind == FollowKind.Friends ? emptyFriends : emptyFollowers);
        }

        private async Task ToggleFollowAsync(FollowRowView row)
        {
            var item = row.Item;
            if (item == null || item.is_self || repository == null) return;
            row.SetBusy(true);
            var result = item.i_follow ? await repository.UnfollowAsync(item.user_id) : await repository.FollowAsync(item.user_id);
            if (this == null || row == null) return;
            row.SetBusy(false);
            if (!result.Success)
            {
                Toast?.Invoke(CommunityText.Error(result.Error));
                return;
            }
            item.i_follow = result.Value.i_follow;
            item.follows_me = result.Value.follows_me;
            item.is_friend = result.Value.is_friend;
            row.Refresh();
            RelationshipChanged?.Invoke(item.user_id);
            if (result.Value.is_friend && result.Value.i_follow)
                Toast?.Invoke(Loc.T("You and {0} are now friends!", item.Handle));
        }

        private void OnCacheChanged(string changedId)
        {
            if (changedId == userId && RelationshipCache.TryGetCounts(changedId, out var counts))
                UpdateFooter(kind == FollowKind.Following ? counts.following : kind == FollowKind.Friends ? counts.friends : counts.followers);
            if (changedId == null || !rowsByUserId.TryGetValue(changedId, out var row) || row == null) return;
            if (!RelationshipCache.TryGet(changedId, out var state)) return;
            row.Item.i_follow = state.IsFollowing;
            row.Item.follows_me = state.FollowsMe;
            row.Item.is_friend = state.IsFriend;
            row.Refresh();
        }

        private void ClearRows()
        {
            foreach (var row in rowsByUserId.Values)
                if (row != null) Destroy(row.gameObject);
            rowsByUserId.Clear();
        }

        private void UpdateFooter(int total)
        {
            if (loadMoreButton != null) loadMoreButton.gameObject.SetActive(hasMore);
            if (totalLabel != null) totalLabel.text = string.IsNullOrEmpty(Query) ? (total == 1 ? totalOne : Loc.T(totalFormat, total)) : string.Empty;
        }

        private void SetLoading(bool loading)
        {
            if (loadingIndicator != null) loadingIndicator.SetActive(loading);
            if (loadMoreButton != null) loadMoreButton.interactable = !loading;
        }

        private void SetState(string text)
        {
            if (stateLabel == null) return;
            stateLabel.gameObject.SetActive(!string.IsNullOrEmpty(text));
            stateLabel.text = text ?? string.Empty;
        }
    }
}
