using System;
using System.Collections;
using System.Collections.Generic;
using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.Learning.Recognition;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class SpeedChallengeGame : SignGameBase
    {
        protected override bool ShowsReplayButton => false;
        protected override bool LoopsDemonstration => true;

        public const string WatchAndGuess = "watch_and_guess";
        public const string SeeAndSign = "see_and_sign";

        [Header("Speed Challenge: Watch and Guess")]
        [Tooltip("Old sign picture (replaced by Sima's view; kept hidden).")]
        [SerializeField] private Image signImage;
        [SerializeField] private ChoiceGrid choices;
        [SerializeField, Tooltip("Shown only in Watch and Guess (Sima's card, the answer buttons).")] private GameObject[] watchObjects;

        [Header("Speed Challenge: See and Sign")]
        [SerializeField, Tooltip("Shown only in See and Sign (target, camera, status, Skip).")] private GameObject seeGroup;
        [SerializeField] private TMP_Text seeTargetLabel;
        [SerializeField] private TMP_Text seeStatusLabel;
        [SerializeField] private DeviceCameraController seeCamera;
        [SerializeField] private GameObject seeCameraPlaceholder;
        [SerializeField] private Button seeSkipButton;

        [Header("Old timer (used when no Game Timer View is set)")]
        [SerializeField] private TMP_Text timerLabel;
        [SerializeField] private Image timerFill;

        private SignQuestionDto[] questions;
        private SignGameAnswers answers;
        private int index;
        private CountdownTimer countdown;
        private SignCameraRound camera;
        private bool running;
        private bool waiting;
        private bool clockStarted;
        private Coroutine advance;

        protected override int MaxHearts => 0;
        protected override bool UsesModes => true;

        private bool Signing => Mode == SeeAndSign;

        public override GameAvailability Availability
        {
            get
            {
                if (seeGroup == null || seeCamera == null)
                    return new GameAvailability(false, "This game's screen needs an update. In Unity, run Idak Sawtak > Fixes > Apply Mixed Sign Games.");
                return base.Availability;
            }
        }

        protected override void Awake()
        {
            base.Awake();
            choices.Chosen += OnChosen;
            if (signImage != null) signImage.gameObject.SetActive(false);
            if (seeSkipButton != null) seeSkipButton.onClick.AddListener(SkipTarget);
            if (seeCamera != null) seeCamera.StateChanged += OnCameraState;
        }

        private int RoundSecondsFor(string option) => option == SeeAndSign ? Settings.seeAndSignSeconds : Settings.watchAndGuessSeconds;

        protected override string SettingsJson(string option) => option == SeeAndSign
            ? SignGameSettings.Json(("round_seconds", Settings.seeAndSignSeconds))
            : SignGameSettings.Json(("round_seconds", Settings.watchAndGuessSeconds), ("choices", Mathf.Min(Settings.watchAndGuessChoices, choices.Capacity)));

        protected override string OptionDetail(string option) => option == SeeAndSign
            ? Loc.T("{0} s · sign each target to the camera", Settings.seeAndSignSeconds)
            : Loc.T("{0} s · pick the meaning of Sima's signs", Settings.watchAndGuessSeconds);

        protected override string VariantOf(string option) =>
            SignDeck.ServerName(SignDeckKind.Mixed) + ":" + option + ":" + Mathf.Clamp(RoundSecondsFor(option), SignGameSettings.MinRoundSeconds, SignGameSettings.MaxRoundSeconds);

        protected override string BestText(SignGameStatDto stat) => Loc.T("{0} correct", stat.best_score);

        protected override bool NeedsSimaFor(SignQuestionDto question) => !Signing;

        protected override void BeginPlay(SignGameSessionDto round)
        {
            questions = round.questions;
            answers = new SignGameAnswers();
            index = 0;
            float seconds = round.round_seconds > 0 ? round.round_seconds : RoundSecondsFor(Mode);
            countdown = new CountdownTimer(seconds);
            running = true;
            waiting = false;
            if (watchObjects != null) foreach (var go in watchObjects) if (go != null) go.SetActive(!Signing);
            if (seeGroup != null) seeGroup.SetActive(Signing);
            if (Signing)
            {
                clockStarted = false;
                if (camera == null) camera = new SignCameraRound(seeCamera);
                if (timer != null) timer.ShowWaiting();
                ShowTarget();
            }
            else
            {
                clockStarted = true;
                Show();
                UpdateTimer();
            }
        }

        protected override void OnStopped()
        {
            base.OnStopped();
            running = false;
            if (advance != null) { StopCoroutine(advance); advance = null; }
            if (seeCamera != null) seeCamera.StopCamera();
            camera?.Dispose();
            camera = null;
        }

        private void OnDisable()
        {
            if (seeCamera != null) seeCamera.StopCamera();
            camera?.Dispose();
            camera = null;
        }

        protected override void Update()
        {
            base.Update();
            if (!running) return;
            if (Signing) UpdateSigning();
            else
            {
                bool finished = countdown.Tick(Time.unscaledDeltaTime);
                UpdateTimer();
                if (finished) End();
            }
        }

        private void End()
        {
            if (!running) return;
            running = false;
            choices.Lock();
            camera?.End();
            CompleteRound(true, answers);
        }

        private void Show()
        {
            if (index >= questions.Length) { End(); return; }
            var q = questions[index];
            var labels = new List<string>();
            foreach (var option in q.options) labels.Add(SignDeck.Display(option));
            choices.Show(labels);
            waiting = false;
            SetProgressText(Loc.T("{0} correct · {1} answered", Session.Correct, Session.Answered), 1f - countdown.Fraction);
            ShowSign(q.target);
        }

        private void OnChosen(int chosen)
        {
            if (!running || waiting || Signing) return;
            waiting = true;
            var q = questions[index];
            int correct = Array.IndexOf(q.options, q.target);
            answers.Choice(index, q.options[chosen]);
            choices.Reveal(chosen, correct);
            if (chosen == correct) { Session.RecordCorrect(); feedback.ShowCorrect("+1"); }
            else { Session.RecordMistake(); feedback.ShowMixed(Loc.T("It was {0}", Loc.T(SignDeck.Display(q.target))), false); }
            RefreshHud();
            advance = StartCoroutine(AdvanceAfterDelay(Settings.speedAdvanceSeconds, () => { index++; Show(); }));
        }

        private IEnumerator AdvanceAfterDelay(float seconds, Action next)
        {
            yield return new WaitForSecondsRealtime(seconds);
            advance = null;
            if (!running) yield break;
            feedback.Hide();
            next();
        }

        private string ModelFor(SignQuestionDto q)
        {
            if (!string.IsNullOrEmpty(q.model_key)) return q.model_key;
            var category = SignDeck.CategoryOf(q.target);
            return category.HasValue ? SignDeck.ModelKey(category.Value) : null;
        }

        private void ShowTarget()
        {
            if (index >= questions.Length) { End(); return; }
            var q = questions[index];
            waiting = false;
            if (seeTargetLabel != null) ArabicText.ApplyAuto(seeTargetLabel, SignDeck.Display(q.target));
            bool ready = camera.Begin(q.target, ModelFor(q));
            SetSeeStatus(ready ? "Getting the camera ready…" : camera.Problem);
            SetProgressText(Loc.T("{0} signed · {1} skipped", Session.Correct, Session.Mistakes), clockStarted ? 1f - countdown.Fraction : 0f);
        }

        private void UpdateSigning()
        {
            if (!clockStarted && camera.Ready)
            {
                clockStarted = true;
                SetSeeStatus("Show your hand to the camera");
            }
            if (!clockStarted)
            {
                if (camera.CameraRunning && !camera.RecognizerReady) SetSeeStatus(camera.Problem);
                else if (camera.CameraRunning && camera.RecognizerReady) camera.Step();
                return;
            }
            if (camera.Ready || waiting)
            {
                bool finished = countdown.Tick(Time.unscaledDeltaTime);
                ShowTimer(countdown);
                if (finished) { End(); return; }
            }
            if (waiting) return;

            switch (camera.Step())
            {
                case SignCameraRound.Outcome.Accepted:
                    Signed(camera.Timer.AcceptedConfidence);
                    return;
                case SignCameraRound.Outcome.WrongReading:
                    SetSeeStatus("That's a different sign. Try again");
                    return;
            }
            var r = camera.LastResult;
            if (r.Status == SignRecognitionStatus.NoHand) SetSeeStatus("Show your hand to the camera");
            else if (r.Status == SignRecognitionStatus.Recognized || r.Status == SignRecognitionStatus.Collecting) SetSeeStatus("Hold your sign steady");
        }

        private void Signed(float confidence)
        {
            waiting = true;
            if (camera.ModelVersion != null) answers.Recognized(index, camera.ModelKey, camera.ModelVersion, questions[index].target, confidence);
            else answers.Skipped(index);
            camera.End();
            Session.RecordCorrect();
            RefreshHud();
            feedback.ShowCorrect("+1");
            SetSeeStatus("");
            advance = StartCoroutine(AdvanceAfterDelay(Settings.signedAdvanceSeconds, () => { index++; ShowTarget(); }));
        }

        private void SkipTarget()
        {
            if (!running || waiting || !Signing || questions == null) return;
            answers.Skipped(index);
            camera.End();
            Session.RecordMistake();
            RefreshHud();
            index++;
            ShowTarget();
        }

        private void OnCameraState(DeviceCameraState state)
        {
            if (seeCameraPlaceholder != null) seeCameraPlaceholder.SetActive(state != DeviceCameraState.Running);
            if (!running || !Signing) return;
            switch (state)
            {
                case DeviceCameraState.RequestingPermission: SetSeeStatus("Waiting for camera permission…"); break;
                case DeviceCameraState.Starting: SetSeeStatus("Starting the camera…"); break;
                case DeviceCameraState.PermissionDenied:
                    SetSeeStatus(seeCamera != null && seeCamera.PermissionBlocked ? DeviceCameraController.BlockedNoButtonMessage
                        : "Camera access is off. Allow the camera when your phone asks, or turn it on in your phone's Settings.");
                    break;
                case DeviceCameraState.NoCamera: SetSeeStatus("No camera was found on this device."); break;
                case DeviceCameraState.Failed: SetSeeStatus("The camera couldn't start. It will try again with the next sign."); break;
            }
        }

        private void SetSeeStatus(string text)
        {
            if (seeStatusLabel != null) seeStatusLabel.text = text;
        }

        private void UpdateTimer()
        {
            if (timer != null) { ShowTimer(countdown); return; }
            if (timerLabel != null) timerLabel.text = Mathf.CeilToInt(countdown.Remaining) + "s";
            if (timerFill != null) timerFill.fillAmount = countdown.Fraction;
        }
    }
}
