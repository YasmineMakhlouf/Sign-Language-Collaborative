using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.Learning.Recognition;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class CameraChallengeGame : SignGameBase
    {
        [Header("Camera Challenge")]
        [SerializeField] private TMP_Text targetLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Button nextButton;

        [Header("Camera (Apply Sign Games adds these)")]
        [SerializeField] private DeviceCameraController deviceCamera;
        [SerializeField] private GameObject cameraPlaceholder;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button skipButton;

        [Header("Old webcam preview (hidden; replaced by the camera above)")]
        [SerializeField] private RawImage preview;
        [SerializeField] private AspectRatioFitter previewFitter;
        [SerializeField] private Image targetImage;
        [SerializeField] private Button checkButton;

        private SignQuestionDto[] questions;
        private SignGameAnswers answers;
        private SignCameraRound camera;
        private CountdownTimer countdown;
        private int index;
        private float messageUntil;
        private bool answered;
        private Learning.Character.SignRevealView reveal;

        protected override bool NeedsSima => false;

        public override GameAvailability Availability
        {
            get
            {
                if (deviceCamera == null) return new GameAvailability(false, "This game's camera needs an update. In Unity, run Idak Sawtak > Fixes > Apply Sign Games.");
                return base.Availability;
            }
        }

        protected override void Awake()
        {
            base.Awake();
            nextButton.onClick.AddListener(Next);
            if (retryButton != null) retryButton.onClick.AddListener(Retry);
            if (skipButton != null) skipButton.onClick.AddListener(Skip);
            if (deviceCamera != null) deviceCamera.StateChanged += OnCameraState;
            if (preview != null) preview.gameObject.SetActive(false);
            if (checkButton != null) checkButton.gameObject.SetActive(false);
            if (targetImage != null) targetImage.gameObject.SetActive(false);
        }

        protected override string SettingsJson(string option) =>
            SignGameSettings.Json(("question_seconds", Settings.CameraSeconds(option)));

        protected override string OptionDetail(string option) => Loc.T("{0} s per sign", Settings.CameraSeconds(option));

        protected override string BestText(SignGameStatDto stat) => Loc.T("{0} of 5 signs", stat.best_score / 20);

        protected override void BeginPlay(SignGameSessionDto round)
        {
            questions = round.questions;
            answers = new SignGameAnswers();
            index = 0;
            if (camera == null) camera = new SignCameraRound(deviceCamera);
            Show();
        }

        protected override void OnStopped()
        {
            base.OnStopped();
            HideReveal();
            if (deviceCamera != null) deviceCamera.StopCamera();
            camera?.Dispose();
            camera = null;
            countdown = null;
        }

        private void OnDisable() => OnStopped();

        private string ModelFor(SignQuestionDto q)
        {
            if (!string.IsNullOrEmpty(q.model_key)) return q.model_key;
            var category = SignDeck.CategoryOf(q.target);
            return category.HasValue ? SignDeck.ModelKey(category.Value) : Round.model_key;
        }

        private void Show()
        {
            var q = questions[index];
            SetProgress(index, questions.Length);
            if (targetLabel != null) ArabicText.ApplyAuto(targetLabel, SignDeck.Display(q.target));
            nextButton.gameObject.SetActive(false);
            feedback.Hide();
            HideReveal();
            answered = false;
            StartAttempt();
        }

        private void StartAttempt()
        {
            var q = questions[index];
            bool ready = camera.Begin(q.target, ModelFor(q), Learning.Quiz.CameraQuestionTimer.QuizAttempts);
            countdown = null;
            messageUntil = 0f;
            if (timer != null) timer.ShowWaiting();
            if (skipButton != null) skipButton.gameObject.SetActive(!ready);
            if (retryButton != null) retryButton.gameObject.SetActive(true);
            SetStatus(ready ? "Getting the camera ready…" : camera.Problem);
        }

        private void Retry()
        {
            if (answered || questions == null) return;
            if (deviceCamera != null && deviceCamera.PermissionBlocked)
            {
                deviceCamera.StartOrOpenSettings();
                return;
            }
            if (camera.Timer == null) StartAttempt();
            else camera.Restart();
            SetStatus("Let's try again. Hold your sign steady");
        }

        protected override void Update()
        {
            base.Update();
            if (answered || camera == null || camera.Timer == null) return;

            if (countdown == null && camera.Ready)
            {
                countdown = new CountdownTimer(Round.question_seconds > 0 ? Round.question_seconds : Settings.CameraSeconds(Difficulty));
                SetStatus("Show your hand to the camera");
            }
            if (countdown != null)
            {
                bool finished = countdown.Tick(Time.unscaledDeltaTime);
                ShowTimer(countdown);
                if (finished) { TimeUp(); return; }
            }

            float now = Time.unscaledTime;
            switch (camera.Step())
            {
                case SignCameraRound.Outcome.Accepted:
                    Solved(camera.Timer.AcceptedConfidence);
                    return;
                case SignCameraRound.Outcome.WrongReading:
                    SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.Incorrect);
                    SetStatus(Loc.T("Not quite. You have one more try."));
                    messageUntil = now + 2.5f;
                    break;
                case SignCameraRound.Outcome.Failed:
                    Missed();
                    return;
            }
            if (camera.Timer.SkipAvailable && skipButton != null && !skipButton.gameObject.activeSelf) skipButton.gameObject.SetActive(true);
            if (countdown == null || now < messageUntil) return;
            var r = camera.LastResult;
            SetStatus(r.Status == SignRecognitionStatus.NoHand ? (camera.Timer.ShowNoHandTips
                          ? "Keep your whole hand in the frame, in good light"
                          : "Show your hand to the camera")
                      : r.Status == SignRecognitionStatus.Unknown ? "Try again. Sign slowly and clearly"
                      : "Hold your sign steady");
        }

        private void Solved(float confidence)
        {
            answered = true;
            var q = questions[index];
            Session.RecordCorrect();
            if (camera.ModelVersion != null) answers.Recognized(index, camera.ModelKey, camera.ModelVersion, q.target, confidence);
            else answers.Skipped(index);
            feedback.ShowCorrect("Great job! Sign recognized!");
            EndQuestion();
        }

        private void Missed()
        {
            if (answered || questions == null) return;
            answered = true;
            var q = questions[index];
            Session.RecordMistake();
            answers.Skipped(index);
            feedback.ShowWrong(Loc.T("Not quite. The correct sign is {0}.", Loc.T(SignDeck.Display(q.target))));
            if (deviceCamera != null) deviceCamera.StopCamera();
            reveal = Learning.Character.SignRevealView.Show(deviceCamera != null && deviceCamera.Viewport != null ? deviceCamera.Viewport : (RectTransform)transform,
                                                           Sima, q.target, SignDeck.Display(q.target));
            EndQuestion();
        }

        private void HideReveal()
        {
            if (reveal != null) reveal.Hide();
            reveal = null;
        }

        private void TimeUp()
        {
            if (answered || questions == null) return;
            answered = true;
            Session.RecordMistake();
            answers.Skipped(index);
            feedback.ShowWrong(Loc.T("Time's up! It was {0}", Loc.T(SignDeck.Display(questions[index].target))));
            EndQuestion();
        }

        private void Skip()
        {
            if (answered || questions == null) return;
            answered = true;
            Session.RecordMistake();
            answers.Skipped(index);
            feedback.ShowWrong("Skipped. You'll get it next time!");
            EndQuestion();
        }

        private void EndQuestion()
        {
            camera?.End();
            countdown = null;
            SetStatus("");
            if (retryButton != null) retryButton.gameObject.SetActive(false);
            if (skipButton != null) skipButton.gameObject.SetActive(false);
            RefreshHud();
            nextButton.gameObject.SetActive(true);
        }

        private void Next()
        {
            if (!answered) return;
            HideReveal();
            if (Session.OutOfHearts) { CompleteRound(false, answers); return; }
            index++;
            if (index >= questions.Length) CompleteRound(true, answers);
            else Show();
        }

        private void OnCameraState(DeviceCameraState state)
        {
            if (cameraPlaceholder != null) cameraPlaceholder.SetActive(state != DeviceCameraState.Running);
            bool blocked = state == DeviceCameraState.PermissionDenied && deviceCamera != null && deviceCamera.PermissionBlocked;
            SetRetryLabel(blocked ? DeviceCameraController.OpenSettingsLabel : "Try again");
            if (answered || camera == null || camera.Timer == null) return;
            switch (state)
            {
                case DeviceCameraState.RequestingPermission: SetStatus("Waiting for camera permission…"); break;
                case DeviceCameraState.Starting: SetStatus("Starting the camera…"); break;
                case DeviceCameraState.PermissionDenied:
                    SetStatus(blocked ? DeviceCameraController.BlockedMessage : "Camera access is off. Allow it in your phone's Settings, then tap Try again.");
                    break;
                case DeviceCameraState.NoCamera: SetStatus("No camera was found on this device."); break;
                case DeviceCameraState.Failed: SetStatus("The camera couldn't start. Tap Try again."); break;
            }
        }

        private void SetStatus(string text)
        {
            if (statusLabel != null) statusLabel.text = text;
        }

        private void SetRetryLabel(string text)
        {
            var label = retryButton != null ? retryButton.GetComponentInChildren<TMP_Text>(true) : null;
            if (label != null && label.text != text) label.text = text;
        }
    }
}
