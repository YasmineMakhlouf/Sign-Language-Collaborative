using System;
using System.Collections;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using SawtakBeidak.Profile;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.ProgressPage
{
    public class ProgressScreenController : MonoBehaviour, IScreenShownHandler
    {
        private enum ScreenState { Loading, Content, Error, SignedOut }

        [Header("Header")]
        [SerializeField] private AvatarView avatar;
        [SerializeField] private Button avatarButton;
        [SerializeField] private TMP_Text headerStreakLabel;

        [Header("Overview cards")]
        [SerializeField] private StatCardView totalXpCard;
        [SerializeField] private StatCardView streakCard;
        [SerializeField] private StatCardView lessonsCard;
        [SerializeField] private StatCardView unitsCard;

        [Header("Weekly activity")]
        [SerializeField] private WeeklyActivityChart weeklyChart;
        [SerializeField] private TMP_Text timeZoneNote;

        [Header("Learning journey")]
        [SerializeField] private CircularProgressView journeyRing;
        [SerializeField] private TMP_Text journeyTitle;
        [SerializeField] private TMP_Text journeyDetail;

        [Header("Units")]
        [SerializeField] private RectTransform unitsList;
        [SerializeField] private UnitProgressCardView unitCardPrefab;
        [SerializeField] private TMP_Text unitsMessage;

        [Header("Achievements")]
        [SerializeField] private TMP_Text badgesSummary;
        [SerializeField] private RectTransform badgesList;
        [SerializeField] private BadgeRowView badgeRowPrefab;
        [SerializeField] private TMP_Text badgesMessage;

        [Header("Consistency")]
        [SerializeField] private ActivityHeatmap heatmap;

        [Header("Personal bests")]
        [SerializeField] private StatItemView longestStreakBest;
        [SerializeField] private StatItemView bestScoreBest;
        [SerializeField] private StatItemView badgesBest;

        [Header("States")]
        [SerializeField] private GameObject contentRoot;
        [SerializeField] private CanvasGroup contentGroup;
        [SerializeField] private GameObject loadingState;
        [SerializeField] private GameObject errorState;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private Button retryButton;
        [SerializeField] private GameObject signedOutState;
        [SerializeField] private TMP_Text signedOutLabel;
        [SerializeField] private ToastView toast;

        [Header("Badge icons")]
        [SerializeField] private Sprite starIcon;
        [SerializeField] private Sprite flameIcon;
        [SerializeField] private Sprite gemIcon;
        [SerializeField] private Sprite lockIcon;

        private bool loading;
        private bool loaded;
        private int loadedVersion = -1;
        private DateTime loadedDay;
        private TimeZoneInfo loadedZone = TimeZoneInfo.Utc;

        private void Awake()
        {
            if (avatarButton != null) avatarButton.onClick.AddListener(() => ProfileNavigation.OpenOwnProfile());
            if (retryButton != null) retryButton.onClick.AddListener(() => _ = LoadAsync());
        }

        private void Start() => _ = LoadAsync();

        public void OnScreenShown(bool firstTime)
        {
            if (firstTime || loading || !loaded) return;
            if (loadedVersion != ProgressEvents.Version || TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, loadedZone).Date != loadedDay) _ = LoadAsync(true);
        }

        private async Task LoadAsync(bool quiet = false)
        {
            if (loading) return;
            loading = true;
            int version = ProgressEvents.Version;
            if (!quiet) ShowState(ScreenState.Loading);
            try
            {
                var client = SupabaseClient.Shared;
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
                    ShowSignedOut("Log in to see your progress.");
                    return;
                }

                var avatarTask = AvatarService.LoadOwnAvatarAsync();
                var snapshot = await new ProgressRepository(client.Database).LoadAsync(session.userId);
                if (this == null) return;

                if (snapshot.SessionExpired)
                {
                    ShowSignedOut("Your session has expired. Please log in again.");
                    return;
                }
                if (!snapshot.AnyLoaded)
                {
                    ShowError(snapshot.Errors.Exists(e => e != null && e.Kind == SupabaseErrorKind.Network)
                        ? "Can't reach the server. Check your internet connection and try again."
                        : "Couldn't load your progress. Please try again.");
                    return;
                }

                Bind(snapshot);
                loaded = true;
                loadedVersion = version;
                loadedZone = snapshot.TimeZone;
                loadedDay = snapshot.Today;
                ShowState(ScreenState.Content);
                if (!quiet) StartCoroutine(FadeIn());

                var sprite = await avatarTask;
                if (this != null) avatar.SetSprite(sprite);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (this != null) ShowError("Something went wrong while loading your progress.");
            }
            finally
            {
                loading = false;
            }
        }

        private void Bind(ProgressSnapshot s)
        {
            headerStreakLabel.text = s.StreakLoaded ? StatCardView.Format(s.CurrentStreak) : "–";
            if (s.XpLoaded) totalXpCard.SetNumber(s.TotalXp); else totalXpCard.SetText("–");
            if (s.StreakLoaded) streakCard.SetNumber(s.CurrentStreak); else streakCard.SetText("–");
            if (s.CompletionLoaded)
            {
                lessonsCard.SetNumber(s.Completion.CompletedLessons);
                unitsCard.SetNumber(s.Completion.CompletedUnits);
                unitsCard.SetCaption($"Units Completed (of {s.Completion.TotalUnits})");
            }
            else
            {
                lessonsCard.SetText("–");
                unitsCard.SetText("–");
            }

            if (s.XpLoaded)
            {
                weeklyChart.SetData(s.DailyXp, s.Today, s.FirstActivityDate);
                heatmap.SetData(s.DailyXp, s.Today);
            }
            else
            {
                weeklyChart.SetUnavailable("Couldn't load your XP history.");
                heatmap.SetUnavailable("Couldn't load your learning activity.");
            }
            if (timeZoneNote != null)
            {
                timeZoneNote.text = s.TimeZoneNote;
                timeZoneNote.gameObject.SetActive(!string.IsNullOrEmpty(s.TimeZoneNote));
            }

            BindJourney(s);
            BindUnits(s);
            BindBadges(s);

            longestStreakBest.Set(s.StreakLoaded ? StatCardView.Format(s.LongestStreak) : "–", "Longest Streak");
            bestScoreBest.Set(!s.BestScoreLoaded ? "–" : s.BestScore.HasValue ? Mathf.RoundToInt(s.BestScore.Value) + "%" : "–",
                "Best Lesson Score");
            badgesBest.Set(s.AchievementsLoaded ? StatCardView.Format(s.Achievements.FindAll(a => a.Earned).Count) : "–",
                "Badges Earned");
        }

        private void BindJourney(ProgressSnapshot s)
        {
            if (!s.CompletionLoaded)
            {
                journeyRing.SetEmpty();
                journeyTitle.text = "Couldn't load your lessons";
                journeyDetail.text = "Please try again later.";
                return;
            }
            var c = s.Completion;
            if (c.PublishedLessons == 0)
            {
                journeyRing.SetEmpty();
                journeyTitle.text = "Lessons are on their way";
                journeyDetail.text = "No lessons are published yet. Check back soon!";
                return;
            }
            float fraction = c.CompletedLessons / (float)c.PublishedLessons;
            journeyRing.SetProgress(fraction);
            journeyTitle.text = fraction >= 1f ? "Course complete!" : c.CompletedLessons == 0 ? "Your journey starts here" : "Keep going!";
            journeyDetail.text = $"{c.CompletedLessons} of {c.PublishedLessons} lessons completed";
        }

        private void BindUnits(ProgressSnapshot s)
        {
            Clear(unitsList);
            if (!s.CompletionLoaded)
            {
                SetMessage(unitsMessage, "Couldn't load units.");
                return;
            }
            if (s.Completion.Units.Count == 0)
            {
                SetMessage(unitsMessage, "No units are published yet.");
                return;
            }
            SetMessage(unitsMessage, null);
            foreach (var unit in s.Completion.Units)
            {
                var card = Instantiate(unitCardPrefab, unitsList);
                card.name = "Unit_" + unit.Unit.SortOrder;
                ThemeManager.ApplyTo(card.gameObject);
                card.Bind(unit);
                card.Clicked += OnUnitClicked;
            }
        }

        private void BindBadges(ProgressSnapshot s)
        {
            Clear(badgesList);
            if (!s.AchievementsLoaded)
            {
                badgesSummary.text = "–";
                SetMessage(badgesMessage, "Couldn't load achievements.");
                return;
            }
            int earned = s.Achievements.FindAll(a => a.Earned).Count;
            badgesSummary.text = s.Achievements.Count > 0
                ? $"{earned} of {s.Achievements.Count} earned · {Mathf.RoundToInt(100f * earned / s.Achievements.Count)}%"
                : "0 earned";
            if (s.Achievements.Count == 0)
            {
                SetMessage(badgesMessage, "No achievements available yet.");
                return;
            }
            SetMessage(badgesMessage, null);
            foreach (var badge in s.Achievements)
            {
                var row = Instantiate(badgeRowPrefab, badgesList);
                row.name = "Badge_" + badge.Code;
                ThemeManager.ApplyTo(row.gameObject);
                var (icon, color) = IconFor(badge);
                row.Bind(badge, icon, color, lockIcon);
            }
        }

        private void OnUnitClicked(UnitCompletion unit)
        {
            DetailedProgressNavigation.Open(unit.Unit.Id);
        }

        private (Sprite, Color) IconFor(AchievementInfo badge)
        {
            var (setIcon, setColor) = Gamification.AchievementIconSet.For(badge.IconPath);
            if (setIcon != null) return (setIcon, setColor);
            string code = (badge.Code ?? badge.Title ?? "").ToLowerInvariant();
            if (code.Contains("streak")) return (flameIcon, new Color32(0xFF, 0x8A, 0x3D, 0xFF));
            if (code.Contains("xp")) return (gemIcon, new Color32(0xB0, 0x7C, 0xFF, 0xFF));
            return (starIcon, new Color32(0xFF, 0xC9, 0x4A, 0xFF));
        }

        private void ShowState(ScreenState state)
        {
            if (contentRoot != null) contentRoot.SetActive(state == ScreenState.Content);
            if (loadingState != null) loadingState.SetActive(state == ScreenState.Loading);
            if (errorState != null) errorState.SetActive(state == ScreenState.Error);
            if (signedOutState != null) signedOutState.SetActive(state == ScreenState.SignedOut);
        }

        private void ShowError(string message)
        {
            if (errorLabel != null) errorLabel.text = message;
            ShowState(ScreenState.Error);
        }

        private void ShowSignedOut(string message)
        {
            if (signedOutLabel != null) signedOutLabel.text = message;
            headerStreakLabel.text = "–";
            avatar.SetSprite(null);
            Clear(unitsList);
            Clear(badgesList);
            ShowState(ScreenState.SignedOut);
        }

        private IEnumerator FadeIn()
        {
            if (contentGroup == null) yield break;
            for (float t = 0; t < 1f; t += Time.unscaledDeltaTime * 4f)
            {
                contentGroup.alpha = t;
                yield return null;
            }
            contentGroup.alpha = 1f;
        }

        private static void Clear(RectTransform list)
        {
            if (list == null) return;
            for (int i = list.childCount - 1; i >= 0; i--) Destroy(list.GetChild(i).gameObject);
        }

        private static void SetMessage(TMP_Text label, string message)
        {
            if (label == null) return;
            bool show = !string.IsNullOrEmpty(message);
            label.text = message ?? string.Empty;
            label.gameObject.SetActive(true);
            var parent = label.transform.parent;
            if (parent != null && parent.name.EndsWith("Message", StringComparison.Ordinal)) parent.gameObject.SetActive(show);
            else label.gameObject.SetActive(show);
        }
    }
}
