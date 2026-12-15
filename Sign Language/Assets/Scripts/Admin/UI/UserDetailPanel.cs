using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Community;
using SawtakBeidak.Community.UI;
using SawtakBeidak.Profile.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class UserDetailPanel : MonoBehaviour
    {
        [SerializeField] private Button closeButton;
        [SerializeField] private AvatarView avatar;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private TMP_Text handleLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Image statusBadge;
        [SerializeField] private RectTransform contentRoot;
        [SerializeField] private GameObject loadingIndicator;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private Button warnButton;
        [SerializeField] private Button reactivateButton;
        [SerializeField] private Button deleteButton;
        [SerializeField] private TMP_Text protectedNote;

        private AdminDashboardController dashboard;
        private string userId;
        private UserDetailResult data;
        private int version;
        private string relationsKind;
        private int relationsTotal;
        private int relationsNext;
        private bool relationsMore;
        private bool relationsLoading;
        private string relationsError;
        private readonly List<FollowListItem> relations = new List<FollowListItem>();
        private readonly HashSet<string> relationIds = new HashSet<string>(StringComparer.Ordinal);
        private const int RelationsPage = 20;

        public bool IsOpen => gameObject.activeSelf;

        public void Initialize(AdminDashboardController owner)
        {
            dashboard = owner;
            closeButton.onClick.AddListener(Close);
            warnButton.onClick.AddListener(() => { if (data != null) AdminActions.Moderate(dashboard, userId, Label(), null, data.user.status, Reload); });
            reactivateButton.onClick.AddListener(() => { if (data != null) AdminActions.Reactivate(dashboard, userId, Label(), Reload); });
            deleteButton.onClick.AddListener(() => { if (data != null) AdminActions.Delete(dashboard, userId, data.user.username, Close); });
        }

        public void Show(string id, AdminUserRow cached = null)
        {
            userId = id;
            data = null;
            ResetRelations(null);
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            if (cached != null && cached.user_id == id) BindHeader(cached.display_name, cached.username ?? string.Empty, cached.role, cached.status, null, cached.avatar_path);
            else BindHeader(null, null, null, null, null, null);
            for (int i = contentRoot.childCount - 1; i >= 0; i--) Destroy(contentRoot.GetChild(i).gameObject);
            warnButton.gameObject.SetActive(false);
            reactivateButton.gameObject.SetActive(false);
            deleteButton.gameObject.SetActive(false);
            protectedNote.gameObject.SetActive(false);
            Reload();
        }

        private void BindHeader(string displayName, string username, string role, string status, string suspendedUntil, string avatarPath)
        {
            nameLabel.text = string.IsNullOrEmpty(displayName) ? (username == null ? string.Empty : "(no display name)") : displayName;
            handleLabel.text = username == null ? string.Empty
                : (username.Length == 0 ? "(no username)" : "@" + username) + "  ·  " + AdminText.Role(role);
            statusLabel.text = status == null ? string.Empty : AdminText.AccountStatus(status, suspendedUntil);
            statusBadge.color = AdminDashboardController.StatusColor(status ?? "active");
            CommunityAvatars.Show(avatar, avatarPath);
        }

        private void ResetRelations(string kind)
        {
            relationsKind = kind;
            relationsTotal = relationsNext = 0;
            relationsMore = false;
            relationsError = null;
            relations.Clear();
            relationIds.Clear();
        }

        private void ToggleRelations(string kind)
        {
            if (relationsLoading) return;
            if (relationsKind == kind) { ResetRelations(null); Bind(); return; }
            ResetRelations(kind);
            _ = LoadRelationsAsync();
        }

        private async Task LoadRelationsAsync()
        {
            if (relationsKind == null || relationsLoading) return;
            relationsLoading = true;
            string kind = relationsKind, target = userId;
            Bind();
            var result = await dashboard.Repository.GetFollowListAsync(target, kind, null, RelationsPage, relationsNext);
            relationsLoading = false;
            if (this == null || target != userId || kind != relationsKind || data == null) return;
            if (!result.Success) relationsError = AdminText.Error(result.Error);
            else
            {
                foreach (var item in result.Value.items ?? Array.Empty<FollowListItem>())
                    if (item != null && relationIds.Add(item.user_id)) relations.Add(item);
                relationsTotal = result.Value.total;
                relationsMore = result.Value.has_more;
                relationsNext = result.Value.next_offset;
            }
            Bind();
        }

        public void Close() => gameObject.SetActive(false);

        private string Label() => string.IsNullOrEmpty(data?.user?.username) ? "this user" : "@" + data.user.username;

        private void Reload() => _ = LoadAsync();

        private async Task LoadAsync()
        {
            int v = ++version;
            loadingIndicator.SetActive(true);
            errorLabel.text = string.Empty;
            var result = await dashboard.Repository.GetUserAsync(userId);
            if (this == null || v != version) return;
            loadingIndicator.SetActive(false);
            if (!result.Success)
            {
                errorLabel.text = AdminText.Error(result.Error);
                return;
            }
            data = result.Value;
            Bind();
        }

        private void Bind()
        {
            if (data == null) return;
            var u = data.user;
            BindHeader(u.display_name, u.username ?? string.Empty, u.role, u.status, u.suspended_until, u.avatar_path);
            dashboard.Users.UpdateStatus(u.user_id, u.status);

            for (int i = contentRoot.childCount - 1; i >= 0; i--) Destroy(contentRoot.GetChild(i).gameObject);

            var account = new StringBuilder();
            if (!string.IsNullOrEmpty(u.email)) account.AppendLine("Email: " + u.email + (u.email_confirmed ? "" : " (not confirmed)"));
            account.AppendLine("User id: " + u.user_id);
            account.AppendLine("Registered: " + AdminText.Time(u.created_at));
            account.AppendLine("Last sign-in: " + AdminText.Time(u.last_sign_in_at));
            account.AppendLine("Last activity: " + AdminText.Time(u.last_activity));
            if (!string.IsNullOrEmpty(u.age_group)) account.AppendLine("Age group: " + u.age_group);
            account.Append("Profile: " + (u.is_public ? "searchable" : "private"));
            if (!string.IsNullOrEmpty(u.bio)) account.Append("\nBio: " + u.bio);
            Add("Account", account.ToString());

            if (u.status != "active")
                Add("Current restriction", AdminText.AccountStatus(u.status, u.suspended_until) + "\nReason: " + u.status_reason, true);

            var l = data.learning;
            Add("Learning progress",
                $"Lessons completed: {l.lessons_completed}" + (l.lessons_published > 0 ? $" of {l.lessons_published}" : "") +
                $"\nLesson sessions: {l.sessions} ({l.sessions_completed} completed)\n" +
                $"Games played: {l.games_played} ({l.games_completed} completed)\nMissing Letter levels: {l.missing_letter_levels}\n" +
                $"XP: {l.xp_total}\nStreak: {l.current_streak} (best {l.longest_streak})\n" +
                $"Last learning day: {(string.IsNullOrEmpty(l.last_learning_day) ? "never" : l.last_learning_day)}\nLast lesson: {AdminText.Time(l.last_lesson_at)}");

            var c = data.community;
            Add("Community (counts only)",
                $"Followers: {c.followers}\nFollowing: {c.following}\nFriends (follow each other): {c.friends}\n" +
                $"Conversations: {c.conversations}\nMessages sent: {c.messages_sent}\n" +
                $"Reports submitted: {c.reports_submitted}\nReports against: {c.reports_against}\nBlocked by: {c.blocked_by} users");
            AddRelations(c);

            if (data.history == null || data.history.Length == 0) Add("Moderation history", "No moderation actions.");
            else
                foreach (var h in data.history)
                    Add(AdminText.Action(h.action) + "  ·  " + AdminText.Time(h.created_at) + "  ·  by @" + (h.actor ?? "?"),
                        h.reason + (string.IsNullOrEmpty(h.expires_at) ? "" : "\nUntil " + AdminText.Time(h.expires_at)) +
                        (h.action == "warn" ? (string.IsNullOrEmpty(h.acknowledged_at) ? "\nNot yet seen by the user" : "\nSeen " + AdminText.Time(h.acknowledged_at)) : ""),
                        h.action == "ban" || h.action == "suspend");

            if (data.appeals != null)
                foreach (var a in data.appeals)
                    Add("Appeal (" + a.status + ")  ·  " + AdminText.Time(a.created_at), a.message +
                        (string.IsNullOrEmpty(a.decision_note) ? "" : "\nDecision: " + a.decision_note));

            bool isStaff = u.role == "owner" || u.role == "admin";
            bool canModerate = u.user_id != dashboard.MyUserId && u.role != "owner" && (!isStaff || dashboard.IsOwner);
            protectedNote.gameObject.SetActive(!canModerate);
            protectedNote.text = u.user_id == dashboard.MyUserId ? "This is your account." : "Owner and staff accounts are protected.";
            warnButton.gameObject.SetActive(canModerate && (u.status != "banned" || dashboard.IsOwner));
            reactivateButton.gameObject.SetActive(canModerate && u.status != "active" && (u.status != "banned" || dashboard.IsOwner));
            deleteButton.gameObject.SetActive(canModerate && dashboard.IsOwner && !isStaff);
        }

        private void AddRelations(CommunitySummary c)
        {
            var kinds = new[] { (FollowKind.Followers, "Followers", c.followers), (FollowKind.Following, "Following", c.following), (FollowKind.Friends, "Friends", c.friends) };
            foreach (var (kind, title, count) in kinds)
            {
                bool open = relationsKind == kind;
                var row = Instantiate(dashboard.RowPrefab, contentRoot);
                Theming.ThemeManager.ApplyTo(row.gameObject);
                row.Bind(title + " (" + count + ")", open ? "Tap to hide" : "Tap to see the list", null, null, Color.clear, null, true);
                row.Clicked += _ => ToggleRelations(kind);
                if (!open) continue;
                if (relationsError != null) Add(title, relationsError, true);
                else if (relationsLoading && relations.Count == 0) Add(title, "Loading…");
                else if (relations.Count == 0) Add(title, "No one yet.");
                foreach (var item in relations)
                {
                    var person = Instantiate(dashboard.RowPrefab, contentRoot);
                    Theming.ThemeManager.ApplyTo(person.gameObject);
                    string handle = string.IsNullOrEmpty(item.username) ? "(no username)" : "@" + item.username;
                    person.Bind(handle, string.IsNullOrEmpty(item.display_name) ? null : item.display_name,
                        "Since " + AdminText.Date(item.since), AdminText.AccountStatus(item.status ?? "active"),
                        AdminDashboardController.StatusColor(item.status ?? "active"), null, true);
                    string id = item.user_id;
                    person.Clicked += _ => dashboard.OpenUser(id);
                }
                if (relationsMore)
                {
                    var more = Instantiate(dashboard.RowPrefab, contentRoot);
                    Theming.ThemeManager.ApplyTo(more.gameObject);
                    more.Bind(relationsLoading ? "Loading…" : "Show more", Localization.Loc.T("Showing {0} of {1}", relations.Count, relationsTotal), null, null, Color.clear, null, !relationsLoading);
                    if (!relationsLoading) more.Clicked += r => { _ = LoadRelationsAsync(); };
                }
            }
        }

        private void Add(string header, string body, bool highlight = false)
        {
            var card = Instantiate(dashboard.TextCardPrefab, contentRoot);
            Theming.ThemeManager.ApplyTo(card.gameObject);
            card.Set(header, body, highlight);
        }
    }
}
