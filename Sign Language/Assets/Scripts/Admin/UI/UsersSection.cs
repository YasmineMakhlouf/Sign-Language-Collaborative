using System;
using System.Threading.Tasks;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class UsersSection : AdminSection
    {
        [SerializeField] private TMP_InputField searchInput;
        [SerializeField] private AdminChipGroup statusChips;
        [SerializeField] private AdminChipGroup joinedChips;
        [SerializeField] private RectTransform listRoot;
        [SerializeField] private Button loadMoreButton;
        [SerializeField] private TMP_Text totalLabel;

        [Header("Filters (added by Admin > Apply User Management)")]
        [SerializeField] private Button filtersButton;
        [SerializeField] private TMP_Text filtersButtonLabel;
        [SerializeField] private GameObject filtersRoot;
        [SerializeField] private Button clearFiltersButton;
        [SerializeField] private AdminChipGroup roleChips;
        [SerializeField] private AdminChipGroup activityChips;
        [SerializeField] private GameObject customDatesRoot;
        [SerializeField] private TMP_InputField joinedFromInput;
        [SerializeField] private TMP_InputField joinedToInput;
        [SerializeField] private TMP_InputField xpMinInput;
        [SerializeField] private TMP_InputField xpMaxInput;
        [SerializeField] private TMP_InputField followersMinInput;
        [SerializeField] private TMP_InputField followingMinInput;
        [SerializeField] private TMP_InputField friendsMinInput;
        [SerializeField] private AdminChipGroup sortChips;

        [Header("Pages")]
        [SerializeField] private AdminChipGroup pageSizeChips;
        [SerializeField] private Button previousButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private TMP_Text pageLabel;
        [SerializeField, Range(1, 100)] private int defaultPageSize = 25;

        private AdminUserCache cache => Dashboard.Users;
        private int offset;
        private int total;
        private int shown;
        private int version;
        private bool filtersOpen;

        private bool Paged => previousButton != null && nextButton != null;

        private int PageSize =>
            pageSizeChips != null && int.TryParse(pageSizeChips.Value, out int size) && size > 0 ? Mathf.Clamp(size, 1, 100) : defaultPageSize;

        protected override void OnInitialize()
        {
            OnTyping(searchInput, Refresh);
            statusChips.Changed += _ => Refresh();
            joinedChips.Changed += _ => { UpdateCustomDates(); Refresh(); };
            loadMoreButton.onClick.AddListener(() => _ = LoadAsync(false));
            foreach (var chips in new[] { roleChips, activityChips, sortChips, pageSizeChips })
                if (chips != null) chips.Changed += _ => Refresh();
            foreach (var input in new[] { joinedFromInput, joinedToInput, xpMinInput, xpMaxInput, followersMinInput, followingMinInput, friendsMinInput })
                OnTyping(input, Refresh);
            if (filtersButton != null) filtersButton.onClick.AddListener(() => { filtersOpen = !filtersOpen; UpdateFiltersVisibility(); });
            if (clearFiltersButton != null) clearFiltersButton.onClick.AddListener(ClearFilters);
            if (previousButton != null) previousButton.onClick.AddListener(() => Page(-1));
            if (nextButton != null) nextButton.onClick.AddListener(() => Page(1));
            UpdateCustomDates();
            UpdateFiltersVisibility();
        }

        public override void Refresh() => _ = LoadAsync(true);

        public bool TryGetCached(string userId, out AdminUserRow row) => cache.TryGet(userId, out row);

        private void Page(int direction)
        {
            int next = offset + direction * PageSize;
            if (next < 0 || (direction > 0 && next >= total)) return;
            offset = next;
            _ = LoadAsync(false);
        }

        private AdminUserFilters ReadFilters()
        {
            var filters = new AdminUserFilters
            {
                Search = searchInput != null ? searchInput.text : null,
                Status = statusChips.Value ?? "all",
                Role = roleChips != null ? roleChips.Value ?? "all" : "all",
                Joined = joinedChips.Value ?? "all",
                JoinedFrom = joinedFromInput != null ? joinedFromInput.text : null,
                JoinedTo = joinedToInput != null ? joinedToInput.text : null,
                Activity = activityChips != null ? activityChips.Value ?? "all" : "all",
                XpMin = AdminUserFilters.ParseLong(xpMinInput != null ? xpMinInput.text : null),
                XpMax = AdminUserFilters.ParseLong(xpMaxInput != null ? xpMaxInput.text : null),
                FollowersMin = AdminUserFilters.ParseInt(followersMinInput != null ? followersMinInput.text : null),
                FollowingMin = AdminUserFilters.ParseInt(followingMinInput != null ? followingMinInput.text : null),
                FriendsMin = AdminUserFilters.ParseInt(friendsMinInput != null ? friendsMinInput.text : null),
            };
            filters.ApplyLegacyValues(DateTime.Now.Date);
            return filters;
        }

        private async Task LoadAsync(bool reset)
        {
            int v = ++version;
            if (reset) offset = 0;
            UpdateSearchPlaceholder();
            bool append = !Paged && !reset;
            var filters = ReadFilters();
            UpdateFilterBadge(filters);
            string invalid = filters.Validate();
            if (invalid != null)
            {
                ShowLoading(false);
                Clear(listRoot);
                ShowState(invalid);
                total = shown = 0;
                UpdateFooter();
                return;
            }

            ShowLoading(true);
            ShowState(null);
            SetPagerInteractable(false);
            cache.UseAccount(Dashboard.MyUserId);
            var result = await Repo.ListUsersAsync(filters, sortChips != null ? sortChips.Value : null, PageSize, offset);
            if (this == null || v != version) return;
            ShowLoading(false);
            if (!append) Clear(listRoot);
            if (!result.Success)
            {
                ShowState(AdminText.Error(result.Error));
                SetPagerInteractable(true);
                return;
            }
            var items = result.Value.items ?? Array.Empty<AdminUserRow>();
            foreach (var u in items) AddRow(u);
            total = result.Value.total;
            shown = append ? shown + items.Length : items.Length;
            if (append) offset += items.Length;
            UpdateFooter();
            if (total == 0) ShowState("No users match these filters.");
            else if (items.Length == 0) ShowState("No more users on this page. Go back a page.");
        }

        private void AddRow(AdminUserRow u)
        {
            cache.Put(u);
            string subtitle = (string.IsNullOrEmpty(u.display_name) ? "" : u.display_name + "  ·  ") +
                              "Joined " + AdminText.Date(u.created_at) + "  ·  Active " + AdminText.Date(u.last_activity) +
                              (string.IsNullOrEmpty(u.email) ? "" : "\n" + u.email);
            string meta = AdminText.Role(u.role) + " · " + u.xp + " XP · " +
                          Loc.T("{0} followers · {1} following · {2} friends", u.followers, u.following, u.friends) +
                          (u.violations > 0 ? " · " + u.violations + " violations" : "") +
                          (u.reports_against > 0 ? " · " + u.reports_against + " reports" : "");
            var row = Row(listRoot, u.Label, subtitle, meta, AdminText.AccountStatus(u.status), AdminDashboardController.StatusColor(u.status),
                r => Dashboard.OpenUser((string)r.Tag));
            row.Tag = u.user_id;
        }

        private void UpdateFooter()
        {
            totalLabel.text = total + (total == 1 ? " user" : " users");
            if (Paged)
            {
                loadMoreButton.gameObject.SetActive(false);
                int size = PageSize;
                int pages = Math.Max(1, (total + size - 1) / size);
                int page = Math.Min(pages, offset / size + 1);
                if (pageLabel != null)
                    pageLabel.text = total == 0 ? string.Empty
                        : Loc.T("Page {0} of {1} · {2}–{3} of {4}", page, pages, offset + 1, offset + shown, total);
                SetPagerInteractable(true);
            }
            else loadMoreButton.gameObject.SetActive(shown < total);
        }

        private void SetPagerInteractable(bool on)
        {
            if (!Paged) return;
            previousButton.interactable = on && offset > 0;
            nextButton.interactable = on && offset + PageSize < total;
        }

        private const string StaffSearchHint = "Search username, display name or exact user ID";
        private const string OwnerSearchHint = "Search username, display name, email or exact user ID";

        private void UpdateSearchPlaceholder()
        {
            if (searchInput == null || !(searchInput.placeholder is TMP_Text placeholder)) return;
            string current = placeholder.text;
            if (current != StaffSearchHint && current != OwnerSearchHint && current != Loc.T(StaffSearchHint) && current != Loc.T(OwnerSearchHint)) return;
            placeholder.text = Dashboard != null && Dashboard.IsOwner ? OwnerSearchHint : StaffSearchHint;
        }

        private void UpdateCustomDates()
        {
            if (customDatesRoot != null) customDatesRoot.SetActive(joinedChips.Value == "custom");
        }

        private void UpdateFiltersVisibility()
        {
            if (filtersRoot != null) filtersRoot.SetActive(filtersOpen);
        }

        private void UpdateFilterBadge(AdminUserFilters filters)
        {
            if (filtersButtonLabel == null) return;
            int count = filters.ActiveCount;
            filtersButtonLabel.text = count == 0 ? Loc.T("Filters") : Loc.T("Filters ({0})", count);
        }

        private void ClearFilters()
        {
            foreach (var input in new[] { searchInput, joinedFromInput, joinedToInput, xpMinInput, xpMaxInput, followersMinInput, followingMinInput, friendsMinInput })
                if (input != null) input.SetTextWithoutNotify(string.Empty);
            statusChips.Select("all");
            joinedChips.Select("all");
            joinedChips.Select("0");
            foreach (var chips in new[] { roleChips, activityChips })
                if (chips != null) chips.Select("all");
            if (sortChips != null) sortChips.Select("joined_desc");
            UpdateCustomDates();
            Refresh();
        }
    }
}
