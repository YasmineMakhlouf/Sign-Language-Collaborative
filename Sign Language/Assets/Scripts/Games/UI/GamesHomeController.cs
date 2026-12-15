using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using SawtakBeidak.Profile;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.ProgressPage;
using SawtakBeidak.Supabase;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class GamesHomeController : MonoBehaviour, IScreenShownHandler
    {
        [Header("Header")]
        [SerializeField] private AvatarView avatar;
        [SerializeField] private Button avatarButton;
        [SerializeField] private TMP_Text xpLabel;
        [SerializeField] private TMP_Text streakLabel;

        [Header("Featured")]
        [SerializeField] private TMP_Text featuredTitle;
        [SerializeField] private TMP_Text featuredDescription;
        [SerializeField] private Button featuredButton;
        [SerializeField] private TMP_Text featuredButtonLabel;

        [Header("Games")]
        [SerializeField] private GameCardView[] cards;
        [SerializeField] private MiniGameBase[] games;

        [Header("Screen")]
        [SerializeField] private GameObject homeRoot;
        [SerializeField] private GameObject bottomNavigation;
        [SerializeField] private ToastView toast;

        private static readonly GameId[] FeaturedOrder =
            { GameId.MissingLetter, GameId.GuessTheSign, GameId.SpeedChallenge, GameId.MatchTheSigns, GameId.MemoryGame, GameId.CameraChallenge };

        private readonly Dictionary<GameId, MiniGameBase> gameById = new Dictionary<GameId, MiniGameBase>();
        private GameId? featured;
        private Coroutine panelRoutine;
        private MotionTarget panelMotion;
        private MotionTarget homeMotion;

        private void Awake()
        {
            foreach (var game in games)
            {
                if (game == null) continue;
                gameById[game.Game] = game;
                var closing = game;
                game.Closed += () => OnGameClosed(closing);
                game.gameObject.SetActive(false);
            }
            foreach (var card in cards)
                if (card != null) card.Clicked += OpenGame;
            if (featuredButton != null) featuredButton.onClick.AddListener(() => { if (featured.HasValue) OpenGame(featured.Value); });
            if (avatarButton != null) avatarButton.onClick.AddListener(() => ProfileNavigation.OpenOwnProfile());
            ProgressEvents.Changed += OnProgressChanged;
        }

        private void OnDestroy() => ProgressEvents.Changed -= OnProgressChanged;

        private void OnProgressChanged()
        {
            if (this != null && isActiveAndEnabled) _ = LoadHeaderAsync();
        }

        private void Start()
        {
            RefreshCards();
            _ = LoadHeaderAsync();
        }

        public static string DisplayName(GameId game)
        {
            switch (game)
            {
                case GameId.GuessTheSign: return "Guess the Sign";
                case GameId.MatchTheSigns: return "Match the Signs";
                case GameId.CameraChallenge: return "Camera Challenge";
                case GameId.SpeedChallenge: return "Speed Challenge";
                case GameId.MemoryGame: return "Memory Game";
                case GameId.MissingLetter: return "Guess the Missing Letter";
                default: return game.ToString();
            }
        }

        private void RefreshCards()
        {
            foreach (var card in cards)
            {
                if (card == null) continue;
                string ready = card.Game == GameId.MissingLetter ? "6 levels" : "Numbers, letters & health";
                card.Bind(AvailabilityOf(card.Game), ready);
            }

            featured = null;
            foreach (var id in FeaturedOrder)
                if (gameById.ContainsKey(id) && AvailabilityOf(id).Available) { featured = id; break; }

            if (featured.HasValue)
            {
                featuredTitle.text = DisplayName(featured.Value);
                featuredDescription.text = featured.Value == GameId.MissingLetter
                    ? "Six picture levels: sign the missing Arabic letter to unlock the next one!"
                    : "Test what you've learned. Score as high as you can!";
                if (featuredButtonLabel != null) featuredButtonLabel.text = "Play now";
                featuredButton.interactable = true;
            }
            else
            {
                featuredTitle.text = "Challenges coming soon";
                featuredDescription.text = "Games unlock as sign content is added to the app.";
                if (featuredButtonLabel != null) featuredButtonLabel.text = "Locked";
                featuredButton.interactable = false;
            }
        }

        private GameAvailability AvailabilityOf(GameId id) =>
            gameById.TryGetValue(id, out var game) && game != null ? game.Availability : GameContent.Availability(id);

        public void OnScreenShown(bool firstTime)
        {
            if (firstTime) return;
            RefreshCards();
            _ = LoadHeaderAsync();
        }

        private void OpenGame(GameId id)
        {
            if (panelRoutine != null || SceneTransition.IsLoading) return;
            if (!gameById.TryGetValue(id, out var game) || game.IsOpen) return;
            game.Open();
            panelRoutine = StartCoroutine(PanelTransition(game, true));
        }

        private void OnGameClosed(MiniGameBase game)
        {
            StopPanelTransition();
            if (homeRoot != null) homeRoot.SetActive(true);
            if (bottomNavigation != null) bottomNavigation.SetActive(true);
            Theming.ThemeManager.ApplyTo(gameObject);
            RefreshCards();
            _ = LoadHeaderAsync();
            if (isActiveAndEnabled) panelRoutine = StartCoroutine(PanelTransition(game, false));
            else game.gameObject.SetActive(false);
        }

        private IEnumerator PanelTransition(MiniGameBase game, bool opening)
        {
            var panel = (RectTransform)game.transform;
            float width = panel.rect.width;
            panelMotion = new MotionTarget(new[] { panel }, new[] { UIMotion.GroupOf(game) });

            var homeRects = new List<RectTransform>();
            var homeGroups = new List<CanvasGroup>();
            foreach (var go in new[] { homeRoot, bottomNavigation })
            {
                if (go == null) continue;
                homeRects.Add((RectTransform)go.transform);
                homeGroups.Add(UIMotion.GroupOf(go.transform));
            }
            homeMotion = new MotionTarget(homeRects, homeGroups);

            float push = width * SceneTransition.PushShift;
            float parallax = width * SceneTransition.ParallaxShift;
            yield return UIMotion.Tween(opening ? SceneTransition.PushDuration : SceneTransition.PopDuration, t =>
            {
                float e = Ease.OutCubic(t);
                if (opening)
                {
                    panelMotion.Set(push * (1f - e), Ease.OutCubic(t / 0.7f));
                    homeMotion.Set(-parallax * e, 1f - e);
                }
                else
                {
                    panelMotion.Set(push * e, 1f - e);
                    homeMotion.Set(-parallax * (1f - e), e);
                }
            });

            panelRoutine = null;
            StopPanelTransition();
            if (opening)
            {
                if (homeRoot != null) homeRoot.SetActive(false);
                if (bottomNavigation != null) bottomNavigation.SetActive(false);
            }
            else
            {
                game.gameObject.SetActive(false);
            }
        }

        private void StopPanelTransition()
        {
            if (panelRoutine != null) StopCoroutine(panelRoutine);
            panelRoutine = null;
            panelMotion?.Restore();
            homeMotion?.Restore();
            panelMotion = homeMotion = null;
        }

        private int headerVersion;
        private bool avatarLoaded;
        private bool headerLoaded;

        private async Task LoadHeaderAsync()
        {
            int v = ++headerVersion;
            if (!headerLoaded) SetHeader(null, null);
            try
            {
                var client = SupabaseClient.Shared;
                var auth = AuthServices.Current;
                if (client == null || auth == null) return;
                if (!auth.IsSignedIn) await auth.RestoreSessionAsync();
                if (this == null || v != headerVersion) return;
                var session = client.Auth.CurrentSession;
                if (session == null) return;

                var avatarTask = avatarLoaded ? null : AvatarService.LoadOwnAvatarAsync();
                var my = await MyStatsRepository.LoadAsync(client.Database);
                if (this == null || v != headerVersion) return;
                if (my.Success)
                {
                    headerLoaded = true;
                    SetHeader(my.Value.total_xp, my.Value.current_streak);
                }
                else
                {
                    var stats = await new ProfileStatsRepository(client.Database).LoadAsync(session.userId);
                    if (this == null || v != headerVersion) return;
                    headerLoaded = stats.XpLoaded && stats.StreakLoaded;
                    SetHeader(stats.XpLoaded ? stats.TotalXp : (long?)null, stats.StreakLoaded ? stats.CurrentStreak : (int?)null);
                    if (!headerLoaded) toast?.Show("Couldn't load all of your stats.", ToastView.Kind.Error);
                }

                if (avatarTask != null)
                {
                    var sprite = await avatarTask;
                    if (this != null && avatar != null && sprite != null) { avatar.SetSprite(sprite); avatarLoaded = true; }
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }

        private void SetHeader(long? xp, int? streak)
        {
            if (xpLabel != null) xpLabel.text = xp.HasValue ? StatCardView.Format(xp.Value) + " XP" : "– XP";
            if (streakLabel != null) streakLabel.text = streak.HasValue ? streak.Value.ToString() : "–";
        }
    }
}
