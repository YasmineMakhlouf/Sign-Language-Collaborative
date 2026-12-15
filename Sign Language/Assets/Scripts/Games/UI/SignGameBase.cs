using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Learning.Character;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.Games
{
    public abstract class SignGameBase : MiniGameBase
    {
        [Header("Sima (shared stage in Games.unity)")]
        [SerializeField] protected SignSnapshotter snapshots;
        [SerializeField] protected RawImage simaView;
        [SerializeField] protected Button replaySignButton;

        [Header("Setup")]
        [SerializeField] private GameObject setupPanel;
        [SerializeField] private GameObject hud;
        [SerializeField, Tooltip("Difficulty cards (Easy / Medium / Hard) or, for Speed Challenge, the two mode cards.")]
        private SetupOptionCardView[] optionCards;
        [SerializeField] private TMP_Text bestLabel;
        [SerializeField] private TMP_Text setupStatus;

        [Header("Timer")]
        [SerializeField] protected GameTimerView timer;

        [Header("Old setup buttons (hidden by Apply Mixed Sign Games)")]
        [SerializeField] private Button numbersButton;
        [SerializeField] private Button lettersButton;
        [SerializeField] private Button[] difficultyButtons;

        protected SignGameSessionDto Round { get; private set; }
        protected SignDeckKind Deck { get; private set; } = SignDeckKind.Mixed;
        protected string Difficulty { get; private set; } = "easy";
        protected string Mode { get; private set; }
        protected SignCharacterController Sima => snapshots != null ? snapshots.Sima : null;
        protected string CurrentSign { get; set; }
        protected virtual bool ShowsReplayButton => true;
        protected virtual bool LoopsDemonstration => false;
        private float loopAt = -1f;
        protected static SignGameSettings Settings => SignGameSettings.Current;

        private SignGameStatsDto stats;
        private Task pendingSubmit = Task.CompletedTask;
        private int version;
        private bool starting;
        private bool playing;

        protected virtual bool UsesModes => false;
        protected virtual bool NeedsSima => true;

        protected abstract string SettingsJson(string option);
        protected abstract string OptionDetail(string option);
        protected virtual string BestText(SignGameStatDto stat) => Loc.T("{0} points", stat.best_score);

        public override GameAvailability Availability
        {
            get
            {
                if (setupPanel == null || optionCards == null || optionCards.Length == 0)
                    return new GameAvailability(false, "This game's screen needs an update. In Unity, run Idak Sawtak > Fixes > Apply Mixed Sign Games.");
                if (NeedsSima && (snapshots == null || Sima == null)) return new GameAvailability(false, "Sima isn't on the Games screen yet. In Unity, run Idak Sawtak > Fixes > Apply Sign Games.");
                if (NeedsSima)
                    foreach (var label in SignDeck.Labels(SignDeckKind.Mixed))
                        if (!Sima.HasSign(label)) return new GameAvailability(false, "Some of Sima's signs are missing.");
                return GameAvailability.Ready;
            }
        }

        protected override void Awake()
        {
            base.Awake();
            if (optionCards != null)
                foreach (var card in optionCards)
                    if (card != null) card.Clicked += c => _ = StartRoundAsync(c.Option);
            if (replaySignButton != null)
            {
                if (ShowsReplayButton) replaySignButton.onClick.AddListener(ReplaySign);
                else replaySignButton.gameObject.SetActive(false);
            }
            if (simaView != null) Theming.ThemedGraphic.Exclude(simaView.gameObject);
            if (Results != null) Results.SetButtonLabels(null, "Back");
            if (timer != null) timer.Hide();
            FitIntroText();
        }

        private void FitIntroText()
        {
            var intro = setupPanel != null ? setupPanel.transform.Find("IntroCard/Text") : null;
            SawtakBeidak.UI.TextFit.Wrap(intro != null ? intro.GetComponent<TMP_Text>() : null, 26f);
            SawtakBeidak.UI.TextFit.Wrap(bestLabel, 22f);
            if (optionCards != null)
                foreach (var card in optionCards)
                    if (card != null)
                        foreach (var text in card.GetComponentsInChildren<TMP_Text>(true))
                            if (text.name == "BestLabel") SawtakBeidak.UI.TextFit.Wrap(text, 22f);
        }

        protected override void StartRound() => ShowSetup();

        protected override void ReplayRound() => _ = StartRoundAsync(UsesModes ? Mode : Difficulty);

        protected override void OnBackRequested()
        {
            if (setupPanel == null || setupPanel.activeSelf) { Close(); return; }
            ShowSetup();
        }

        protected override void OnResultsBack() => ShowSetup();

        private void ShowSetup()
        {
            playing = false;
            version++;
            OnStopped();
            HideResults();
            feedback.Hide();
            SetPlayAreaVisible(false);
            if (hud != null) hud.SetActive(false);
            if (setupPanel != null) setupPanel.SetActive(true);
            if (optionCards != null)
                foreach (var card in optionCards)
                    if (card != null) { card.SetDetail(OptionDetail(card.Option)); card.Interactable = true; }
            SetStatus(null);
            UpdateBestLabels();
            _ = LoadStatsAsync();
        }

        private async Task LoadStatsAsync()
        {
            int v = version;
            var repository = SignGameRepository.CreateDefault();
            if (repository == null) { SetStatus("Please log in to play and save your scores."); return; }
            var result = await repository.GetStatsAsync();
            if (this == null || v != version) return;
            stats = result.Success ? result.Value : null;
            UpdateBestLabels();
        }

        protected virtual string VariantOf(string option) => SignDeck.ServerName(SignDeckKind.Mixed) + ":" + option;

        private void UpdateBestLabels()
        {
            bool any = false;
            if (optionCards != null)
                foreach (var card in optionCards)
                {
                    if (card == null) continue;
                    var stat = FindStat(VariantOf(card.Option));
                    bool has = stat != null && stat.completions > 0;
                    card.SetBest(has ? Loc.T("Best: {0}", Loc.T(BestText(stat))) : null);
                    any |= has;
                }
            if (bestLabel != null) bestLabel.text = any ? "Can you beat your best?" : "Play a round to set your first best score!";
        }

        private SignGameStatDto FindStat(string variant)
        {
            if (stats?.stats == null) return null;
            string game = SignGameNames.Of(Game);
            foreach (var s in stats.stats) if (s.game == game && s.variant == variant) return s;
            return null;
        }

        private void SetStatus(string text)
        {
            if (setupStatus == null) return;
            setupStatus.gameObject.SetActive(!string.IsNullOrEmpty(text));
            setupStatus.text = text ?? "";
        }

        private void SetCardsInteractable(bool on)
        {
            if (optionCards == null) return;
            foreach (var card in optionCards) if (card != null) card.Interactable = on;
        }

        private async Task StartRoundAsync(string option)
        {
            if (starting || string.IsNullOrEmpty(option)) return;
            if (ResultsVisible || setupPanel == null || !setupPanel.activeSelf) ShowSetup();
            var repository = SignGameRepository.CreateDefault();
            if (repository == null) { SetStatus("Please log in to play and save your scores."); return; }
            starting = true;
            int v = ++version;
            if (UsesModes) Mode = option; else Difficulty = option;
            Deck = SignDeckKind.Mixed;
            SetCardsInteractable(false);
            SetStatus("Getting your round ready…");
            Supabase.SupabaseResult<SignGameSessionDto> result;
            try
            {
                try { await pendingSubmit; } catch (Exception e) { Debug.LogException(e); }
                if (this == null || v != version) return;
                result = await repository.StartAsync(Game, Deck, UsesModes ? null : Difficulty, UsesModes ? Mode : null, SettingsJson(option));
            }
            finally { starting = false; }
            if (this == null || v != version) return;
            SetCardsInteractable(true);
            if (!result.Success) { SetStatus(SignGameText.Error(result.Error)); return; }
            var round = result.Value;
            if (!Valid(round))
            {
                SetStatus("This round couldn't be prepared. Please try again.");
                return;
            }

            Round = round;
            SetStatus(null);
            if (setupPanel != null) setupPanel.SetActive(false);
            HideResults();
            feedback.Hide();
            SetPlayAreaVisible(true);
            if (hud != null) hud.SetActive(true);
            PrepareSima();
            BeginSession();
            playing = true;
            BeginPlay(round);
        }

        private bool Valid(SignGameSessionDto round)
        {
            foreach (var q in round.questions)
            {
                var category = q != null ? SignDeck.CategoryOf(q.target) : null;
                bool known = category.HasValue && SignDeck.Contains(Deck, q.target)
                             && (string.IsNullOrEmpty(q.category) || SignDeck.ParseCategory(q.category) == category)
                             && (string.IsNullOrEmpty(q.model_key) || q.model_key == SignDeck.ModelKey(category.Value));
                if (!known || (NeedsSimaFor(q) && !Sima.HasSign(q.target)))
                {
                    Debug.LogWarning("[Sign games] Round contains an unknown or mismatched sign: " + q?.target + " / " + q?.category + " / " + q?.model_key);
                    return false;
                }
            }
            return true;
        }

        protected virtual bool NeedsSimaFor(SignQuestionDto question) => NeedsSima;

        protected abstract void BeginPlay(SignGameSessionDto round);

        protected bool IsCurrent(SignGameSessionDto round) => this != null && playing && Round == round;

        protected void CompleteRound(bool completed, SignGameAnswers answers) => CompleteRound(completed, answers, "Saving your result…");

        protected void CompleteRound(bool completed, SignGameAnswers answers, string note)
        {
            playing = false;
            var round = Round;
            if (timer != null) timer.Hide();
            Finish(completed, note);
            pendingSubmit = SubmitAsync(round, answers.ToJson());
        }

        private async Task SubmitAsync(SignGameSessionDto round, string answersJson)
        {
            var repository = SignGameRepository.CreateDefault();
            if (repository == null) { SetNote(round, "You're signed out, so this round wasn't saved."); return; }
            var result = await repository.SubmitAsync(round.session_id, answersJson);
            if (this == null) return;
            if (!result.Success)
            {
                Debug.LogWarning("[Sign games] Round wasn't saved: " + result.Error);
                SetNote(round, result.Error != null && result.Error.Kind == Supabase.SupabaseErrorKind.Network
                    ? "Couldn't save: no connection. Your next round will count." : "Your result couldn't be saved this time.");
                return;
            }
            var r = result.Value;
            var parts = new List<string>();
            if (r.timed_out) parts.Add(Loc.T("Time's up!"));
            if (r.xp_awarded > 0) parts.Add(Loc.T("+{0} XP", r.xp_awarded));
            else if (r.xp_capped) parts.Add(Loc.T("You've reached today's XP for this game. Come back tomorrow for more!"));
            if (r.new_best) parts.Add(Loc.T("New personal best!"));
            if (parts.Count == 0) parts.Add(Loc.T(r.completed ? "Result saved." : "Result saved. Keep practising!"));
            SetNote(round, string.Join("  ·  ", parts));
            if (r.achievements != null && r.achievements.Length > 0) Gamification.AchievementCelebration.CheckSoon(1.5f);
        }

        private void SetNote(SignGameSessionDto round, string note)
        {
            if (Round == round && ResultsVisible) Results.SetNote(note);
        }

        protected override void OnStopped()
        {
            if (Sima != null) { Sima.StopSign(); Sima.SetRendering(false); }
            if (timer != null) timer.Hide();
            CurrentSign = null;
            loopAt = -1f;
        }

        protected override void Update()
        {
            base.Update();
            if (!LoopsDemonstration || loopAt < 0f || Time.unscaledTime < loopAt || string.IsNullOrEmpty(CurrentSign)) return;
            if (Sima == null || !Sima.IsReady) { loopAt = -1f; return; }
            Sima.ShowSign(CurrentSign);
            loopAt = Time.unscaledTime + Sima.SignLength(CurrentSign) + 0.8f;
        }

        private void PrepareSima()
        {
            if (!NeedsSima || Sima == null) return;
            if (!Sima.IsReady) Sima.Build();
            Sima.SetRendering(true);
            if (simaView != null)
            {
                simaView.texture = Sima.Texture;
                simaView.enabled = Sima.Texture != null;
            }
        }

        protected bool ShowSign(string label)
        {
            CurrentSign = label;
            if (Sima == null || !Sima.IsReady) return false;
            Sima.SetRendering(true);
            if (simaView != null) { simaView.texture = Sima.Texture; simaView.enabled = true; }
            bool shown = Sima.ShowSign(label);
            loopAt = shown && LoopsDemonstration ? Time.unscaledTime + Sima.SignLength(label) + 0.8f : -1f;
            return shown;
        }

        protected virtual void ReplaySign()
        {
            if (!string.IsNullOrEmpty(CurrentSign)) ShowSign(CurrentSign);
        }

        protected System.Collections.IEnumerator PrepareSnapshots(IList<string> labels, SignGameSessionDto round)
        {
            if (snapshots == null) yield break;
            if (simaView != null) simaView.enabled = false;
            yield return snapshots.Prepare(labels, () => IsCurrent(round));
            if (simaView != null && this != null) simaView.enabled = true;
        }

        protected Sprite Snapshot(string label) => snapshots != null && snapshots.TryGet(label, out var s) ? s : null;

        protected void ShowTimer(CountdownTimer countdown)
        {
            if (timer != null && countdown != null) timer.Show(countdown.Remaining, countdown.Duration, Settings.warnBelowSeconds);
        }

        protected static string Seconds(int seconds) => Loc.T("{0} s", seconds);

        protected static string DifficultyTitle(string option) =>
            option == "hard" ? "Hard" : option == "medium" ? "Medium" : "Easy";
    }
}
