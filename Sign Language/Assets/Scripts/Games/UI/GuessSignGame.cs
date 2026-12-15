using System;
using System.Collections.Generic;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class GuessSignGame : SignGameBase
    {
        protected override bool ShowsReplayButton => false;
        protected override bool LoopsDemonstration => true;

        [Header("Guess the Sign")]
        [Tooltip("Old sign picture (replaced by Sima's view; kept hidden).")]
        [SerializeField] private Image signImage;
        [SerializeField] private TMP_Text promptLabel;
        [SerializeField] private ChoiceGrid choices;
        [SerializeField] private Button nextButton;

        private SignQuestionDto[] questions;
        private SignGameAnswers answers;
        private CountdownTimer countdown;
        private int index;
        private bool answered;

        protected override void Awake()
        {
            base.Awake();
            choices.Chosen += OnChosen;
            nextButton.onClick.AddListener(Next);
            if (signImage != null) signImage.gameObject.SetActive(false);
        }

        protected override string SettingsJson(string option)
        {
            var level = Settings.guessTheSign.Get(option);
            return SignGameSettings.Json(("question_seconds", level.questionSeconds), ("choices", Mathf.Min(level.choices, choices.Capacity)));
        }

        protected override string OptionDetail(string option)
        {
            var level = Settings.guessTheSign.Get(option);
            return Loc.T("{0} s per question · {1} choices", level.questionSeconds, Mathf.Min(level.choices, choices.Capacity));
        }

        protected override string BestText(SignGameStatDto stat) => Loc.T("{0} of 10", stat.best_score / 10);

        protected override void BeginPlay(SignGameSessionDto round)
        {
            questions = round.questions;
            answers = new SignGameAnswers();
            index = 0;
            Show();
        }

        protected override void OnStopped()
        {
            base.OnStopped();
            countdown = null;
        }

        private void Show()
        {
            var q = questions[index];
            SetProgress(index, questions.Length);
            answered = false;
            if (promptLabel != null) promptLabel.text = "What is Sima signing?";
            var labels = new List<string>();
            foreach (var option in q.options) labels.Add(SignDeck.Display(option));
            choices.Show(labels);
            nextButton.gameObject.SetActive(false);
            feedback.Hide();
            ShowSign(q.target);
            countdown = Round.question_seconds > 0 ? new CountdownTimer(Round.question_seconds) : null;
            ShowTimer(countdown);
        }

        protected override void Update()
        {
            base.Update();
            if (answered || countdown == null) return;
            bool finished = countdown.Tick(Time.unscaledDeltaTime);
            ShowTimer(countdown);
            if (finished) TimeUp();
        }

        private void TimeUp()
        {
            if (answered || questions == null) return;
            answered = true;
            var q = questions[index];
            answers.Timeout(index);
            choices.Reveal(-1, Array.IndexOf(q.options, q.target));
            Session.RecordMistake();
            feedback.ShowMixed(Loc.T("Time's up! It was {0}", Loc.T(SignDeck.Display(q.target))), false);
            RefreshHud();
            nextButton.gameObject.SetActive(true);
        }

        private void OnChosen(int chosen)
        {
            if (answered || questions == null) return;
            answered = true;
            var q = questions[index];
            int correct = Array.IndexOf(q.options, q.target);
            answers.Choice(index, q.options[chosen]);
            choices.Reveal(chosen, correct);
            if (chosen == correct)
            {
                Session.RecordCorrect();
                feedback.ShowCorrect("Correct!");
            }
            else
            {
                Session.RecordMistake();
                feedback.ShowMixed(Loc.T("It was {0}", Loc.T(SignDeck.Display(q.target))), false);
            }
            RefreshHud();
            nextButton.gameObject.SetActive(true);
        }

        private void Next()
        {
            if (!answered) return;
            if (Session.OutOfHearts) { CompleteRound(false, answers); return; }
            index++;
            if (index >= questions.Length) CompleteRound(true, answers);
            else Show();
        }
    }
}
