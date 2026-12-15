using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Community;
using SawtakBeidak.Community.UI;
using SawtakBeidak.Core;
using SawtakBeidak.Supabase;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    public class ProfileScreenController : MonoBehaviour, IScreenShownHandler, IBackHandler
    {
        private enum ScreenState { Loading, Content, Error, SignedOut }

        [Header("Header")]
        [SerializeField] private TMP_Text headerStreakLabel;
        [SerializeField] private Button settingsButton;

        [Header("Profile card")]
        [SerializeField] private AvatarView avatarView;
        [SerializeField] private Button changeAvatarButton;
        [SerializeField] private TMP_Text displayNameLabel;
        [SerializeField] private TMP_Text usernameLabel;
        [SerializeField] private TMP_Text roleLabel;
        [SerializeField] private Button editProfileButton;

        [Header("Bio")]
        [SerializeField] private GameObject bioCard;
        [SerializeField] private TMP_Text bioLabel;
        [SerializeField] private Button editBioButton;

        [Header("Statistics")]
        [SerializeField] private StatItemView streakStat;
        [SerializeField] private StatItemView xpStat;
        [SerializeField] private StatItemView lessonsStat;

        [Header("My Progress")]
        [SerializeField] private TMP_Text progressTitleLabel;
        [SerializeField] private TMP_Text unitsCountLabel;
        [SerializeField] private ProgressBarView unitsProgressBar;
        [SerializeField] private Button progressDetailsButton;

        [Header("Achievements")]
        [SerializeField] private RectTransform achievementsRow;
        [SerializeField] private AchievementCardView achievementCardPrefab;
        [SerializeField] private TMP_Text achievementsEmptyLabel;
        [SerializeField] private Button viewAllButton;
        [SerializeField, Tooltip("Optional: \"3 of 10 · 30%\" (added by Idak Sawtak > Gamification > Apply Patches).")]
        private TMP_Text achievementsSummaryLabel;
        [SerializeField, Min(1)] private int maxAchievementCards = 4;

        [Header("Public profile")]
        [SerializeField] private ToggleSwitch publicSwitch;

        [Header("Sections")]
        [SerializeField, Tooltip("Only shown on your own profile (stats, progress, achievements, public toggle).")]
        private GameObject[] ownProfileOnly;
        [SerializeField, Tooltip("Shown instead when viewing someone else's public profile.")]
        private GameObject otherProfileNotice;

        [Header("States")]
        [SerializeField] private GameObject contentRoot;
        [SerializeField] private GameObject loadingState;
        [SerializeField] private GameObject errorState;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private Button retryButton;
        [SerializeField] private GameObject signedOutState;
        [SerializeField] private TMP_Text signedOutLabel;
        [SerializeField] private GameObject previewBanner;
        [SerializeField] private ToastView toast;

        [Header("Followers")]
        [SerializeField, Tooltip("Followers / Following / Friends counts (added by Community > Apply Followers).")]
        private SocialCountsView socialCounts;
        [SerializeField] private FollowListPanel followListPanel;

        [Header("Panels")]
        [SerializeField] private EditProfilePanel editPanel;
        [SerializeField] private AvatarSelectionPanel avatarPanel;

        [Header("Achievement icons")]
        [SerializeField] private Sprite starIcon;
        [SerializeField] private Sprite flameIcon;
        [SerializeField] private Sprite gemIcon;
        [SerializeField] private Sprite lockIcon;
        [SerializeField] private Color starColor = new Color32(0xFF, 0xC9, 0x4A, 0xFF);
        [SerializeField] private Color flameColor = new Color32(0xFF, 0x8A, 0x3D, 0xFF);
        [SerializeField] private Color gemColor = new Color32(0xB0, 0x7C, 0xFF, 0xFF);

        [Header("Editor preview (signed out, Unity Editor only)")]
        [SerializeField] private bool useEditorPreview = true;
        [SerializeField] private ProfilePreviewData preview = new ProfilePreviewData();

        private SupabaseClient client;
        private UserProfileRepository profiles;
        private ProfileStatsRepository statsRepository;
        private AchievementRepository achievementRepository;
        private AvatarService avatarService;

        private string myUserId;
        private string viewedUserId;
        private bool isOwnProfile;
        private bool previewMode;
        private bool loading;
        private int statsVersion = -1;
        private ProfileRow currentRow;

        private void Awake()
        {
            if (settingsButton != null) settingsButton.onClick.AddListener(SettingsNavigation.Open);
            if (editProfileButton != null) editProfileButton.onClick.AddListener(OpenEditPanel);
            if (editBioButton != null) editBioButton.onClick.AddListener(OpenEditPanel);
            if (changeAvatarButton != null) changeAvatarButton.onClick.AddListener(OpenAvatarPanel);
            if (progressDetailsButton != null) progressDetailsButton.onClick.AddListener(() => ProgressPage.DetailedProgressNavigation.Open());
            if (viewAllButton != null) viewAllButton.onClick.AddListener(() => SceneTransition.LoadScene(SceneNames.Progress));
            if (retryButton != null) retryButton.onClick.AddListener(() => _ = LoadAsync());
            if (publicSwitch != null && publicSwitch.transform.parent != null) publicSwitch.transform.parent.gameObject.SetActive(false);

            if (editPanel != null)
            {
                editPanel.SaveRequested += OnSaveProfile;
                editPanel.ChangeAvatarRequested += OpenAvatarPanel;
                editPanel.gameObject.SetActive(false);
            }
            if (avatarPanel != null)
            {
                avatarPanel.AvatarChosen += OnAvatarChosen;
                avatarPanel.gameObject.SetActive(false);
            }
            if (previewBanner != null) previewBanner.SetActive(false);
            if (socialCounts != null) socialCounts.Clicked += OpenFollowList;
            if (followListPanel != null)
            {
                followListPanel.UserSelected += OpenFollowListUser;
                followListPanel.Toast += message => Toast(message, ToastView.Kind.Info);
                followListPanel.gameObject.SetActive(false);
            }
        }

        private void OpenFollowList(string userId, string kind)
        {
            if (followListPanel != null && !previewMode && !string.IsNullOrEmpty(userId)) followListPanel.Show(userId, kind);
        }

        private void OpenFollowListUser(FollowListItem item)
        {
            if (item == null || followListPanel == null) return;
            followListPanel.Close();
            if (item.is_self) ProfileNavigation.OpenOwnProfile();
            else ProfileNavigation.OpenPublicProfile(item.user_id);
        }

        private async Task RefreshSocialAsync()
        {
            if (socialCounts == null || client == null || string.IsNullOrEmpty(viewedUserId)) return;
            string userId = viewedUserId;
            if (RelationshipCache.TryGetCounts(userId, out var cached)) socialCounts.Bind(userId, cached);
            var repository = new CommunityRepository(client.Database);
            var result = await repository.GetSocialCountsAsync(userId);
            if (this == null || userId != viewedUserId) return;
            if (result.Success) socialCounts.Bind(userId, result.Value);
            else if (!RelationshipCache.TryGetCounts(userId, out _)) socialCounts.Bind(null, 0, 0, 0);
        }

        private void Start() => _ = LoadAsync();

        public void OnScreenShown(bool firstTime)
        {
            if (firstTime || loading) return;
            if (previewMode)
            {
                if (ProfileNavigation.ConsumeOpenEditorRequest()) OpenEditPanel();
                return;
            }

            string wanted = ProfileNavigation.ViewedUserId ?? myUserId;
            if (currentRow == null || wanted != viewedUserId)
            {
                _ = LoadAsync();
                return;
            }
            if (ProfileNavigation.ConsumeOpenEditorRequest() && isOwnProfile) OpenEditPanel();
            if (isOwnProfile) _ = RefreshProfileRowAsync();
            _ = RefreshSocialAsync();
            if (isOwnProfile && statsVersion != Core.ProgressEvents.Version) _ = RefreshStatsAsync();
        }

        private async Task RefreshStatsAsync()
        {
            int version = Core.ProgressEvents.Version;
            try
            {
                var statsTask = statsRepository.LoadAsync(myUserId);
                var achievementsTask = achievementRepository.LoadAsync(myUserId);
                await Task.WhenAll(statsTask, achievementsTask);
                if (this == null || loading || !isOwnProfile) return;
                BindStats(statsTask.Result);
                BindAchievements(achievementsTask.Result);
                statsVersion = version;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        public bool HandleBack()
        {
            if (followListPanel != null && followListPanel.IsOpen)
            {
                followListPanel.Close();
                return true;
            }
            if (avatarPanel != null && avatarPanel.gameObject.activeSelf)
            {
                avatarPanel.Close();
                return true;
            }
            if (editPanel != null && editPanel.gameObject.activeSelf)
            {
                editPanel.Close();
                return true;
            }
            return false;
        }

        private async Task RefreshProfileRowAsync()
        {
            if (profiles == null || string.IsNullOrEmpty(viewedUserId)) return;
            try
            {
                var result = await profiles.GetAsync(viewedUserId);
                if (this == null || loading || !result.Success || result.Value == null) return;
                currentRow = result.Value;
                BindProfile(currentRow);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private async Task LoadAsync()
        {
            if (loading) return;
            loading = true;
            previewMode = false;
            if (previewBanner != null) previewBanner.SetActive(false);
            ShowState(ScreenState.Loading);

            try
            {
                client = SupabaseClient.Shared;
                var auth = AuthServices.Current;
                if (client == null || auth == null)
                {
                    ShowSignedOut("Accounts aren't connected yet.");
                    return;
                }

                if (!auth.IsSignedIn) await auth.RestoreSessionAsync();
                if (this == null) return;

                var session = client.Auth.CurrentSession;
                if (session == null)
                {
                    ShowSignedOut("Please log in to see your profile.");
                    return;
                }

                profiles = profiles ?? new UserProfileRepository(client.Database, client.Settings.ProfilesTable);
                statsRepository = statsRepository ?? new ProfileStatsRepository(client.Database);
                achievementRepository = achievementRepository ?? new AchievementRepository(client.Database);
                avatarService = avatarService ?? new AvatarService(client.Storage, client.Settings.AvatarsBucket);

                myUserId = session.userId;
                viewedUserId = ProfileNavigation.ViewedUserId ?? myUserId;
                isOwnProfile = viewedUserId == myUserId;

                var profile = await profiles.GetAsync(viewedUserId);
                if (this == null) return;
                if (!profile.Success)
                {
                    HandleLoadError(profile.Error);
                    return;
                }
                var row = profile.Value;
                if (row == null && !isOwnProfile)
                {
                    var card = await new CommunityRepository(client.Database).GetProfileAsync(viewedUserId);
                    if (this == null) return;
                    var user = card.Success ? card.Value.user : null;
                    if (user != null && user.relation != Relation.Blocked)
                        row = new ProfileRow
                        {
                            id = user.user_id, username = user.username, display_name = user.display_name, avatar_path = user.avatar_path,
                            bio = user.bio, is_public = user.is_public, role = "learner",
                        };
                }
                if (row == null)
                {
                    ShowError(isOwnProfile ? "We couldn't find your profile." : "This profile isn't available.", isOwnProfile);
                    return;
                }

                currentRow = row;
                SetOwnerSections(isOwnProfile);
                BindProfile(currentRow);
                ShowPendingStats();
                ShowState(ScreenState.Content);

                if (ProfileNavigation.ConsumeOpenEditorRequest() && isOwnProfile) OpenEditPanel();

                RelationshipCache.UseAccount(myUserId);
                _ = RefreshSocialAsync();
                var avatarTask = LoadAvatarAsync(currentRow.avatar_path);
                if (isOwnProfile)
                {
                    int version = Core.ProgressEvents.Version;
                    var statsTask = statsRepository.LoadAsync(myUserId);
                    var achievementsTask = achievementRepository.LoadAsync(myUserId);
                    await Task.WhenAll(statsTask, achievementsTask, avatarTask);
                    statsVersion = version;
                    if (this == null) return;
                    BindStats(statsTask.Result);
                    BindAchievements(achievementsTask.Result);
                }
                else
                {
                    var streakTask = statsRepository.LoadCurrentStreakAsync(myUserId);
                    await Task.WhenAll(streakTask, avatarTask);
                    if (this == null) return;
                    SetHeaderStreak(streakTask.Result);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (this != null) ShowError("Something went wrong while loading the profile.", true);
            }
            finally
            {
                loading = false;
            }
        }

        private async Task LoadAvatarAsync(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                avatarView.SetSprite(null);
                return;
            }
            if (AvatarService.TryGetCached(path, out var cached))
            {
                avatarView.SetSprite(cached);
                return;
            }

            avatarView.SetLoading(true);
            var result = await avatarService.LoadAsync(path);
            if (this == null) return;
            avatarView.SetLoading(false);
            if (result.Success) avatarView.SetSprite(result.Value);
            else Debug.LogWarning($"[Profile] Couldn't load avatar: {result.Error}");
        }

        private void HandleLoadError(SupabaseError error)
        {
            switch (error.Kind)
            {
                case SupabaseErrorKind.SessionExpired:
                case SupabaseErrorKind.NotSignedIn:
                    ShowSignedOut("Your session has expired. Please log in again.");
                    break;
                case SupabaseErrorKind.Network:
                    ShowError("Can't reach the server. Check your internet connection and try again.", true);
                    break;
                default:
                    Debug.LogWarning($"[Profile] Couldn't load profile: {error}");
                    ShowError("Couldn't load the profile. Please try again.", true);
                    break;
            }
        }

        private void BindProfile(ProfileRow row)
        {
            displayNameLabel.text = string.IsNullOrWhiteSpace(row.display_name) ? "Learner" : row.display_name;

            bool hasUsername = !string.IsNullOrEmpty(row.username);
            usernameLabel.text = hasUsername ? "@" + row.username : isOwnProfile ? "Add a username" : string.Empty;
            usernameLabel.gameObject.SetActive(hasUsername || isOwnProfile);

            roleLabel.text = Capitalize(string.IsNullOrEmpty(row.role) ? "learner" : row.role);

            bool hasBio = !string.IsNullOrWhiteSpace(row.bio);
            bioLabel.text = hasBio ? row.bio : "Add a short bio to tell others about you.";
            bioLabel.fontStyle = hasBio ? FontStyles.Normal : FontStyles.Italic;
            if (bioCard != null) bioCard.SetActive(hasBio || isOwnProfile);

            if (publicSwitch != null) publicSwitch.SetIsOnWithoutNotify(!row.is_public);
            if (AvatarService.TryGetCached(row.avatar_path, out var cached)) avatarView.SetSprite(cached);
            else if (string.IsNullOrEmpty(row.avatar_path)) avatarView.SetSprite(null);
        }

        private void ShowPendingStats()
        {
            SetHeaderStreak(null, pending: true);
            streakStat.Set("…", "Day Streak");
            xpStat.Set("…", "XP");
            lessonsStat.Set("…", "Lessons");
            unitsCountLabel.text = "…";
            unitsProgressBar.SetProgress(0f);
            ClearAchievements();
            SetAchievementsMessage(null);
        }

        private void BindStats(ProfileStats stats)
        {
            SetHeaderStreak(stats.StreakLoaded ? stats.CurrentStreak : (int?)null);
            streakStat.Set(stats.StreakLoaded ? Format(stats.CurrentStreak) : "–", "Day Streak");
            xpStat.Set(stats.XpLoaded ? Format(stats.TotalXp) : "–", "XP");
            lessonsStat.Set(stats.ProgressLoaded ? Format(stats.CompletedLessons) : "–", "Lessons");

            if (!stats.ProgressLoaded)
            {
                progressTitleLabel.text = "Units Completed";
                unitsCountLabel.text = "–";
                unitsProgressBar.SetProgress(0f);
            }
            else if (stats.TotalUnits == 0)
            {
                progressTitleLabel.text = "No units available yet";
                unitsCountLabel.text = "0 / 0";
                unitsProgressBar.SetProgress(0f);
            }
            else
            {
                progressTitleLabel.text = "Units Completed";
                unitsCountLabel.text = $"{stats.CompletedUnits} / {stats.TotalUnits}";
                unitsProgressBar.SetProgress(stats.CompletedUnits / (float)stats.TotalUnits);
            }
        }

        private void BindAchievements(SupabaseResult<List<AchievementInfo>> result)
        {
            ClearAchievements();
            if (!result.Success)
            {
                Debug.LogWarning($"[Profile] Couldn't load achievements: {result.Error}");
                SetAchievementsMessage("Couldn't load achievements.");
                return;
            }
            if (result.Value.Count == 0)
            {
                SetAchievementsMessage("No achievements yet. They'll appear here as you learn.");
                return;
            }

            SetAchievementsMessage(null);
            if (achievementsSummaryLabel != null) achievementsSummaryLabel.text = AchievementRepository.Summary(result.Value);
            Gamification.AchievementCelebration.CheckSoon();
            for (int i = 0; i < result.Value.Count && i < maxAchievementCards; i++)
            {
                var info = result.Value[i];
                var (icon, color) = IconFor(info);
                AddAchievementCard(info.Title, icon, color, info.Earned);
            }
        }

        private void AddAchievementCard(string title, Sprite icon, Color color, bool earned)
        {
            if (achievementCardPrefab == null || achievementsRow == null) return;
            var card = Instantiate(achievementCardPrefab, achievementsRow);
            card.name = "Achievement_" + title;
            Theming.ThemeManager.ApplyTo(card.gameObject);
            card.Set(title, earned ? icon : lockIcon, color, earned);
        }

        private (Sprite, Color) IconFor(AchievementInfo info)
        {
            var (setIcon, setColor) = Gamification.AchievementIconSet.For(info.IconPath);
            if (setIcon != null) return (setIcon, setColor);
            string code = (info.Code ?? info.Title ?? string.Empty).ToLowerInvariant();
            if (code.Contains("streak")) return (flameIcon, flameColor);
            if (code.Contains("xp")) return (gemIcon, gemColor);
            return (starIcon, starColor);
        }

        private void ClearAchievements()
        {
            if (achievementsRow == null) return;
            for (int i = achievementsRow.childCount - 1; i >= 0; i--) Destroy(achievementsRow.GetChild(i).gameObject);
        }

        private void SetAchievementsMessage(string message)
        {
            if (achievementsEmptyLabel == null) return;
            achievementsEmptyLabel.text = message ?? string.Empty;
            achievementsEmptyLabel.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        private void SetHeaderStreak(int? streak, bool pending = false)
        {
            if (headerStreakLabel != null) headerStreakLabel.text = pending ? "…" : streak.HasValue ? Format(streak.Value) : "–";
        }

        private void SetOwnerSections(bool own)
        {
            if (ownProfileOnly != null)
                foreach (var go in ownProfileOnly)
                    if (go != null) go.SetActive(own);
            if (otherProfileNotice != null) otherProfileNotice.SetActive(!own);
            if (editProfileButton != null) editProfileButton.gameObject.SetActive(own);
            if (changeAvatarButton != null) changeAvatarButton.gameObject.SetActive(own);
            if (editBioButton != null) editBioButton.gameObject.SetActive(own);
        }

        private void ShowState(ScreenState state)
        {
            if (contentRoot != null) contentRoot.SetActive(state == ScreenState.Content);
            if (loadingState != null) loadingState.SetActive(state == ScreenState.Loading);
            if (errorState != null) errorState.SetActive(state == ScreenState.Error);
            if (signedOutState != null) signedOutState.SetActive(state == ScreenState.SignedOut);
        }

        private void ShowError(string message, bool canRetry)
        {
            if (errorLabel != null) errorLabel.text = message;
            if (retryButton != null) retryButton.gameObject.SetActive(canRetry);
            ShowState(ScreenState.Error);
        }

        private void ShowSignedOut(string message)
        {
            if (Application.isEditor && useEditorPreview)
            {
                ShowPreview();
                return;
            }
            if (signedOutLabel != null) signedOutLabel.text = message;
            SetHeaderStreak(null);
            ShowState(ScreenState.SignedOut);
        }

        private void ShowPreview()
        {
            previewMode = true;
            isOwnProfile = true;
            if (previewBanner != null) previewBanner.SetActive(true);

            currentRow = new ProfileRow
            {
                id = "preview",
                display_name = preview.displayName,
                username = preview.username,
                role = preview.role,
                bio = preview.bio,
                age_group = preview.ageGroup,
                is_public = preview.isPublic,
            };
            SetOwnerSections(true);
            BindProfile(currentRow);
            avatarView.SetSprite(preview.avatar);

            BindStats(new ProfileStats
            {
                StreakLoaded = true, CurrentStreak = preview.currentStreak,
                XpLoaded = true, TotalXp = preview.totalXp,
                ProgressLoaded = true, CompletedLessons = preview.completedLessons,
                CompletedUnits = preview.completedUnits, TotalUnits = preview.totalUnits,
            });

            var sample = new List<AchievementInfo>();
            foreach (var title in preview.earnedAchievements) sample.Add(new AchievementInfo { Title = title, Code = title, Earned = true });
            foreach (var title in preview.lockedAchievements) sample.Add(new AchievementInfo { Title = title, Code = title, Earned = false });
            BindAchievements(SupabaseResult<List<AchievementInfo>>.Ok(sample));

            ShowState(ScreenState.Content);
            if (ProfileNavigation.ConsumeOpenEditorRequest()) OpenEditPanel();
        }

        private void OpenEditPanel()
        {
            if (!isOwnProfile || currentRow == null || editPanel == null) return;
            editPanel.Open(currentRow, avatarView.Sprite);
        }

        private void OpenAvatarPanel()
        {
            if (!isOwnProfile || avatarPanel == null) return;
            avatarPanel.Open(avatarView.Sprite);
        }

        private async void OnPublicToggled(bool isPrivate)
        {
            bool isPublic = !isPrivate;
            if (!isOwnProfile) return;
            if (previewMode)
            {
                Toast("Preview only: sign in to change this.", ToastView.Kind.Info);
                return;
            }

            publicSwitch.Toggle.interactable = false;
            var result = await profiles.UpdateAsync(myUserId, new[] { new KeyValuePair<string, object>("is_public", isPublic) });
            if (this == null) return;
            publicSwitch.Toggle.interactable = true;

            if (result.Success)
            {
                currentRow = result.Value;
                Toast(isPublic ? "Your account is now public." : "Your account is now private.", ToastView.Kind.Success);
            }
            else
            {
                publicSwitch.SetIsOnWithoutNotify(!isPrivate);
                Toast(MessageFor(result.Error), ToastView.Kind.Error);
            }
        }

        private async void OnSaveProfile(ProfileEdit edit)
        {
            if (previewMode)
            {
                editPanel.ShowError("Preview only: sign in to save changes.");
                return;
            }

            editPanel.SetBusy(true);
            var result = await profiles.UpdateAsync(myUserId, edit.ToColumns());
            if (this == null) return;
            editPanel.SetBusy(false);

            if (result.Success)
            {
                currentRow = result.Value;
                BindProfile(currentRow);
                editPanel.Close();
                Toast("Profile saved.", ToastView.Kind.Success);
                return;
            }

            switch (result.Error.Kind)
            {
                case SupabaseErrorKind.Conflict:
                    editPanel.ShowUsernameError("That username is already taken. Try another one.");
                    break;
                case SupabaseErrorKind.InvalidInput when (result.Error.Message ?? "").Contains("username_reserved"):
                    editPanel.ShowUsernameError("That username is reserved. Try another one.");
                    break;
                case SupabaseErrorKind.InvalidInput:
                    editPanel.ShowError("Some details aren't valid. Please check them and try again.");
                    break;
                default:
                    editPanel.ShowError(MessageFor(result.Error));
                    break;
            }
        }

        private async void OnAvatarChosen(AvatarCatalog.AvatarOption option)
        {
            if (previewMode)
            {
                avatarPanel.ShowError("Preview only: sign in to change your avatar.");
                return;
            }

            avatarPanel.SetBusy(true, "Uploading avatar…");
            var upload = await avatarService.UploadPresetAsync(myUserId, option.sprite);
            if (this == null) return;
            if (!upload.Success)
            {
                avatarPanel.SetBusy(false);
                avatarPanel.ShowError(MessageFor(upload.Error));
                return;
            }

            var saved = await profiles.UpdateAsync(myUserId, new[] { new KeyValuePair<string, object>("avatar_path", upload.Value) });
            if (this == null) return;
            avatarPanel.SetBusy(false);
            if (!saved.Success)
            {
                avatarPanel.ShowError(MessageFor(saved.Error));
                return;
            }

            currentRow = saved.Value;
            if (AvatarService.TryGetCached(upload.Value, out var sprite))
            {
                avatarView.SetSprite(sprite);
                if (editPanel != null && editPanel.IsOpen) editPanel.SetAvatar(sprite);
            }
            avatarPanel.Close();
            Toast("Avatar updated.", ToastView.Kind.Success);
        }

        private void Toast(string message, ToastView.Kind kind)
        {
            if (toast != null) toast.Show(message, kind);
            else Debug.Log("[Profile] " + message);
        }

        private static string MessageFor(SupabaseError error)
        {
            switch (error?.Kind)
            {
                case SupabaseErrorKind.Network: return "Can't reach the server. Check your connection and try again.";
                case SupabaseErrorKind.SessionExpired:
                case SupabaseErrorKind.NotSignedIn: return "Your session has expired. Please log in again.";
                case SupabaseErrorKind.PermissionDenied: return "You don't have permission to do that.";
                case SupabaseErrorKind.FileTooLarge: return "That image is too large (2 MB max).";
                case SupabaseErrorKind.RateLimited: return "Too many attempts. Please wait a moment.";
                default:
                    Debug.LogWarning($"[Profile] {error}");
                    return "Something went wrong. Please try again.";
            }
        }

        private static string Format(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

        private static string Capitalize(string text) =>
            string.IsNullOrEmpty(text) ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }
}
