using System.Collections;
using System.Collections.Generic;
using TMPro;
using SawtakBeidak.Localization;
using UnityEngine;

namespace SawtakBeidak.Games
{
    public class MemoryGame : SignGameBase
    {
        protected override bool ShowsReplayButton => false;

        public const int MaxCards = 16;
        private const float ShowMismatchSeconds = 0.9f;

        [Header("Memory Game")]
        [SerializeField] private MemoryCardView[] cards = new MemoryCardView[MaxCards];
        [SerializeField] private TMP_Text attemptsLabel;

        private MemoryCardDto[] board;
        private bool[] matched;
        private SignGameAnswers answers;
        private int first = -1;
        private int moves;
        private int found;
        private int pairs;
        private bool busy;
        private bool ready;
        private float startedAt;
        private CountdownTimer countdown;
        private Coroutine routine;

        protected override int MaxHearts => 0;
        protected override string CorrectCaption => "Pairs";

        private int Capacity => cards.Length / 2;

        protected override string SettingsJson(string option)
        {
            var level = Settings.memoryGame.Get(option);
            return SignGameSettings.Json(("pairs", Mathf.Clamp(level.pairs, 2, Capacity)), ("round_seconds", level.roundSeconds));
        }

        protected override string OptionDetail(string option)
        {
            var level = Settings.memoryGame.Get(option);
            return Loc.T("{0} pairs · {1} s", Mathf.Clamp(level.pairs, 2, Capacity), level.roundSeconds);
        }

        protected override void Awake()
        {
            base.Awake();
            foreach (var card in cards) if (card != null) card.Clicked += OnCard;
        }

        protected override string BestText(SignGameStatDto stat) => Loc.T("{0} moves", stat.best_moves);

        protected override void BeginPlay(SignGameSessionDto round)
        {
            board = round.cards ?? new MemoryCardDto[0];
            matched = new bool[board.Length];
            answers = new SignGameAnswers();
            first = -1;
            moves = found = 0;
            pairs = board.Length / 2;
            busy = false;
            ready = false;
            countdown = null;
            foreach (var card in cards) if (card != null) card.gameObject.SetActive(false);
            if (attemptsLabel != null) attemptsLabel.text = Loc.T("Preparing Sima's signs…");
            if (timer != null) timer.ShowWaiting();
            var labels = new List<string>();
            foreach (var c in board) if (c.sign && !labels.Contains(c.label)) labels.Add(c.label);
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(Setup(round, labels));
        }

        private IEnumerator Setup(SignGameSessionDto round, List<string> labels)
        {
            yield return PrepareSnapshots(labels, round);
            routine = null;
            if (!IsCurrent(round)) yield break;
            if (board.Length > cards.Length)
            {
                Debug.LogError($"[Memory] The board has {board.Length} cards but the scene has {cards.Length}. Run Idak Sawtak > Fixes > Apply Sign Games.");
                ShowSetupFromError();
                yield break;
            }
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i] == null) continue;
                if (i >= board.Length) { cards[i].gameObject.SetActive(false); continue; }
                var c = board[i];
                cards[i].Bind(i, c.sign ? Snapshot(c.label) : null, SignDeck.Display(c.label));
            }
            SetProgress(0, pairs);
            startedAt = Time.unscaledTime;
            ready = true;
            countdown = Round.round_seconds > 0 ? new CountdownTimer(Round.round_seconds) : null;
            ShowTimer(countdown);
            UpdateStats();
        }

        private void ShowSetupFromError() => OnBackRequested();

        protected override void OnStopped()
        {
            base.OnStopped();
            ready = false;
            countdown = null;
            if (routine != null) { StopCoroutine(routine); routine = null; }
        }

        protected override void Update()
        {
            base.Update();
            if (!ready) return;
            UpdateStats();
            if (countdown == null) return;
            bool finished = countdown.Tick(Time.unscaledDeltaTime);
            ShowTimer(countdown);
            if (!finished) return;
            ready = false;
            feedback.ShowWrong(Loc.T("Time's up!"));
            CompleteRound(false, answers, Loc.T("Time's up! Saving your result…"));
        }

        private void OnCard(MemoryCardView view)
        {
            int i = view.Index;
            if (!ready || busy || i < 0 || i >= board.Length || matched[i] || i == first) return;
            view.Flip(true);
            if (board[i].sign) ShowSign(board[i].label);
            if (first < 0) { first = i; return; }

            int a = first, b = i;
            first = -1;
            moves++;
            answers.Move(a, b);
            bool pair = board[a].label == board[b].label && board[a].sign != board[b].sign;
            if (pair)
            {
                matched[a] = matched[b] = true;
                cards[a].SetMatched();
                cards[b].SetMatched();
                found++;
                Session.RecordCorrect();
                feedback.ShowCorrect("Pair found!");
                RefreshHud();
                SetProgress(found, pairs);
                if (found == pairs) { ready = false; UpdateStats(); CompleteRound(true, answers); }
            }
            else
            {
                Session.RecordMistake();
                SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.Incorrect);
                RefreshHud();
                busy = true;
                routine = StartCoroutine(HideMismatch(a, b));
            }
        }

        private IEnumerator HideMismatch(int a, int b)
        {
            yield return new WaitForSecondsRealtime(ShowMismatchSeconds);
            routine = null;
            busy = false;
            if (cards[a] != null) cards[a].Flip(false);
            if (cards[b] != null) cards[b].Flip(false);
        }

        private void UpdateStats()
        {
            if (attemptsLabel == null) return;
            int seconds = Mathf.FloorToInt(Time.unscaledTime - startedAt);
            attemptsLabel.text = Loc.T("Moves: {0}   ·   Time: {1}", moves, $"{seconds / 60}:{seconds % 60:00}");
        }
    }
}
