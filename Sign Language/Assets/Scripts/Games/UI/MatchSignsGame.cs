using System.Collections;
using SawtakBeidak.Localization;
using UnityEngine;

namespace SawtakBeidak.Games
{
    public class MatchSignsGame : SignGameBase
    {
        public const int Pairs = 4;

        [Header("Match the Signs")]
        [SerializeField] private MatchTileView[] leftTiles = new MatchTileView[Pairs];
        [SerializeField] private MatchTileView[] rightTiles = new MatchTileView[Pairs];

        private string[] targets;
        private MatchBoard board;
        private SignGameAnswers answers;
        private MatchTileView selectedLeft;
        private MatchTileView selectedRight;
        private CountdownTimer countdown;
        private bool ready;
        private Coroutine setup;

        protected override int MaxHearts => 0;
        protected override string CorrectCaption => "Pairs";

        private int Capacity => Mathf.Min(leftTiles.Length, rightTiles.Length);

        protected override void Awake()
        {
            base.Awake();
            foreach (var tile in leftTiles) if (tile != null) tile.Clicked += OnLeft;
            foreach (var tile in rightTiles) if (tile != null) tile.Clicked += OnRight;
        }

        protected override string SettingsJson(string option)
        {
            var level = Settings.matchTheSigns.Get(option);
            return SignGameSettings.Json(("pairs", Mathf.Clamp(level.pairs, 2, Capacity)), ("round_seconds", level.roundSeconds));
        }

        protected override string OptionDetail(string option)
        {
            var level = Settings.matchTheSigns.Get(option);
            return Loc.T("{0} pairs · {1} s", Mathf.Clamp(level.pairs, 2, Capacity), level.roundSeconds);
        }

        protected override string BestText(SignGameStatDto stat) =>
            stat.best_score >= 100 ? "no mistakes" : Loc.T("{0} mistakes", (100 - stat.best_score) / 10);

        protected override void BeginPlay(SignGameSessionDto round)
        {
            int count = Mathf.Min(round.questions.Length, Capacity);
            targets = new string[count];
            for (int i = 0; i < count; i++) targets[i] = round.questions[i].target;
            answers = new SignGameAnswers();
            selectedLeft = selectedRight = null;
            ready = false;
            countdown = null;
            foreach (var t in leftTiles) if (t != null) t.gameObject.SetActive(false);
            foreach (var t in rightTiles) if (t != null) t.gameObject.SetActive(false);
            SetProgressText(Loc.T("Preparing Sima's signs…"), 0f);
            if (timer != null) timer.ShowWaiting();
            if (setup != null) StopCoroutine(setup);
            setup = StartCoroutine(Setup(round));
        }

        private IEnumerator Setup(SignGameSessionDto round)
        {
            yield return PrepareSnapshots(targets, round);
            setup = null;
            if (!IsCurrent(round)) yield break;
            board = new MatchBoard(targets.Length, Random);
            for (int i = 0; i < leftTiles.Length; i++)
            {
                bool used = i < targets.Length;
                if (leftTiles[i] != null)
                {
                    if (used) leftTiles[i].BindPicture(board.Left[i], Snapshot(targets[board.Left[i]]));
                    else leftTiles[i].gameObject.SetActive(false);
                }
                if (i < rightTiles.Length && rightTiles[i] != null)
                {
                    if (used) rightTiles[i].BindText(board.Right[i], SignDeck.Display(targets[board.Right[i]]));
                    else rightTiles[i].gameObject.SetActive(false);
                }
            }
            SetProgress(0, targets.Length);
            ready = true;
            countdown = Round.round_seconds > 0 ? new CountdownTimer(Round.round_seconds) : null;
            ShowTimer(countdown);
            ShowSign(targets[board.Left[0]]);
        }

        protected override void OnStopped()
        {
            base.OnStopped();
            ready = false;
            countdown = null;
            if (setup != null) { StopCoroutine(setup); setup = null; }
        }

        protected override void Update()
        {
            base.Update();
            if (!ready || countdown == null) return;
            bool finished = countdown.Tick(Time.unscaledDeltaTime);
            ShowTimer(countdown);
            if (finished)
            {
                ready = false;
                feedback.ShowWrong(Loc.T("Time's up!"));
                CompleteRound(false, answers, Loc.T("Time's up! Saving your result…"));
            }
        }

        private void OnLeft(MatchTileView tile)
        {
            if (!ready) return;
            if (selectedLeft != null) selectedLeft.SetState(MatchTileView.State.Normal);
            selectedLeft = tile;
            tile.SetState(MatchTileView.State.Selected);
            ShowSign(targets[tile.PairId]);
            TryPair();
        }

        private void OnRight(MatchTileView tile)
        {
            if (!ready) return;
            if (selectedRight != null) selectedRight.SetState(MatchTileView.State.Normal);
            selectedRight = tile;
            tile.SetState(MatchTileView.State.Selected);
            TryPair();
        }

        private void TryPair()
        {
            if (selectedLeft == null || selectedRight == null) return;
            answers.Pairing(targets[selectedLeft.PairId], targets[selectedRight.PairId]);
            if (board.TryMatch(selectedLeft.PairId, selectedRight.PairId))
            {
                selectedLeft.SetState(MatchTileView.State.Matched);
                selectedRight.SetState(MatchTileView.State.Matched);
                Session.RecordCorrect();
                feedback.ShowCorrect("Match!");
            }
            else
            {
                selectedLeft.FlashWrong();
                selectedRight.FlashWrong();
                Session.RecordMistake();
                feedback.ShowWrong("Not a pair. Try again!");
            }
            selectedLeft = selectedRight = null;
            RefreshHud();
            SetProgress(board.Matched, board.PairCount);
            if (board.IsComplete) { ready = false; CompleteRound(true, answers); }
        }
    }
}
