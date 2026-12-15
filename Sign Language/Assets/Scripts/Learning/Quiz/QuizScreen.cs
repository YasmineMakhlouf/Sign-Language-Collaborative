using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Games;
using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Learning.Lessons;
using SawtakBeidak.Learning.Recognition;
using SawtakBeidak.Theming;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.Learning.Quiz
{
    public class QuizScreen : MonoBehaviour
    {
        private enum Phase { Loading, Intro, Demo, Starting, Question, Answered, Results }

        [Header("Character (saved in the scene)")]
        [SerializeField] private SignCharacterController sceneCharacter;
        [SerializeField] private CharacterOrbitCamera characterOrbit;

        [Header("Behaviour")]
        [SerializeField, Tooltip("Off = A–D tiles without pictures; tapping a tile shows the sign large (fallback).")]
        private bool useThumbnails = true;
        [SerializeField, Min(64)] private int thumbnailSize = 256;
        [SerializeField, Tooltip("Development only (Editor / Development builds): hand points on the camera preview.")]
        private bool showDiagnostics = true;
        [SerializeField, Min(0.3f)] private float autoAdvanceSeconds = 1.2f;

        [Header("Layout (saved in the scene)")]
        [SerializeField] private RectTransform layoutRoot;
        [SerializeField] private Button backButton;
        [SerializeField] private HeartsView hearts;
        [SerializeField] private RectTransform progressFill;
        [SerializeField] private TMP_Text progressLabel;
        [SerializeField] private TMP_Text promptLabel;
        [SerializeField] private GameObject characterCard;
        [SerializeField] private RawImage characterImage;
        [SerializeField] private TMP_Text characterHint;
        [SerializeField] private GameObject cameraCard;
        [SerializeField] private DeviceCameraController deviceCamera;
        [SerializeField] private GameObject cameraPlaceholder;
        [SerializeField] private TMP_Text targetNumberLabel;
        [SerializeField] private GameObject numberRow;
        [SerializeField] private Button[] numberButtons = new Button[4];
        [SerializeField] private Image[] numberFaces = new Image[4];
        [SerializeField] private TMP_Text[] numberLabels = new TMP_Text[4];
        [SerializeField] private GameObject thumbRow;
        [SerializeField] private Button[] thumbButtons = new Button[4];
        [SerializeField] private Image[] thumbFrames = new Image[4];
        [SerializeField] private RawImage[] thumbImages = new RawImage[4];
        [SerializeField] private TMP_Text[] thumbLetters = new TMP_Text[4];
        [SerializeField] private Image feedbackPill;
        [SerializeField] private TMP_Text feedbackLabel;
        [SerializeField] private Button skipButton;
        [SerializeField] private TMP_Text skipLabel;
        [SerializeField] private Button primaryButton;
        [SerializeField] private TMP_Text primaryLabel;

        [Header("Panels (saved in the scene)")]
        [SerializeField] private GameObject introPanel;
        [SerializeField] private TMP_Text introTitle;
        [SerializeField] private TMP_Text introMessage;
        [SerializeField] private Button startButton;
        [SerializeField] private TMP_Text startLabel;
        [SerializeField] private Button introBackButton;
        [SerializeField] private GameObject promptPanel;
        [SerializeField] private Button keepTryingButton;
        [SerializeField] private Button promptSkipButton;
        [SerializeField] private GameObject leavePanel;
        [SerializeField] private Button stayButton;
        [SerializeField] private Button leaveButton;
        [SerializeField] private GameObject resultsPanel;
        [SerializeField] private TMP_Text resultsTitle;
        [SerializeField] private TMP_Text resultsScore;
        [SerializeField] private TMP_Text resultsDetails;
        [SerializeField] private StarRatingView resultsStars;
        [SerializeField] private TMP_Text resultsSave;
        [SerializeField] private Button retrySaveButton;
        [SerializeField] private Button retryQuizButton;
        [SerializeField] private Button resultsBackButton;
        [SerializeField] private GameObject statePanel;
        [SerializeField] private TMP_Text stateTitle;
        [SerializeField] private TMP_Text stateMessage;
        [SerializeField] private RectTransform stateSpinner;
        [SerializeField] private Button statePrimaryButton;
        [SerializeField] private TMP_Text statePrimaryLabel;
        [SerializeField] private Button stateBackButton;

        private static readonly string[] Letters = { "A", "B", "C", "D" };

        private AppUiStyle style;
        private Phase phase = Phase.Loading;
        private LessonContent content;
        private QuizSession quiz;
        private SignRecognitionSession recognition;
        private LandmarkOverlay landmarkOverlay;
        private CameraQuestionTimer timer;
        private MatchingState matching;
        private RenderTexture[] thumbnails;
        private Action stateRetry;

        private readonly ExerciseOption[] numberOptions = new ExerciseOption[4];
        private readonly ExerciseOption[] tileOptions = new ExerciseOption[4];
        private readonly string[] tileSigns = new string[4];
        private int selectedNumber = -1;
        private int selectedTile = -1;
        private float lastStepTime = -1f;
        private float advanceAt = -1f;
        private float messageUntil;
        private bool saving;
        private bool pendingSave;
        private bool preparingTiles;
        private Coroutine tilesRoutine;
        private string revealSign;
        private string attemptKey;
        private float revealReplayAt = -1f;
        private bool retryMode;
        private Exercise retryExercise;
        private ExerciseAnswer retryAnswer;
        private string retryKey;
        private bool retrySaving;
        private Action retryPrimary;


        private void Start()
        {
            style = AppUiStyle.Load();
            if (layoutRoot == null || statePanel == null || primaryButton == null || introPanel == null || resultsPanel == null)
            {
                Debug.LogError("[Quiz] The quiz layout saved in Quiz.unity is incomplete. Run Idak Sawtak > Quiz > Build Quiz Scene.");
                enabled = false;
                return;
            }
            Wire();
            if (sceneCharacter != null && sceneCharacter.Build()) characterImage.texture = sceneCharacter.Texture;
            else Debug.LogWarning("[Quiz] Sima not shown: " + (sceneCharacter != null ? sceneCharacter.Problem : "no stage in the scene"));
            ThemeManager.ApplyTo(gameObject);
            _ = LoadAsync();
        }

        private void Wire()
        {
            backButton.onClick.AddListener(OnBack);
            primaryButton.onClick.AddListener(OnPrimary);
            skipButton.onClick.AddListener(SkipCameraQuestion);
            startButton.onClick.AddListener(() => _ = StartAttemptAsync());
            introBackButton.onClick.AddListener(Leave);
            keepTryingButton.onClick.AddListener(() => { timer?.KeepTrying(); promptPanel.SetActive(false); });
            promptSkipButton.onClick.AddListener(() => { promptPanel.SetActive(false); SkipCameraQuestion(); });
            stayButton.onClick.AddListener(() => leavePanel.SetActive(false));
            leaveButton.onClick.AddListener(Leave);
            retrySaveButton.onClick.AddListener(() => _ = SaveAsync());
            retryQuizButton.onClick.AddListener(() => _ = StartAttemptAsync());
            resultsBackButton.onClick.AddListener(Leave);
            statePrimaryButton.onClick.AddListener(() => stateRetry?.Invoke());
            stateBackButton.onClick.AddListener(Leave);
            for (int i = 0; i < 4; i++)
            {
                int index = i;
                numberButtons[i].onClick.AddListener(() => OnNumber(index));
                thumbButtons[i].onClick.AddListener(() => OnTile(index));
            }
            if (deviceCamera != null) deviceCamera.StateChanged += OnCameraState;

            foreach (var panel in new[] { introPanel, promptPanel, leavePanel, resultsPanel, statePanel }) panel.SetActive(false);
        }

        private void OnDestroy()
        {
            if (retryMode) MistakeRetry.Clear();
            recognition?.Dispose();
            recognition = null;
            if (thumbnails != null)
                foreach (var t in thumbnails)
                    if (t != null) { t.Release(); Destroy(t); }
        }

        private void Leave()
        {
            if (deviceCamera != null) deviceCamera.StopCamera();
            if (sceneCharacter != null) sceneCharacter.StopSign();
            if (retryMode) MistakeRetry.Clear();
            LessonNavigation.Close();
        }

        private async Task LoadAsync()
        {
            phase = Phase.Loading;
            retryMode = MistakeRetry.Active;
            ShowState(retryMode ? "Loading your question…" : "Loading quiz…", null, null, loading: true);
            try
            {
                var learning = LearningService.Create();
                if (learning == null) { ShowState("Can't load the quiz", "Accounts aren't connected in this build.", null); return; }
                string userId = await learning.GetUserIdAsync();
                if (this == null) return;
                if (userId == null) { ShowState("Please log in", "Log in to take the quiz.", null); return; }

                string lessonId = retryMode ? MistakeRetry.LessonId : LessonNavigation.SelectedLessonId;
                if (string.IsNullOrEmpty(lessonId) && !retryMode)
                {
                    var roadmap = await learning.LoadRoadmapAsync();
                    if (roadmap.Success)
                        foreach (var unit in roadmap.Value.Units)
                            foreach (var l in unit.Lessons)
                                if (lessonId == null && l.Lesson.IsQuiz) lessonId = l.Lesson.Id;
                }
                if (this == null) return;
                if (lessonId == null) { ShowState("Quiz not found", "No published quiz is available yet.", null); return; }

                var result = await learning.Content.GetLessonContentAsync(lessonId);
                if (this == null) return;
                if (!result.Success) { ShowState("Couldn't load the quiz", ErrorText(result.Error), () => _ = LoadAsync()); return; }
                if (result.Value == null || result.Value.GradedCount == 0) { ShowState("Quiz not available", "This quiz has no questions yet.", null); return; }

                content = result.Value;
                if (retryMode) { PrepareRetry(); return; }
                if (content.Exercises.Exists(e => e.IsGraded && !e.IsCamera && e.Options.Exists(o => o.IsCorrect == null)))
                {
                    ShowState("Quiz not available", "The answers can't be checked on this device.", null);
                    return;
                }
                ShowIntro(null);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (this != null) ShowState("Couldn't load the quiz", "Something went wrong. Please try again.", () => _ = LoadAsync());
            }
        }

        private void ShowIntro(string problem)
        {
            phase = Phase.Intro;
            HideState();
            resultsPanel.SetActive(false);
            introPanel.SetActive(true);
            introPanel.transform.SetAsLastSibling();
            int count = content.GradedCount;
            introTitle.text = content.Lesson.Title;
            int required = QuizSession.EffectiveRequiredCorrect(count, content.Lesson.PassingScore, content.Lesson.MaxMistakes);
            string percent = QuizSession.ExactPassingScore(content.Lesson.PassingScore).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            string rules = Loc.T("Final quiz · {0} questions · {1} hearts", count, content.Lesson.MaxMistakes) + "\n" +
                           Loc.T("Pass: at least {0} of {1} correct ({2}% minimum, finishing with a heart left).", required, count, percent) + "\n" +
                           Loc.T("You'll sign some " + SignNoun + "s with your camera.");
            introMessage.text = problem == null ? rules : rules + "\n\n<color=#FF7A8A>" + Loc.T(problem) + "</color>";
            startLabel.text = problem == null ? "Start quiz"
                : deviceCamera != null && deviceCamera.PermissionBlocked ? DeviceCameraController.OpenSettingsLabel : "Try again";
            startButton.interactable = true;
        }

        private async Task StartAttemptAsync()
        {
            if (phase == Phase.Starting) return;
            var cameraQuestion = content.Exercises.Find(e => e.IsCamera);
            phase = Phase.Starting;
            resultsPanel.SetActive(false);
            introPanel.SetActive(true);
            introPanel.transform.SetAsLastSibling();
            startButton.interactable = false;
            introMessage.text = "Getting the camera ready…";

            if (cameraQuestion != null)
            {
                var camera = await StartCameraAsync(cameraQuestion);
                if (this == null) return;
                if (camera.RecognitionMissing)
                {
                    ShowIntro("This quiz needs sign checking, which isn't available on this device right now.");
                    return;
                }
                if (camera.Problem != null)
                {
                    ShowIntro(Loc.T("This quiz needs the camera.") + " " + Loc.T(camera.Problem));
                    return;
                }
            }

            introPanel.SetActive(false);
            quiz = new QuizSession(content, Environment.TickCount);
            attemptKey = Guid.NewGuid().ToString();
            pendingSave = false;
            Debug.Log($"[Quiz] Attempt started: {quiz.Questions.Count} questions, {quiz.Hearts} hearts, pass {quiz.Lesson.PassingScore}%.");

            ShowQuestion();
        }

        private readonly struct CameraStart
        {
            public readonly bool RecognitionMissing;
            public readonly string Problem;
            public CameraStart(bool recognitionMissing, string problem) { RecognitionMissing = recognitionMissing; Problem = problem; }
        }

        private async Task<CameraStart> StartCameraAsync(Exercise cameraQuestion)
        {
            if (recognition == null) recognition = SignRecognitionSession.Create(cameraQuestion.RecognitionModelKey);
            else if (recognition.ModelKey != cameraQuestion.RecognitionModelKey) recognition.SwitchModel(cameraQuestion.RecognitionModelKey);
            if (recognition == null || !recognition.IsReady)
            {
                Debug.LogWarning("[Quiz] Recognition unavailable: " + recognition?.Problem);
                return new CameraStart(true, null);
            }

            if (deviceCamera.PermissionBlocked)
            {
                deviceCamera.StartOrOpenSettings();
                return new CameraStart(false, DeviceCameraController.BlockedMessage);
            }

            cameraCard.SetActive(true);
            characterCard.SetActive(false);
            introPanel.transform.SetAsLastSibling();
            var devices = WebCamTexture.devices;
            Debug.Log($"[Quiz] Camera check: {devices.Length} camera(s) found" +
                      (devices.Length > 0 ? " (" + string.Join(", ", Array.ConvertAll(devices, d => d.name + (d.isFrontFacing ? " [front]" : ""))) + ")" : "") +
                      $"; controller active={deviceCamera.isActiveAndEnabled}, state={deviceCamera.State}.");

            deviceCamera.StartCamera();
            await Task.Yield();
            float waited = 0f;
            while (this != null && waited < 20f && deviceCamera.State != DeviceCameraState.Running &&
                   deviceCamera.State != DeviceCameraState.PermissionDenied && deviceCamera.State != DeviceCameraState.NoCamera &&
                   deviceCamera.State != DeviceCameraState.Failed && deviceCamera.State != DeviceCameraState.Off)
            {
                await Task.Yield();
                waited += Time.unscaledDeltaTime;
            }
            if (this == null) return new CameraStart(false, null);
            Debug.Log($"[Quiz] Camera check finished: state={deviceCamera.State} after {waited:0.0} s.");
            if (deviceCamera.State == DeviceCameraState.Running) return new CameraStart(false, null);

            string why = deviceCamera.State == DeviceCameraState.PermissionDenied
                ? (deviceCamera.PermissionBlocked ? DeviceCameraController.BlockedMessage
                    : "Camera access is off. Allow Idak Sawtak to use the camera in your phone's Settings.")
                : deviceCamera.State == DeviceCameraState.NoCamera ? "No camera was found on this device."
                : deviceCamera.State == DeviceCameraState.Off ? "The camera didn't start (it may be in use by another app)."
                : waited >= 20f ? "The camera took too long to start." : "The camera couldn't start.";
            Debug.LogWarning("[Quiz] The camera didn't start: " + why);
            deviceCamera.StopCamera();
            cameraCard.SetActive(false);
            return new CameraStart(false, why);
        }

        private void PrepareRetry()
        {
            var exercise = content.Exercises.Find(e => e.Id == MistakeRetry.ExerciseId);
            if (exercise == null || !exercise.IsGraded)
            {
                ShowState("Question not available", "This question isn't in the quiz anymore.", null);
                return;
            }
            if (!exercise.IsCamera && exercise.Options.Exists(o => o.IsCorrect == null))
            {
                ShowState("Question not available", "The answers can't be checked on this device.", null);
                return;
            }
            var lesson = content.Lesson;
            var single = new LessonContent
            {
                Lesson = new LessonRecord
                {
                    Id = lesson.Id, UnitId = lesson.UnitId, Title = lesson.Title, Description = lesson.Description, SortOrder = lesson.SortOrder,
                    XpReward = 0, LessonType = lesson.LessonType, MaxMistakes = 0, PassingScore = lesson.PassingScore,
                },
            };
            single.Exercises.Add(exercise);
            content = single;
            retryExercise = exercise;
            if (hearts != null) hearts.gameObject.SetActive(false);
            Debug.Log($"[Quiz] Retrying one mistake: exercise {exercise.Id} ({exercise.Type}{(exercise.IsCamera ? ", camera " + exercise.RecognitionModelKey : "")}).");
            if (exercise.IsCamera) ShowRetryDemo();
            else StartRetryRound();
        }

        private void ShowRetryDemo()
        {
            phase = Phase.Demo;
            HideState();
            quiz = null;
            timer = null;
            advanceAt = -1f;
            if (deviceCamera != null && deviceCamera.State == DeviceCameraState.Running) deviceCamera.StopCamera();
            cameraCard.SetActive(false);
            characterCard.SetActive(true);
            numberRow.SetActive(false);
            thumbRow.SetActive(false);
            skipButton.gameObject.SetActive(false);
            promptPanel.SetActive(false);
            leavePanel.SetActive(false);
            progressLabel.text = "";
            progressFill.anchorMax = new Vector2(0f, 1f);
            string name = Inline(Loc.T(LetterCatalog.Display(retryExercise.ExpectedLabel)));
            promptLabel.isRightToLeftText = false;
            promptLabel.text = Loc.T("Watch Sima sign {0}", name);
            if (characterOrbit != null) characterOrbit.ResetView(instant: true);
            bool shown = sceneCharacter != null && sceneCharacter.ShowSign(retryExercise.ExpectedLabel);
            revealSign = shown ? retryExercise.ExpectedLabel : null;
            revealReplayAt = shown ? Time.unscaledTime + sceneCharacter.SignLength(retryExercise.ExpectedLabel) + 0.7f : -1f;
            characterHint.text = shown ? "Drag to turn · pinch or scroll to zoom" : "Sima's demonstration of this sign is coming soon";
            SetFeedback(Loc.T("Watch Sima, then sign {0} yourself.", name), ThemeRole.TextSecondary);
            primaryLabel.text = "I'm ready";
            primaryButton.gameObject.SetActive(true);
            primaryButton.interactable = true;
        }

        private async Task BeginRetryAsync()
        {
            if (phase != Phase.Demo) return;
            phase = Phase.Starting;
            primaryButton.interactable = false;
            revealSign = null;
            if (sceneCharacter != null) sceneCharacter.StopSign();
            SetFeedback("Getting the camera ready…", ThemeRole.TextSecondary);
            var camera = await StartCameraAsync(retryExercise);
            if (this == null) return;
            if (camera.RecognitionMissing || camera.Problem != null)
            {
                ShowRetryDemo();
                ShowState("Camera unavailable", camera.RecognitionMissing ? RecognitionDiagnostics.UnavailableMessage : camera.Problem,
                          () => { HideState(); _ = BeginRetryAsync(); },
                          deviceCamera.PermissionBlocked ? DeviceCameraController.OpenSettingsLabel : "Try again", "Back");
                return;
            }
            StartRetryRound();
        }

        private void StartRetryRound()
        {
            HideState();
            quiz = new QuizSession(content, Environment.TickCount);
            retryKey = Guid.NewGuid().ToString();
            retryAnswer = null;
            retryPrimary = null;
            revealSign = null;
            if (sceneCharacter != null) sceneCharacter.StopSign();
            ShowQuestion();
        }

        private void OnRetryAnswered(bool correct)
        {
            phase = Phase.Answered;
            timer = null;
            advanceAt = -1f;
            skipButton.gameObject.SetActive(false);
            retryAnswer = quiz.Answers.Count > 0 ? quiz.Answers[quiz.Answers.Count - 1] : null;
            SawtakBeidak.Core.SoundManager.Play(correct ? SawtakBeidak.Core.Sfx.Correct : SawtakBeidak.Core.Sfx.Incorrect);
            RefreshHud();
            if (!correct)
            {
                SetFeedback(RetryWrongText(), ThemeRole.Error);
                if (retryAnswer != null) _ = LogRetryAsync(retryAnswer, retryKey);
                SetRetryPrimary("Try again", StartRetryRound);
                return;
            }
            _ = SaveRetryAsync();
        }

        private async Task LogRetryAsync(ExerciseAnswer answer, string key)
        {
            try
            {
                var result = await MistakeRetry.SubmitAsync(answer, key);
                if (!result.Success) Debug.LogWarning("[Quiz] Couldn't log the retry: " + result.Error);
            }
            catch (Exception e) { Debug.LogException(e); }
        }

        private async Task SaveRetryAsync()
        {
            if (retrySaving || retryAnswer == null) return;
            retrySaving = true;
            string name = RetryAnswerName();
            SetFeedback(Loc.T("Correct! That's {0}.", name) + "\n" + Loc.T("Saving…"), ThemeRole.Success);
            SetRetryPrimary("Saving…", null);
            primaryButton.interactable = false;
            Supabase.SupabaseResult<MistakeRetryResult> result;
            try { result = await MistakeRetry.SubmitAsync(retryAnswer, retryKey); }
            catch (Exception e)
            {
                Debug.LogException(e);
                result = Supabase.SupabaseResult<MistakeRetryResult>.Fail(Supabase.SupabaseErrorKind.Unknown, e.Message);
            }
            if (this == null) return;
            retrySaving = false;

            if (result.Success && result.Value.is_correct)
            {
                SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.LessonComplete);
                SetFeedback(Loc.T("Correct! That's {0}.", name) + "\n" + Loc.T("Mistake fixed. It's no longer in your review list."), ThemeRole.Success);
                SetRetryPrimary("Continue", Leave);
                return;
            }
            if (result.Success)
            {
                Debug.LogWarning("[Quiz] The server didn't accept the retry answer as correct.");
                SetFeedback("That answer couldn't be confirmed. Please try again.", ThemeRole.Error);
                SetRetryPrimary("Try again", StartRetryRound);
                return;
            }

            Debug.LogWarning("[Quiz] Couldn't save the retry: " + result.Error);
            string reason = result.Error?.Message ?? "";
            if (reason.Contains("mistake_not_found"))
            {
                SetFeedback(Loc.T("Correct! That's {0}.", name) + "\n" + Loc.T("This mistake isn't in your review list anymore."), ThemeRole.Success);
                SetRetryPrimary("Continue", Leave);
                return;
            }
            if (result.Error != null && result.Error.Kind == Supabase.SupabaseErrorKind.NotConfigured)
            {
                SetFeedback(Loc.T("Correct! That's {0}.", name) + "\n" + Loc.T("Fixing mistakes here isn't set up on the server yet, so it stays in your list."), ThemeRole.Error);
                SetRetryPrimary("Continue", Leave);
                return;
            }
            string why = reason.Contains("too_many_retries") ? "Too many tries in a row. Wait a minute, then tap Retry saving."
                : result.Error != null && result.Error.Kind == Supabase.SupabaseErrorKind.Network ? "Can't reach the server. Check your connection, then tap Retry saving."
                : "Your answer wasn't saved. Tap Retry saving.";
            SetFeedback(Loc.T("Correct! That's {0}.", name) + "\n" + Loc.T(why), ThemeRole.Error);
            SetRetryPrimary("Retry saving", () => _ = SaveRetryAsync());
        }

        private void SetRetryPrimary(string label, Action action)
        {
            retryPrimary = action;
            primaryLabel.text = label;
            primaryButton.gameObject.SetActive(true);
            primaryButton.interactable = action != null;
        }

        private string RetryAnswerName()
        {
            var e = retryExercise;
            if (e == null) return "";
            if (e.IsCamera) return Inline(Loc.T(LetterCatalog.Display(e.ExpectedLabel)));
            if (e.IsMatching) return Loc.T("all pairs matched");
            var right = e.Options.Find(o => o.IsCorrect == true);
            return Inline(Loc.T(LetterCatalog.Display(right?.Text ?? "")));
        }

        private string RetryWrongText()
        {
            var e = retryExercise;
            var a = retryAnswer;
            string expected = RetryAnswerName();
            if (e != null && e.IsCamera)
            {
                if (a == null || a.CameraSkipped || string.IsNullOrEmpty(a.RecognizedLabel))
                    return Loc.T("The correct sign is {0}. Watch Sima, then try again.", expected);
                return Loc.T("Expected {0}, but the camera saw {1}. Watch Sima, then try again.", expected,
                             Inline(Loc.T(LetterCatalog.Display(a.RecognizedLabel))));
            }
            if (e != null && e.IsMatching) return Loc.T("Not quite: a pair was wrong first. Try the whole question again.");
            return Loc.T("Not quite. The correct answer is {0}. Try again.", expected);
        }

        private string SkipText => retryMode ? "Show me the sign" : "Skip (−1 heart)";

        private void ShowQuestion()
        {
            var e = quiz.Current;
            if (e == null) { _ = ShowResultsAsync(); return; }
            phase = Phase.Question;
            selectedNumber = selectedTile = -1;
            matching = null;
            if (tilesRoutine != null) { StopCoroutine(tilesRoutine); tilesRoutine = null; }
            preparingTiles = false;
            characterImage.enabled = true;
            timer = null;
            revealSign = null;
            SawtakBeidak.Core.SoundManager.Stop(SawtakBeidak.Core.Sfx.Correct);
            advanceAt = -1f;
            messageUntil = 0f;
            promptPanel.SetActive(false);
            leavePanel.SetActive(false);
            skipButton.gameObject.SetActive(false);
            primaryButton.gameObject.SetActive(false);
            RefreshHud();

            if (e.IsCamera) ShowCameraQuestion(e);
            else
            {
                if (deviceCamera != null && deviceCamera.State == DeviceCameraState.Running) deviceCamera.StopCamera();
                cameraCard.SetActive(false);
                characterCard.SetActive(true);
                if (characterOrbit != null) characterOrbit.ResetView(instant: true);

                string format = e.AnswerFormat ?? (e.IsMatching ? "match" : e.Type == "multiple_choice" ? "sign" : "number");
                if (e.IsMatching) ShowMatching(e);
                else if (format == "sign") ShowSignChoice(e);
                else ShowNumberChoice(e);
            }
        }

        private void ShowCameraQuestion(Exercise e)
        {
            bool letter = LetterCatalog.IsLetter(e.ExpectedLabel);
            characterCard.SetActive(false);
            if (sceneCharacter != null) sceneCharacter.StopSign();
            cameraCard.SetActive(true);
            numberRow.SetActive(false);
            thumbRow.SetActive(false);
            if (letter) SetLabel(promptLabel, string.IsNullOrWhiteSpace(e.Prompt) ? "Sign this letter" : e.Prompt);
            else if (HealthCatalog.IsHealthSign(e.ExpectedLabel)) SetLabel(promptLabel, string.IsNullOrWhiteSpace(e.Prompt) ? "Sign this word" : e.Prompt);
            else promptLabel.text = "Sign this number";
            SignBadgeLayout.Show(targetNumberLabel, LetterCatalog.Display(e.ExpectedLabel), style != null ? style.roundedRect : null);
            string problem = null;
            if (recognition == null) recognition = SignRecognitionSession.Create(e.RecognitionModelKey);
            else if (recognition.ModelKey != e.RecognitionModelKey) recognition.SwitchModel(e.RecognitionModelKey);
            if (recognition == null || recognition.Model == null || !recognition.IsReady || recognition.ModelKey != e.RecognitionModelKey)
                problem = RecognitionDiagnostics.UnavailableMessage;

            recognition?.Reset();
            if (landmarkOverlay != null) landmarkOverlay.Clear();
            timer = new CameraQuestionTimer(e.ExpectedLabel, CameraQuestionTimer.QuizAttempts);
            lastStepTime = -1f;
            if (deviceCamera.State != DeviceCameraState.Running) deviceCamera.StartCamera();
            if (problem != null)
            {
                Debug.LogError($"[Quiz] Camera question {e.Id}: model {e.RecognitionModelKey} isn't usable: {recognition?.Problem}");
                timer = null;
                SetFeedback(problem, ThemeRole.Error);
                skipLabel.text = SkipText;
                skipButton.gameObject.SetActive(true);
                return;
            }
            SetFeedback("Show your hand to the camera.", ThemeRole.TextSecondary);
        }

        private void ShowNumberChoice(Exercise e)
        {
            bool letter = e.Sign != null && LetterCatalog.IsLetter(e.Sign.Label);
            bool health = e.Sign != null && HealthCatalog.IsHealthSign(e.Sign.Label);
            SetLabel(promptLabel, !string.IsNullOrWhiteSpace(e.Prompt) ? e.Prompt
                : letter ? "Which letter is Sima signing?" : health ? "Which word is Sima signing?" : "Which number is Sima signing?");
            thumbRow.SetActive(false);
            numberRow.SetActive(true);
            var options = Shuffled(e.Options);
            for (int i = 0; i < 4; i++) SetNumberButton(i, i < options.Count ? options[i] : null, ThemeRole.Pill, true);
            bool shown = e.Sign != null && sceneCharacter != null && sceneCharacter.ShowSign(e.Sign.Label);
            characterHint.text = shown ? "Drag to turn · pinch or scroll to zoom" : "This sign's demonstration isn't available.";
            SetFeedback(letter ? "Choose the letter." : health ? "Choose the word." : "Choose the number.", ThemeRole.TextSecondary);
        }

        private void ShowSignChoice(Exercise e)
        {
            SetLabel(promptLabel, e.Prompt);
            numberRow.SetActive(false);
            var options = Shuffled(e.Options);
            for (int i = 0; i < 4; i++)
            {
                tileOptions[i] = i < options.Count ? options[i] : null;
                tileSigns[i] = tileOptions[i]?.Text;
            }
            PrepareTiles();
            characterHint.text = "Tap a sign to see it larger";
            primaryLabel.text = "Check";
            primaryButton.gameObject.SetActive(true);
            primaryButton.interactable = false;
            SetFeedback("Pick the sign, then tap Check.", ThemeRole.TextSecondary);
        }

        private void ShowMatching(Exercise e)
        {
            SetLabel(promptLabel, string.IsNullOrWhiteSpace(e.Prompt) ? "Match each number to its sign." : e.Prompt);
            matching = new MatchingState(e);
            var numbers = Shuffled(e.Options);
            for (int i = 0; i < 4; i++) SetNumberButton(i, i < numbers.Count ? numbers[i] : null, ThemeRole.Pill, true);
            numberRow.SetActive(true);
            var signs = Shuffled(e.Options);
            for (int i = 0; i < 4; i++)
            {
                tileOptions[i] = null;
                tileSigns[i] = i < signs.Count ? signs[i].MatchKey : null;
            }
            PrepareTiles();
            characterHint.text = "Tap a sign to see it larger";
            bool letters = e.Options.Exists(o => LetterCatalog.IsLetter(o.MatchKey));
            bool words = e.Options.Exists(o => HealthCatalog.IsHealthSign(o.MatchKey));
            SetFeedback(letters ? "Tap a letter, then its sign." : words ? "Tap a word, then its sign." : "Tap a number, then its sign.",
                        ThemeRole.TextSecondary);
        }

        private void PrepareTiles()
        {
            if (tilesRoutine != null) StopCoroutine(tilesRoutine);
            tilesRoutine = StartCoroutine(PrepareTilesRoutine(quiz.Current));
        }

        private IEnumerator PrepareTilesRoutine(Exercise forQuestion)
        {
            preparingTiles = true;
            thumbRow.SetActive(true);
            if (useThumbnails && thumbnails == null)
            {
                thumbnails = new RenderTexture[4];
                for (int i = 0; i < 4; i++)
                    thumbnails[i] = new RenderTexture(thumbnailSize, thumbnailSize, 0, RenderTextureFormat.ARGB32) { name = "QuizThumb" + i };
            }
            for (int i = 0; i < 4; i++)
            {
                bool present = tileSigns[i] != null;
                thumbButtons[i].gameObject.SetActive(present);
                thumbButtons[i].interactable = present;
                thumbLetters[i].text = Letters[i];
                SetTileState(i, ThemeRole.Track);
                thumbImages[i].texture = null;
                thumbImages[i].enabled = false;
            }

            var source = sceneCharacter != null ? sceneCharacter.Texture : null;
            if (useThumbnails && source != null)
            {
                string hint = characterHint.text;
                characterImage.enabled = false;
                characterHint.text = "Preparing the signs…";
                for (int i = 0; i < 4; i++)
                {
                    if (tileSigns[i] == null || !sceneCharacter.ShowSign(tileSigns[i])) continue;
                    yield return null;
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    if (quiz == null || quiz.Current != forQuestion) yield break;
                    Graphics.Blit(source, thumbnails[i]);
                    thumbImages[i].texture = thumbnails[i];
                    thumbImages[i].enabled = true;
                }
                sceneCharacter.StopSign();
                characterImage.enabled = true;
                characterHint.text = hint;
            }
            preparingTiles = false;
            tilesRoutine = null;
        }

        private void OnNumber(int i)
        {
            if (phase != Phase.Question || numberOptions[i] == null || (preparingTiles && matching != null)) return;
            var e = quiz.Current;
            if (matching != null)
            {
                if (matching.IsPlaced(numberOptions[i].Id)) return;
                selectedNumber = i;
                for (int n = 0; n < 4; n++)
                    if (numberOptions[n] != null && !matching.IsPlaced(numberOptions[n].Id))
                        SetNumberFace(n, n == i ? ThemeRole.Completed : ThemeRole.Pill);
                if (selectedTile >= 0) TryPair();
                return;
            }

            bool correct = quiz.AnswerChoice(numberOptions[i]);
            for (int n = 0; n < 4; n++)
            {
                if (numberOptions[n] == null) continue;
                numberButtons[n].interactable = false;
                if (numberOptions[n].IsCorrect == true) SetNumberFace(n, ThemeRole.Success);
                else if (n == i) SetNumberFace(n, ThemeRole.Error);
            }
            var right = e.Options.Find(o => o.IsCorrect == true);
            AfterAnswer(correct, correct ? "Correct!" : $"Not quite — Sima signed {Inline(right?.Text)}.");
        }

        private void OnTile(int i)
        {
            if (phase != Phase.Question || tileSigns[i] == null || preparingTiles) return;
            if (matching != null && matching.IsSignUsed(tileSigns[i])) return;
            selectedTile = i;
            if (sceneCharacter != null) sceneCharacter.ShowSign(tileSigns[i]);
            characterHint.text = Loc.T("Sign {0} · drag to turn, pinch or scroll to zoom", Letters[i]);
            for (int t = 0; t < 4; t++)
                if (tileSigns[t] != null && (matching == null || !matching.IsSignUsed(tileSigns[t])))
                    SetTileState(t, t == i ? ThemeRole.Completed : ThemeRole.Track);

            if (matching != null) { if (selectedNumber >= 0) TryPair(); }
            else primaryButton.interactable = true;
        }

        private void TryPair()
        {
            var option = numberOptions[selectedNumber];
            string sign = tileSigns[selectedTile];
            int n = selectedNumber, t = selectedTile;
            selectedNumber = selectedTile = -1;

            if (matching.TryPair(option, sign, out bool firstMistake))
            {
                SetNumberFace(n, ThemeRole.Success);
                numberButtons[n].interactable = false;
                SetTileState(t, ThemeRole.Success);
                thumbButtons[t].interactable = false;
                if (sceneCharacter != null) sceneCharacter.StopSign();
                if (matching.IsComplete)
                {
                    quiz.AnswerMatching(matching);
                    bool correct = !matching.HadWrongPair;
                    AfterAnswer(correct, correct ? "All matched!" : "All matched — one pair was wrong first, so this question counts as a mistake.");
                }
                else SetFeedback("Match! Keep going.", ThemeRole.Success);
                return;
            }

            SetNumberFace(n, ThemeRole.Error);
            SetTileState(t, ThemeRole.Error);
            RefreshHud();
            if (firstMistake && quiz.HeartsLeft - 1 <= 0)
            {
                quiz.AnswerMatching(matching);
                AfterAnswer(false, "Not a match — that was your last heart.");
                return;
            }
            SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.Incorrect);
            SetFeedback(firstMistake && !retryMode ? "Not a match — that costs a heart. Try another sign." : "Not a match. Try another sign.", ThemeRole.Error);
            Invoke(nameof(ClearMatchingFlash), 0.6f);
        }

        private void ClearMatchingFlash()
        {
            if (matching == null || phase != Phase.Question) return;
            for (int n = 0; n < 4; n++)
                if (numberOptions[n] != null && !matching.IsPlaced(numberOptions[n].Id)) SetNumberFace(n, ThemeRole.Pill);
            for (int t = 0; t < 4; t++)
                if (tileSigns[t] != null && !matching.IsSignUsed(tileSigns[t])) SetTileState(t, ThemeRole.Track);
        }

        private void OnPrimary()
        {
            if (phase == Phase.Question && quiz?.Current != null && selectedTile >= 0 && matching == null)
            {
                var picked = tileOptions[selectedTile];
                bool correct = quiz.AnswerChoice(picked);
                for (int t = 0; t < 4; t++)
                {
                    if (tileOptions[t] == null) continue;
                    thumbButtons[t].interactable = false;
                    if (tileOptions[t].IsCorrect == true) SetTileState(t, ThemeRole.Success);
                    else if (t == selectedTile) SetTileState(t, ThemeRole.Error);
                }
                int right = Array.FindIndex(tileOptions, o => o != null && o.IsCorrect == true);
                AfterAnswer(correct, correct ? "Correct!" : $"Not quite — the right sign was {Letters[Math.Max(0, right)]}.");
                return;
            }
            if (phase == Phase.Demo) { _ = BeginRetryAsync(); return; }
            if (retryMode)
            {
                if (phase == Phase.Answered && !retrySaving) retryPrimary?.Invoke();
                return;
            }
            if (phase == Phase.Answered) Advance();
        }

        private void SkipCameraQuestion()
        {
            if (phase != Phase.Question || quiz?.Current == null || !quiz.Current.IsCamera) return;
            promptPanel.SetActive(false);
            quiz.SkipCamera();
            if (retryMode)
            {
                RevealCorrectSign(quiz.Questions[0]);
                AfterAnswer(false, null);
                return;
            }
            AfterAnswer(false, "Skipped — one heart lost.", autoAdvance: true);
        }

        private void AfterAnswer(bool correct, string message, bool autoAdvance = false)
        {
            if (retryMode) { OnRetryAnswered(correct); return; }
            phase = Phase.Answered;
            timer = null;
            skipButton.gameObject.SetActive(false);
            RefreshHud();
            SawtakBeidak.Core.SoundManager.Play(correct ? SawtakBeidak.Core.Sfx.Correct : SawtakBeidak.Core.Sfx.Incorrect);
            SetFeedback(message, correct ? ThemeRole.Success : ThemeRole.Error);
            if (quiz.OutOfHearts) SetFeedback(message + " You've run out of hearts.", ThemeRole.Error);
            if (autoAdvance && !quiz.OutOfHearts)
            {
                advanceAt = Time.unscaledTime + autoAdvanceSeconds;
                primaryButton.gameObject.SetActive(false);
                return;
            }
            primaryLabel.text = quiz.IsOver ? "See results" : "Continue";
            primaryButton.gameObject.SetActive(true);
            primaryButton.interactable = true;
        }

        private void Advance()
        {
            advanceAt = -1f;
            if (quiz.IsOver) { _ = ShowResultsAsync(); return; }
            quiz.Next();
            ShowQuestion();
        }

        private void Update()
        {
            if (stateSpinner != null && stateSpinner.gameObject.activeInHierarchy) stateSpinner.Rotate(0f, 0f, -300f * Time.unscaledDeltaTime);

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                SceneTransition.MarkBackHandled();
                OnBack();
            }

            if (advanceAt > 0f && Time.unscaledTime >= advanceAt) Advance();
            ReplayReveal();
            if (phase != Phase.Question || timer == null || quiz?.Current == null || promptPanel.activeSelf) return;

            var e = quiz.Current;
            if (deviceCamera.State != DeviceCameraState.Running || recognition == null || !recognition.IsReady || !deviceCamera.HasNewFrame) return;
            if (recognition.ModelKey != e.RecognitionModelKey) return;

            recognition.Step(deviceCamera.Frame, deviceCamera.FrameInfo);
            float now = Time.unscaledTime;
            float delta = lastStepTime < 0f ? 0f : Mathf.Min(now - lastStepTime, 0.5f);
            lastStepTime = now;
            var r = recognition.LastResult;

            if (showDiagnostics && RecognitionDiagnostics.Enabled)
            {
                if (landmarkOverlay == null) landmarkOverlay = LandmarkOverlay.Create(deviceCamera.Viewport, deviceCamera, style.bodyFont);
                landmarkOverlay.Show(recognition.LastFrame, r.UsedHands);
            }

            switch (timer.Update(delta, r))
            {
                case CameraQuestionTimer.Event.Accepted:
                    quiz.AnswerCameraRecognized(recognition.ModelKey, recognition.Model.Version, e.ExpectedLabel, timer.AcceptedConfidence);
                    AfterAnswer(true, $"Correct! That's {Inline(LetterCatalog.Display(e.ExpectedLabel))}.", autoAdvance: true);
                    return;
                case CameraQuestionTimer.Event.WrongReading:
                    SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.Incorrect);
                    SetFeedback(retryMode
                                    ? Loc.T("Expected {0}, but the camera saw {1}.", Inline(Loc.T(LetterCatalog.Display(e.ExpectedLabel))),
                                            Inline(Loc.T(LetterCatalog.Display(timer.LastWrongLabel)))) + " " + Loc.T("You have one more try.")
                                    : Loc.T("Not quite. That looked like {0}.", Inline(Loc.T(LetterCatalog.Display(timer.LastWrongLabel)))) + " " +
                                      Loc.T("You have one more try."), ThemeRole.Error);
                    messageUntil = now + 2.5f;
                    break;
                case CameraQuestionTimer.Event.Failed:
                    quiz.AnswerCameraRecognized(recognition.ModelKey, recognition.Model.Version, timer.LastWrongLabel,
                                                Mathf.Clamp01(timer.LastWrongConfidence));
                    RevealCorrectSign(e);
                    AfterAnswer(false, Loc.T("Not quite. The correct sign is {0}.", Inline(Loc.T(LetterCatalog.Display(e.ExpectedLabel)))));
                    return;
                case CameraQuestionTimer.Event.ShowPrompt:
                    if (retryMode) break;
                    promptPanel.SetActive(true);
                    promptPanel.transform.SetAsLastSibling();
                    break;
            }

            if (timer.SkipAvailable && !skipButton.gameObject.activeSelf)
            {
                skipLabel.text = SkipText;
                skipButton.gameObject.SetActive(true);
            }
            if (now < messageUntil) return;
            string hint =
                r.Status == SignRecognitionStatus.NoHand ? (timer.ShowNoHandTips
                    ? "Keep your whole hand in the frame, in good light, palm toward the camera."
                    : "Show your hand to the camera.") :
                r.Status == SignRecognitionStatus.Collecting ? "…" :
                r.Status == SignRecognitionStatus.Uncertain ? "Hold still…" :
                r.Status == SignRecognitionStatus.Unknown ? "Not sure yet. Sign slowly and clearly." :
                r.Label == e.ExpectedLabel ? "Hold it…" : "Hold still…";
            if (showDiagnostics && RecognitionDiagnostics.Enabled)
                hint += $"\n<size=60%>{r.Status} · top {r.ModelTopForDiagnostics ?? "-"} {Mathf.RoundToInt(r.Confidence * 100f)}%</size>";
            SetFeedback(hint, ThemeRole.TextSecondary);
        }

        private void RevealCorrectSign(Exercise e)
        {
            timer = null;
            if (deviceCamera != null) deviceCamera.StopCamera();
            if (landmarkOverlay != null) landmarkOverlay.Clear();
            cameraCard.SetActive(false);
            characterCard.SetActive(true);
            if (characterOrbit != null) characterOrbit.ResetView(instant: true);
            bool shown = sceneCharacter != null && sceneCharacter.ShowSign(e.ExpectedLabel);
            revealSign = shown ? e.ExpectedLabel : null;
            revealReplayAt = shown ? Time.unscaledTime + sceneCharacter.SignLength(e.ExpectedLabel) + 0.7f : -1f;
            characterHint.text = shown ? Loc.T("Here's the correct sign") + ": " + Inline(Loc.T(LetterCatalog.Display(e.ExpectedLabel)))
                                       : Loc.T("Sima's demonstration of this sign is coming soon");
        }

        private void ReplayReveal()
        {
            if (revealSign == null || revealReplayAt < 0f || Time.unscaledTime < revealReplayAt || sceneCharacter == null) return;
            sceneCharacter.ShowSign(revealSign);
            revealReplayAt = Time.unscaledTime + sceneCharacter.SignLength(revealSign) + 0.7f;
        }

        private void OnCameraState(DeviceCameraState state)
        {
            bool running = state == DeviceCameraState.Running;
            if (cameraPlaceholder != null) cameraPlaceholder.SetActive(!running);
            if (!running && landmarkOverlay != null) landmarkOverlay.Clear();
            bool lost = state == DeviceCameraState.PermissionDenied || state == DeviceCameraState.NoCamera || state == DeviceCameraState.Failed;
            if (lost && phase == Phase.Question && quiz?.Current != null && quiz.Current.IsCamera)
                ShowState("Camera stopped", retryMode ? "The camera stopped working. Resume to keep going." : "The camera stopped working. Resume to keep going (no heart is lost).",
                          () => { HideState(); deviceCamera.StartOrOpenSettings(); }, "Resume", "Leave quiz");
        }

        private async Task ShowResultsAsync()
        {
            if (phase == Phase.Results) return;
            phase = Phase.Results;
            advanceAt = -1f;
            if (deviceCamera != null) deviceCamera.StopCamera();
            if (sceneCharacter != null) sceneCharacter.StopSign();
            promptPanel.SetActive(false);
            leavePanel.SetActive(false);
            resultsPanel.SetActive(true);
            resultsPanel.transform.SetAsLastSibling();
            FillResults(quiz.Passed, quiz.Score, quiz.Correct, quiz.Mistakes, 0);
            if (quiz.Passed) SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.LessonComplete);
            pendingSave = true;
            await SaveAsync();
        }

        private void FillResults(bool passed, float score, int correct, int mistakes, int xp)
        {
            int total = quiz.Questions.Count;
            bool early = quiz.OutOfHearts && quiz.Answers.Count < total;
            resultsTitle.text = passed ? "Quiz passed!" : "Not passed this time";
            resultsScore.text = $"{Math.Round((decimal)score, 2):0.##}%";
            resultsScore.color = ThemeManager.Palette.Get(passed ? ThemeRole.Success : ThemeRole.Error);
            string details = Loc.T("Correct answers: {0} of {1}\nMistakes: {2} of {3}", correct, total, mistakes, quiz.Hearts);
            if (early) details += "\n" + Loc.T("You ran out of hearts after {0} questions.", quiz.Answers.Count);
            if (!passed) details += "\n\n" + Loc.T("To pass, get at least {0} of {1} correct (finish with a heart left).",
                                    QuizSession.EffectiveRequiredCorrect(total, quiz.Lesson.PassingScore, quiz.Hearts), total);
            if (resultsStars != null) resultsStars.gameObject.SetActive(passed);
            if (passed)
            {
                int stars = quiz.Stars;
                if (resultsStars != null) resultsStars.Set(stars);
                details = Loc.T("{0} of 3 stars", stars) + "\n" +
                          Loc.T(stars == 3 ? "Perfect: no hearts lost!" : "Play again with fewer mistakes for more stars. Your best result is kept.") +
                          "\n\n" + details;
            }
            if (passed && xp > 0) details += "\n\n<b>" + Loc.T("+{0} XP", xp) + "</b>";
            resultsDetails.text = details;
        }

        private async Task SaveAsync()
        {
            if (saving || !pendingSave || quiz == null) return;
            saving = true;
            retrySaveButton.gameObject.SetActive(false);
            retryQuizButton.interactable = false;
            resultsSave.text = "Saving your result…";
            try
            {
                var learning = LearningService.Create();
                var result = learning == null
                    ? Supabase.SupabaseResult<LessonCompletionResult>.Fail(Supabase.SupabaseErrorKind.NotConfigured, "Accounts aren't connected.")
                    : await learning.Progress.SubmitLessonAsync(content.Lesson.Id, new List<ExerciseAnswer>(quiz.Answers), attemptKey);
                if (this == null) return;
                if (result.Success)
                {
                    pendingSave = false;
                    var v = result.Value;
                    Debug.Log($"[Quiz] Saved: {v.Status}, score {v.Score}, correct {v.CorrectAnswers}/{v.GradedExercises}, " +
                              $"mistakes {v.Mistakes}, XP +{v.XpAwarded}, streak {v.CurrentStreak}.");
                    if (v.Passed != quiz.Passed || Mathf.Abs(v.Score - quiz.Score) > 0.01f)
                        Debug.LogWarning($"[Quiz] Server result differs from the app (server {v.Score}/{v.Passed}, app {quiz.Score}/{quiz.Passed}); showing the server's.");
                    FillResults(v.Passed, v.Score, v.CorrectAnswers, v.Mistakes, v.XpAwarded);
                    resultsSave.text = "Your result is saved.";
                }
                else
                {
                    Debug.LogWarning("[Quiz] Couldn't save the result: " + result.Error);
                    string reason = result.Error.Message ?? "";
                    resultsSave.text = "<color=#FF7A8A>" + Loc.T("Your result wasn't saved: {0}",
                        Loc.T(reason.Contains("lesson_locked") ? "finish the previous level first, then try this one again." :
                              reason.Contains("submitted_too_recently") ? "it was saved a moment ago. Wait a few seconds." :
                              ErrorText(result.Error))) + "</color>";
                    retrySaveButton.gameObject.SetActive(!reason.Contains("lesson_locked"));
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (this != null) { resultsSave.text = "<color=#FF7A8A>" + Loc.T("Your result wasn't saved. Please try again.") + "</color>"; retrySaveButton.gameObject.SetActive(true); }
            }
            finally
            {
                saving = false;
                if (this != null) retryQuizButton.interactable = true;
            }
        }

        private void OnBack()
        {
            if (retryMode)
            {
                if (retrySaving) return;
                Leave();
                return;
            }
            if (statePanel.activeSelf && phase != Phase.Question) { Leave(); return; }
            if (promptPanel.activeSelf) { timer?.KeepTrying(); promptPanel.SetActive(false); return; }
            if (leavePanel.activeSelf) { leavePanel.SetActive(false); return; }
            if (phase == Phase.Question || phase == Phase.Answered)
            {
                leavePanel.SetActive(true);
                leavePanel.transform.SetAsLastSibling();
                return;
            }
            if (phase == Phase.Results && saving) return;
            Leave();
        }

        private void RefreshHud()
        {
            if (retryMode)
            {
                progressLabel.text = "";
                progressFill.anchorMax = new Vector2(quiz != null && quiz.Answers.Count > 0 ? 1f : 0f, 1f);
                return;
            }
            int total = quiz?.Questions.Count ?? 0;
            int shown = quiz == null ? 0 : Mathf.Min(quiz.Index + 1, total);
            progressLabel.text = total > 0 ? $"{shown} / {total}" : "";
            progressFill.anchorMax = new Vector2(total > 0 ? (float)quiz.Answers.Count / total : 0f, 1f);
            int left = quiz == null ? 0 : quiz.HeartsLeft;
            if (matching != null && matching.HadWrongPair && phase == Phase.Question) left -= 1;
            if (hearts != null && quiz != null) hearts.Set(Mathf.Max(0, left), quiz.Hearts);
        }

        private void SetNumberButton(int i, ExerciseOption option, ThemeRole role, bool interactable)
        {
            numberOptions[i] = option;
            numberButtons[i].gameObject.SetActive(option != null);
            if (option == null) return;
            ArabicText.ApplyAuto(numberLabels[i], option.Text);
            numberButtons[i].interactable = interactable;
            SetNumberFace(i, role);
        }

        private void SetNumberFace(int i, ThemeRole role)
        {
            numberFaces[i].color = ThemeManager.Palette.Get(role);
            numberLabels[i].color = ThemeManager.Palette.Get(role == ThemeRole.Pill ? ThemeRole.TextPrimary : ThemeRole.OnAccent);
        }

        private void SetTileState(int i, ThemeRole role) => thumbFrames[i].color = ThemeManager.Palette.Get(role);

        private void SetFeedback(string text, ThemeRole role)
        {
            feedbackLabel.text = text;
            feedbackLabel.color = ThemeManager.Palette.Get(role);
        }

        private void ShowState(string title, string message, Action retry, string retryLabel = "Try again", string backLabel = "Back", bool loading = false)
        {
            stateRetry = retry;
            statePanel.SetActive(true);
            statePanel.transform.SetAsLastSibling();
            stateTitle.text = title;
            stateMessage.text = message ?? "";
            stateSpinner.gameObject.SetActive(loading);
            statePrimaryButton.gameObject.SetActive(!loading && retry != null);
            statePrimaryLabel.text = retryLabel;
            stateBackButton.gameObject.SetActive(!loading);
            var back = stateBackButton.GetComponentInChildren<TMP_Text>();
            if (back != null) back.text = backLabel;
        }

        private void HideState() => statePanel.SetActive(false);

        private string SignNoun =>
            content != null && content.Exercises.Exists(e => e.RecognitionModelKey == RecognitionModelKeys.Alphabet ||
                                                             (e.Sign != null && LetterCatalog.IsLetter(e.Sign.Label)))
                ? "letter"
                : content != null && content.Exercises.Exists(e => e.RecognitionModelKey == RecognitionModelKeys.Health ||
                                                                   (e.Sign != null && HealthCatalog.IsHealthSign(e.Sign.Label)))
                    ? "word" : "number";

        private static string Inline(string text) => InlineArabic.Fix(text, ArabicShaper.Shape);

        private static void SetLabel(TMP_Text label, string text)
        {
            label.isRightToLeftText = false;
            label.text = Inline(text);
        }

        private static string ErrorText(Supabase.SupabaseError error) =>
            error != null && error.Kind == Supabase.SupabaseErrorKind.Network
                ? "Can't reach the server. Check your connection and try again."
                : "Something went wrong. Please try again.";

        private static List<ExerciseOption> Shuffled(List<ExerciseOption> source)
        {
            var list = new List<ExerciseOption>(source);
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }

#if UNITY_EDITOR

        public void SetUpScene(SignCharacterController stage, CharacterOrbitCamera orbit, RenderTexture view, Sprite fullHeart, Sprite brokenHeart, Sprite star = null)
        {
            sceneCharacter = stage;
            characterOrbit = orbit;
            style = AppUiStyle.Load();
            if (layoutRoot != null) DestroyImmediate(layoutRoot.gameObject);
            layoutRoot = NewRect("QuizLayout", transform);
            Stretch(layoutRoot);

            var background = NewImage("Background", layoutRoot, null, ThemeRole.Background);
            Stretch(background.rectTransform);
            var safe = NewRect("SafeArea", layoutRoot);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            var column = NewRect("Column", safe);
            Stretch(column);
            var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(44, 44, 20, 36);
            layout.spacing = 20;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var bar = NewRect("TopBar", column);
            Element(bar.gameObject, 110f);
            var back = NewImage("BackButton", bar, style.circle, ThemeRole.Pill);
            back.raycastTarget = true;
            Place(back.rectTransform, new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(100f, 100f));
            var chevron = NewImage("Icon", back.rectTransform, style.chevronLeft, ThemeRole.TextPrimary);
            Place(chevron.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-3f, 0f), new Vector2(48f, 48f));
            backButton = back.gameObject.AddComponent<Button>();
            backButton.targetGraphic = back;
            var title = NewText("Title", bar, style.headingFont, 42f, ThemeRole.TextPrimary);
            title.text = "Numbers Quiz";
            title.fontStyle = FontStyles.Bold;
            title.alignment = TextAlignmentOptions.Center;
            Stretch(title.rectTransform, 130f, 0f);
            var heartsRow = NewRect("Hearts", bar);
            heartsRow.anchorMin = heartsRow.anchorMax = new Vector2(1f, 0.5f);
            heartsRow.pivot = new Vector2(1f, 0.5f);
            heartsRow.sizeDelta = new Vector2(180f, 56f);
            var heartsLayout = heartsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            heartsLayout.spacing = 6;
            heartsLayout.childAlignment = TextAnchor.MiddleRight;
            heartsLayout.childControlWidth = heartsLayout.childControlHeight = false;
            var heartImages = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                heartImages[i] = NewImage("Heart" + (i + 1), heartsRow, fullHeart, ThemeRole.None);
                heartImages[i].color = new Color32(0xFF, 0x6B, 0x8A, 0xFF);
                heartImages[i].preserveAspect = true;
                heartImages[i].rectTransform.sizeDelta = new Vector2(52f, 52f);
            }
            hearts = heartsRow.gameObject.AddComponent<HeartsView>();
            var heartsData = new UnityEditor.SerializedObject(hearts);
            var array = heartsData.FindProperty("hearts");
            array.arraySize = 3;
            for (int i = 0; i < 3; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = heartImages[i];
            heartsData.FindProperty("fullHeart").objectReferenceValue = fullHeart;
            heartsData.FindProperty("brokenHeart").objectReferenceValue = brokenHeart;
            heartsData.ApplyModifiedPropertiesWithoutUndo();

            var progressRow = NewRect("ProgressRow", column);
            Element(progressRow.gameObject, 44f);
            var track = NewImage("Track", progressRow, style.roundedRect, ThemeRole.Track);
            track.type = Image.Type.Sliced;
            track.pixelsPerUnitMultiplier = 6f;
            track.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            track.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            track.rectTransform.offsetMin = new Vector2(0f, -10f);
            track.rectTransform.offsetMax = new Vector2(-130f, 10f);
            var fill = NewImage("Fill", track.rectTransform, style.roundedRect, ThemeRole.Completed);
            fill.type = Image.Type.Sliced;
            fill.pixelsPerUnitMultiplier = 6f;
            progressFill = fill.rectTransform;
            progressFill.anchorMin = Vector2.zero;
            progressFill.anchorMax = new Vector2(0.15f, 1f);
            progressFill.offsetMin = progressFill.offsetMax = Vector2.zero;
            progressLabel = NewText("Count", progressRow, style.headingFont, 32f, ThemeRole.Accent);
            progressLabel.fontStyle = FontStyles.Bold;
            progressLabel.alignment = TextAlignmentOptions.MidlineRight;
            progressLabel.rectTransform.anchorMin = new Vector2(1f, 0f);
            progressLabel.rectTransform.anchorMax = new Vector2(1f, 1f);
            progressLabel.rectTransform.pivot = new Vector2(1f, 0.5f);
            progressLabel.rectTransform.sizeDelta = new Vector2(120f, 0f);
            progressLabel.text = "3 / 15";

            promptLabel = NewText("Prompt", column, style.headingFont, 44f, ThemeRole.TextPrimary);
            promptLabel.fontStyle = FontStyles.Bold;
            promptLabel.alignment = TextAlignmentOptions.Center;
            promptLabel.enableAutoSizing = true;
            promptLabel.fontSizeMin = 30f;
            promptLabel.fontSizeMax = 44f;
            promptLabel.text = "Which sign means 4?";
            Element(promptLabel.gameObject, 100f);

            var stageArea = NewRect("Stage", column);
            Element(stageArea.gameObject, 520f, flexible: 1f);
            var charCard = Card("CharacterCard", stageArea);
            Stretch(charCard.rectTransform);
            characterCard = charCard.gameObject;
            var glow = NewImage("Glow", charCard.rectTransform, style.softGlow, ThemeRole.None);
            Stretch(glow.rectTransform, -40f, -40f);
            glow.color = new Color(0.706f, 0.549f, 1f, 0.3f);
            characterImage = NewRaw("Character", charCard.rectTransform);
            Stretch(characterImage.rectTransform, 0f, 50f);
            characterImage.texture = view;
            characterImage.raycastTarget = true;
            var fitter = characterImage.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 1f;
            characterImage.gameObject.AddComponent<CharacterViewInput>().SetOrbit(orbit);
            characterHint = NewText("Hint", charCard.rectTransform, style.bodyFont, 26f, ThemeRole.TextSecondary);
            characterHint.alignment = TextAlignmentOptions.Center;
            characterHint.rectTransform.anchorMin = new Vector2(0f, 0f);
            characterHint.rectTransform.anchorMax = new Vector2(1f, 0f);
            characterHint.rectTransform.pivot = new Vector2(0.5f, 0f);
            characterHint.rectTransform.sizeDelta = new Vector2(-40f, 50f);
            characterHint.rectTransform.anchoredPosition = new Vector2(0f, 12f);
            characterHint.text = "Tap a sign to see it larger";

            var camCard = Card("CameraCard", stageArea);
            Stretch(camCard.rectTransform);
            cameraCard = camCard.gameObject;
            var viewport = NewRect("Viewport", camCard.rectTransform);
            Stretch(viewport, 10f, 10f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var placeholder = NewImage("CameraPlaceholder", viewport, style.roundedRect, ThemeRole.Track);
            placeholder.type = Image.Type.Sliced;
            Stretch(placeholder.rectTransform);
            cameraPlaceholder = placeholder.gameObject;
            var preview = NewRaw("Preview", viewport);
            preview.enabled = false;
            deviceCamera = camCard.gameObject.AddComponent<DeviceCameraController>();
            deviceCamera.Configure(preview, viewport);
            var badge = NewImage("TargetBadge", camCard.rectTransform, style.circle, ThemeRole.Completed);
            Place(badge.rectTransform, new Vector2(0f, 1f), new Vector2(96f, -96f), new Vector2(140f, 140f));
            targetNumberLabel = NewText("Number", badge.rectTransform, style.headingFont, 84f, ThemeRole.OnAccent);
            targetNumberLabel.fontStyle = FontStyles.Bold;
            targetNumberLabel.alignment = TextAlignmentOptions.Center;
            Stretch(targetNumberLabel.rectTransform);
            targetNumberLabel.text = "7";
            cameraCard.SetActive(false);

            var numbers = NewRect("NumberRow", column);
            Element(numbers.gameObject, 120f);
            numberRow = numbers.gameObject;
            var numbersLayout = numbers.gameObject.AddComponent<HorizontalLayoutGroup>();
            numbersLayout.spacing = 16;
            numbersLayout.childControlWidth = numbersLayout.childControlHeight = true;
            numbersLayout.childForceExpandWidth = numbersLayout.childForceExpandHeight = true;
            for (int i = 0; i < 4; i++)
            {
                var face = NewImage("Number" + (i + 1), numbers, style.roundedRect, ThemeRole.None);
                face.type = Image.Type.Sliced;
                face.raycastTarget = true;
                face.color = new Color32(0x3A, 0x2C, 0x4D, 0xFF);
                numberFaces[i] = face;
                numberLabels[i] = NewText("Label", face.rectTransform, style.headingFont, 52f, ThemeRole.None);
                numberLabels[i].fontStyle = FontStyles.Bold;
                numberLabels[i].alignment = TextAlignmentOptions.Center;
                numberLabels[i].color = Color.white;
                numberLabels[i].text = (i * 3).ToString();
                Stretch(numberLabels[i].rectTransform);
                numberButtons[i] = face.gameObject.AddComponent<Button>();
                numberButtons[i].targetGraphic = face;
            }

            var tiles = NewRect("SignTiles", column);
            Element(tiles.gameObject, 250f);
            thumbRow = tiles.gameObject;
            var tilesLayout = tiles.gameObject.AddComponent<HorizontalLayoutGroup>();
            tilesLayout.spacing = 16;
            tilesLayout.childControlWidth = tilesLayout.childControlHeight = true;
            tilesLayout.childForceExpandWidth = tilesLayout.childForceExpandHeight = true;
            for (int i = 0; i < 4; i++)
            {
                var frame = NewImage("Sign" + Letters[i], tiles, style.roundedRect, ThemeRole.None);
                frame.type = Image.Type.Sliced;
                frame.raycastTarget = true;
                frame.color = new Color32(0x4B, 0x3A, 0x5E, 0xFF);
                thumbFrames[i] = frame;
                var inner = NewImage("Inner", frame.rectTransform, style.roundedRect, ThemeRole.Surface);
                inner.type = Image.Type.Sliced;
                Stretch(inner.rectTransform, 6f, 6f);
                thumbImages[i] = NewRaw("Thumbnail", frame.rectTransform);
                Stretch(thumbImages[i].rectTransform, 10f, 10f);
                thumbImages[i].rectTransform.offsetMax = new Vector2(-10f, -10f);
                thumbImages[i].rectTransform.offsetMin = new Vector2(10f, 54f);
                var thumbFit = thumbImages[i].gameObject.AddComponent<AspectRatioFitter>();
                thumbFit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                thumbFit.aspectRatio = 1f;
                thumbLetters[i] = NewText("Letter", frame.rectTransform, style.headingFont, 38f, ThemeRole.TextPrimary);
                thumbLetters[i].fontStyle = FontStyles.Bold;
                thumbLetters[i].alignment = TextAlignmentOptions.Center;
                thumbLetters[i].rectTransform.anchorMin = new Vector2(0f, 0f);
                thumbLetters[i].rectTransform.anchorMax = new Vector2(1f, 0f);
                thumbLetters[i].rectTransform.pivot = new Vector2(0.5f, 0f);
                thumbLetters[i].rectTransform.sizeDelta = new Vector2(0f, 50f);
                thumbLetters[i].rectTransform.anchoredPosition = new Vector2(0f, 4f);
                thumbLetters[i].text = Letters[i];
                thumbButtons[i] = frame.gameObject.AddComponent<Button>();
                thumbButtons[i].targetGraphic = frame;
            }

            feedbackPill = NewImage("Feedback", column, style.roundedRect, ThemeRole.Pill);
            feedbackPill.type = Image.Type.Sliced;
            feedbackPill.pixelsPerUnitMultiplier = 1.4f;
            Element(feedbackPill.gameObject, 96f);
            feedbackLabel = NewText("Label", feedbackPill.rectTransform, style.bodyFont, 30f, ThemeRole.None);
            Stretch(feedbackLabel.rectTransform, 24f, 4f);
            feedbackLabel.alignment = TextAlignmentOptions.Center;
            feedbackLabel.enableAutoSizing = true;
            feedbackLabel.fontSizeMin = 20f;
            feedbackLabel.fontSizeMax = 30f;
            feedbackLabel.color = new Color32(0xBF, 0xB2, 0xD1, 0xFF);
            feedbackLabel.text = "Pick the sign, then tap Check.";

            var actions = NewRect("Actions", column);
            Element(actions.gameObject, 130f);
            var actionsLayout = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
            actionsLayout.spacing = 20;
            actionsLayout.childControlWidth = actionsLayout.childControlHeight = true;
            actionsLayout.childForceExpandWidth = actionsLayout.childForceExpandHeight = true;
            skipButton = NewButton(actions, "Skip (−1 heart)", out skipLabel, primary: false);
            primaryButton = NewButton(actions, "Check", out primaryLabel, primary: true);

            introPanel = Panel("IntroPanel", out introTitle, out introMessage, "Numbers Quiz (0–10)",
                "15 questions · 3 hearts\nPass: at least 13 of 15 correct (86.67%).\nYou'll sign some numbers with your camera.");
            startButton = PanelButton(introPanel, "Start quiz", 0, primary: true, out startLabel);
            introBackButton = PanelButton(introPanel, "Back", 1, primary: false, out _);

            promptPanel = Panel("CameraPromptPanel", out _, out _, "Having trouble?",
                "Keep trying as long as you like, or skip this question.\nSkipping costs one heart.");
            keepTryingButton = PanelButton(promptPanel, "Keep trying", 0, primary: true, out _);
            promptSkipButton = PanelButton(promptPanel, "Skip (−1 heart)", 1, primary: false, out _);

            leavePanel = Panel("LeavePanel", out _, out _, "Leave the quiz?", "This attempt won't be saved.");
            stayButton = PanelButton(leavePanel, "Keep going", 0, primary: true, out _);
            leaveButton = PanelButton(leavePanel, "Leave quiz", 1, primary: false, out _);

            resultsPanel = Panel("ResultsPanel", out resultsTitle, out resultsDetails, "Quiz passed!",
                "Correct answers: 14 of 15\nMistakes: 1 of 3\n\n+10 XP");
            resultsScore = NewText("Score", (RectTransform)resultsPanel.transform.Find("Box"), style.headingFont, 120f, ThemeRole.None);
            resultsScore.fontStyle = FontStyles.Bold;
            resultsScore.alignment = TextAlignmentOptions.Center;
            Band(resultsScore.rectTransform, 0.66f, 0.84f);
            resultsScore.color = new Color32(0x7E, 0xE2, 0xA8, 0xFF);
            resultsScore.text = "95%";
            Band(resultsDetails.rectTransform, 0.36f, 0.585f);
            resultsStars = AddResultStars((RectTransform)resultsPanel.transform.Find("Box"), star);
            resultsSave = NewText("SaveStatus", (RectTransform)resultsPanel.transform.Find("Box"), style.bodyFont, 28f, ThemeRole.TextSecondary);
            resultsSave.alignment = TextAlignmentOptions.Center;
            Band(resultsSave.rectTransform, 0.28f, 0.36f);
            resultsSave.text = "Your result is saved.";
            retryQuizButton = PanelButton(resultsPanel, "Try again", 0, primary: true, out _);
            resultsBackButton = PanelButton(resultsPanel, "Back to roadmap", 1, primary: false, out _);
            retrySaveButton = PanelButton(resultsPanel, "Retry saving", 2, primary: false, out _);

            statePanel = Panel("StatePanel", out stateTitle, out stateMessage, "Loading quiz…", "");
            stateSpinner = NewImage("Spinner", (RectTransform)statePanel.transform.Find("Box"), style.spinnerArc, ThemeRole.Completed).rectTransform;
            Place(stateSpinner, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(110f, 110f));
            statePrimaryButton = PanelButton(statePanel, "Try again", 0, primary: true, out statePrimaryLabel);
            stateBackButton = PanelButton(statePanel, "Back", 1, primary: false, out _);

            ThemeApplier.Apply(layoutRoot.gameObject, ThemeManager.Dark);
            foreach (var panel in new[] { introPanel, promptPanel, leavePanel, resultsPanel, statePanel }) panel.SetActive(false);
        }

        public static StarRatingView AddResultStars(RectTransform box, Sprite star)
        {
            var row = new GameObject("Stars", typeof(RectTransform)) { layer = box.gameObject.layer };
            var rect = (RectTransform)row.transform;
            rect.SetParent(box, false);
            rect.anchorMin = new Vector2(0f, 0.59f);
            rect.anchorMax = new Vector2(1f, 0.665f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 28f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            var images = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("Star" + (i + 1), typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)) { layer = row.layer };
                go.transform.SetParent(rect, false);
                images[i] = go.GetComponent<Image>();
                images[i].sprite = star;
                images[i].preserveAspect = true;
                images[i].raycastTarget = false;
                images[i].rectTransform.sizeDelta = new Vector2(104f, 104f);
            }
            var view = row.AddComponent<StarRatingView>();
            var data = new UnityEditor.SerializedObject(view);
            var array = data.FindProperty("stars");
            array.arraySize = 3;
            for (int i = 0; i < 3; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = images[i];
            data.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        private GameObject Panel(string name, out TMP_Text title, out TMP_Text message, string titleText, string messageText)
        {
            var panel = NewImage(name, layoutRoot, null, ThemeRole.Background);
            panel.raycastTarget = true;
            Stretch(panel.rectTransform);
            var box = NewRect("Box", panel.rectTransform);
            box.anchorMin = new Vector2(0.08f, 0.12f);
            box.anchorMax = new Vector2(0.92f, 0.85f);
            box.offsetMin = box.offsetMax = Vector2.zero;
            title = NewText("Title", box, style.headingFont, 56f, ThemeRole.TextPrimary);
            title.fontStyle = FontStyles.Bold;
            title.alignment = TextAlignmentOptions.Center;
            title.text = titleText;
            Band(title.rectTransform, 0.84f, 0.98f);
            message = NewText("Message", box, style.bodyFont, 34f, ThemeRole.TextSecondary);
            message.alignment = TextAlignmentOptions.Top;
            message.text = messageText;
            Band(message.rectTransform, 0.42f, 0.8f);
            return panel.gameObject;
        }

        private Button PanelButton(GameObject panel, string label, int slot, bool primary, out TMP_Text text)
        {
            var box = (RectTransform)panel.transform.Find("Box");
            var button = NewButton(box, label, out text, primary);
            var rect = (RectTransform)button.transform;
            float top = 0.26f - slot * 0.1f;
            Band(rect, top - 0.085f, top);
            return button;
        }

        private Image Card(string name, RectTransform parent)
        {
            var card = NewImage(name, parent, style.roundedRect, ThemeRole.Surface);
            card.type = Image.Type.Sliced;
            card.pixelsPerUnitMultiplier = 1.2f;
            return card;
        }

        private Button NewButton(RectTransform parent, string label, out TMP_Text text, bool primary)
        {
            var root = NewRect(label.Replace(" ", "") + "Button", parent);
            if (primary)
            {
                var shadow = NewImage("Shadow", root, style.roundedRect, ThemeRole.CompletedShadow);
                shadow.type = Image.Type.Sliced;
                Stretch(shadow.rectTransform);
                shadow.rectTransform.offsetMin = new Vector2(0f, -10f);
                shadow.rectTransform.offsetMax = new Vector2(0f, -10f);
            }
            var face = NewImage("Face", root, style.roundedRect, primary ? ThemeRole.Completed : ThemeRole.Pill);
            face.type = Image.Type.Sliced;
            face.raycastTarget = true;
            Stretch(face.rectTransform);
            text = NewText("Label", face.rectTransform, style.headingFont, 40f, primary ? ThemeRole.OnAccent : ThemeRole.Accent);
            text.text = label;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = true;
            text.fontSizeMin = 22f;
            text.fontSizeMax = 40f;
            Stretch(text.rectTransform, 16f, 0f);
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            var colors = button.colors;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            button.colors = colors;
            return button;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static Image NewImage(string name, Transform parent, Sprite sprite, ThemeRole role)
        {
            var image = NewRect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            if (role == ThemeRole.None) ThemedGraphic.Exclude(image.gameObject);
            else SetRole(image, role);
            return image;
        }

        private static RawImage NewRaw(string name, Transform parent)
        {
            var raw = NewRect(name, parent).gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            ThemedGraphic.Exclude(raw.gameObject);
            return raw;
        }

        private static TMP_Text NewText(string name, Transform parent, TMP_FontAsset font, float size, ThemeRole role)
        {
            var text = NewRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            if (role == ThemeRole.None) ThemedGraphic.Exclude(text.gameObject);
            else SetRole(text, role);
            return text;
        }

        private static void SetRole(Graphic graphic, ThemeRole role)
        {
            var themed = graphic.GetComponent<ThemedGraphic>();
            if (themed == null) themed = graphic.gameObject.AddComponent<ThemedGraphic>();
            themed.Configure(role, false);
        }

        private static void Element(GameObject go, float minHeight, float flexible = 0f)
        {
            var element = go.AddComponent<LayoutElement>();
            element.minHeight = minHeight;
            element.preferredHeight = minHeight;
            element.flexibleHeight = flexible;
        }

        private static void Stretch(RectTransform rect, float x = 0f, float y = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(x, y);
            rect.offsetMax = new Vector2(-x, -y);
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Band(RectTransform rect, float yMin, float yMax)
        {
            rect.anchorMin = new Vector2(0f, yMin);
            rect.anchorMax = new Vector2(1f, yMax);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
#endif
    }
}
