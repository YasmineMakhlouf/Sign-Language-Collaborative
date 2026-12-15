using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Games;
using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Learning.Quiz;
using SawtakBeidak.Learning.Recognition;
using SawtakBeidak.Theming;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.Learning.Lessons
{
    public class LessonScreen : MonoBehaviour
    {
        public const string GuidedSignType = "guided_sign";

        [Header("Character")]
        [SerializeField] private GameObject characterPrefab;
        [SerializeField] private SignAnimationLibrary signLibrary;
        [SerializeField] private CharacterMaterialMap materialFallbacks;
#pragma warning disable 0414 // Read by the Editor builders through SerializedObject.
        [SerializeField, Tooltip("Index of the 3D renderer in the URP asset (set by the Build Lesson Scene menu).")]
        private int characterRendererIndex = -1;
#pragma warning restore 0414

        [Header("Recognition")]
#pragma warning disable 0414 // Only read in the Editor and Development builds.
        [SerializeField, Tooltip("Development only (Editor and Development builds; ignored in release builds): model used " +
                                 "when an exercise has no recognition_model_key in the database yet. Empty = number " +
                                 "exercises use numbers_v2_handcount automatically.")]
        private string developmentModelKey = "";
#pragma warning restore 0414
        [SerializeField, Tooltip("Development only: also needs Idak Sawtak > Developer > Show Recognition Diagnostics (off by default).")]
        private bool showDiagnostics = true;

        private readonly List<Exercise> exercises = new List<Exercise>();
        private LessonContent lesson;
        private int index;
        private int expected = -1;
        private string expectedSign;
        private bool recognizing;
        private SignRecognitionSession session;
        private LandmarkOverlay landmarkOverlay;
        private string targetModelKey;
        private string targetLabel;
        private readonly Dictionary<string, ExerciseAnswer> recognizedSigns = new Dictionary<string, ExerciseAnswer>();
        private CameraQuestionTimer signTimer;
        private bool signRequired;
        private string practiceUserId;
        private float lastStepTime = -1f;
        private bool saving;
        private string recognitionOffReason;

        [Header("Scene objects (Idak Sawtak > Build Editable Screens)")]
        [SerializeField, Tooltip("Sima's stage saved in this scene. Empty = created at runtime (old behavior).")]
        private SignCharacterController sceneCharacter;

        private SignCharacterController character;

        [SerializeField] private RectTransform layoutRoot;
        [SerializeField] private DeviceCameraController deviceCamera;
        [SerializeField] private RectTransform safeArea;
        [SerializeField] private Button backButton;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text progressLabel;
        [SerializeField] private RectTransform progressFill;
        [SerializeField] private RawImage characterImage;
        [SerializeField] private TMP_Text numberLabel;
        [SerializeField] private TMP_Text characterCaption;
        [SerializeField, Tooltip("Shown in place of the live camera (Edit Mode, and whenever the camera is off).")]
        private GameObject cameraPlaceholder;
        [SerializeField] private GameObject cameraOverlay;
        [SerializeField] private TMP_Text cameraStatus;
        [SerializeField] private Button cameraButton;
        [SerializeField] private TMP_Text cameraButtonLabel;
        [SerializeField] private Button stopCameraButton;
        [SerializeField] private TMP_Text instructionsLabel;
        [SerializeField] private TMP_Text feedbackLabel;
        [SerializeField] private Image feedbackPill;
        [SerializeField] private Button continueButton;
        [SerializeField] private TMP_Text continueLabel;
        [SerializeField] private GameObject statePanel;
        [SerializeField] private TMP_Text stateTitle;
        [SerializeField] private TMP_Text stateMessage;
        [SerializeField] private Button statePrimary;
        [SerializeField] private TMP_Text statePrimaryLabel;
        [SerializeField] private Button stateSecondary;
        [SerializeField] private TMP_Text stateSecondaryLabel;
        [SerializeField] private RectTransform spinner;

        [Header("Character viewer (rotate / zoom Sima)")]
        [SerializeField, Tooltip("Orbit camera on CharacterCamera. Only the camera moves, never Sima.")]
        private CharacterOrbitCamera characterOrbit;
        [SerializeField] private Button expandButton;
        [SerializeField] private GameObject viewerPanel;
        [SerializeField] private Button viewerCloseButton;
        [SerializeField] private Button viewerResetButton;

        [Header("Replay (Idak Sawtak > Letters > Apply Letters Patches adds it)")]
        [SerializeField, Tooltip("Plays Sima's demonstration of the current sign again.")]
        private Button replayButton;

        private AppUiStyle style;

        private void Start()
        {
            style = AppUiStyle.Load();
            var missing = MissingLayoutReferences();
            if (missing.Count > 0)
            {
                Debug.LogError("[Lesson] The lesson layout saved in Lesson.unity is missing: " + string.Join(", ", missing) +
                               ". Run Idak Sawtak > Build Editable Screens (or fix the references on LessonScreen).");
                enabled = false;
                return;
            }
            WireUi();

            character = sceneCharacter;
            if (character != null && character.Build()) characterImage.texture = character.Texture;
            else Debug.LogWarning("[Lesson] Character not shown: " + (character != null ? character.Problem
                : "Sima's stage isn't in Lesson.unity. Run Idak Sawtak > Build Editable Screens."));

            ThemeManager.ApplyTo(gameObject);
            _ = LoadAsync();
        }

        private List<string> MissingLayoutReferences()
        {
            var missing = new List<string>();
            void Check(UnityEngine.Object value, string name) { if (value == null) missing.Add(name); }
            Check(layoutRoot, nameof(layoutRoot));
            Check(deviceCamera, nameof(deviceCamera));
            Check(safeArea, nameof(safeArea));
            Check(backButton, nameof(backButton));
            Check(titleLabel, nameof(titleLabel));
            Check(progressLabel, nameof(progressLabel));
            Check(progressFill, nameof(progressFill));
            Check(characterImage, nameof(characterImage));
            Check(numberLabel, nameof(numberLabel));
            Check(characterCaption, nameof(characterCaption));
            Check(cameraOverlay, nameof(cameraOverlay));
            Check(cameraStatus, nameof(cameraStatus));
            Check(cameraButton, nameof(cameraButton));
            Check(cameraButtonLabel, nameof(cameraButtonLabel));
            Check(stopCameraButton, nameof(stopCameraButton));
            Check(instructionsLabel, nameof(instructionsLabel));
            Check(feedbackLabel, nameof(feedbackLabel));
            Check(feedbackPill, nameof(feedbackPill));
            Check(continueButton, nameof(continueButton));
            Check(continueLabel, nameof(continueLabel));
            Check(statePanel, nameof(statePanel));
            Check(stateTitle, nameof(stateTitle));
            Check(stateMessage, nameof(stateMessage));
            Check(statePrimary, nameof(statePrimary));
            Check(statePrimaryLabel, nameof(statePrimaryLabel));
            Check(stateSecondary, nameof(stateSecondary));
            Check(stateSecondaryLabel, nameof(stateSecondaryLabel));
            Check(spinner, nameof(spinner));
            return missing;
        }

        private void WireUi()
        {
            backButton.onClick.AddListener(Leave);
            continueButton.onClick.AddListener(OnContinue);
            cameraButton.onClick.AddListener(OnCameraButton);
            stopCameraButton.onClick.AddListener(() => deviceCamera.StopCamera());
            deviceCamera.StateChanged += OnCameraState;

            titleLabel.text = LessonNavigation.SelectedLessonTitle ?? "Lesson";
            progressLabel.text = "";
            numberLabel.text = "";
            characterCaption.text = "";
            instructionsLabel.text = "";
            progressFill.anchorMax = new Vector2(0f, 1f);
            OnCameraState(DeviceCameraState.Off);

            if (expandButton != null) expandButton.onClick.AddListener(OpenViewer);
            if (viewerCloseButton != null) viewerCloseButton.onClick.AddListener(CloseViewer);
            if (viewerResetButton != null) viewerResetButton.onClick.AddListener(() => characterOrbit?.ResetView());
            if (viewerPanel != null) viewerPanel.SetActive(false);
            if (replayButton != null)
            {
                replayButton.onClick.AddListener(ReplaySign);
                replayButton.gameObject.SetActive(false);
            }
        }

        private void ReplaySign()
        {
            if (character != null && expectedSign != null) character.ShowSign(expectedSign);
        }

        private static void SetText(TMP_Text label, string text)
        {
            if (label == null) return;
            bool hasLatin = false;
            foreach (char c in text ?? "") if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) { hasLatin = true; break; }
            if (!hasLatin) { ArabicText.ApplyAuto(label, text); return; }
            label.isRightToLeftText = false;
            label.text = InlineArabic.Fix(text, ArabicShaper.Shape);
        }

        private static string Inline(string text) => InlineArabic.Fix(text, ArabicShaper.Shape);

#if UNITY_EDITOR
        public bool HasReplayButton => replayButton != null;

        public bool AddReplayButtonInEditor()
        {
            if (replayButton != null || characterImage == null) return false;
            style = AppUiStyle.Load();
            var card = (RectTransform)characterImage.transform.parent;
            replayButton = NewButton(card, "Replay", out var label, primary: false);
            label.fontSizeMax = 30f;
            var rect = (RectTransform)replayButton.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-22f, expandButton != null ? -132f : -22f);
            rect.sizeDelta = new Vector2(170f, 76f);
            ThemeApplier.Apply(replayButton.gameObject, ThemeManager.Palette);
            return true;
        }
#endif

#if UNITY_EDITOR
        public void BuildLayoutInEditor()
        {
            style = AppUiStyle.Load();
            if (layoutRoot != null) DestroyImmediate(layoutRoot.gameObject);
            BuildUi(forEditor: true);
            ThemeApplier.Apply(layoutRoot.gameObject, ThemeManager.Palette);
        }

        public bool HasCharacterViewer => viewerPanel != null && expandButton != null;

        public bool AddCharacterViewerInEditor(Camera characterCamera, RenderTexture view)
        {
            if (HasCharacterViewer || layoutRoot == null || characterImage == null || characterCamera == null) return false;
            style = AppUiStyle.Load();

            characterOrbit = characterCamera.GetComponent<CharacterOrbitCamera>();
            if (characterOrbit == null) characterOrbit = characterCamera.gameObject.AddComponent<CharacterOrbitCamera>();

            characterImage.raycastTarget = true;
            var cardInput = characterImage.GetComponent<CharacterViewInput>();
            if (cardInput == null) cardInput = characterImage.gameObject.AddComponent<CharacterViewInput>();
            cardInput.SetOrbit(characterOrbit);
            var card = (RectTransform)characterImage.transform.parent;
            expandButton = NewIconButton("ExpandButton", card, ExpandIcon);
            var expandRect = (RectTransform)expandButton.transform;
            expandRect.anchorMin = expandRect.anchorMax = new Vector2(1f, 1f);
            expandRect.pivot = new Vector2(1f, 1f);
            expandRect.anchoredPosition = new Vector2(-22f, -22f);
            expandRect.sizeDelta = new Vector2(96f, 96f);

            var panel = NewImage("CharacterViewer", layoutRoot, null, ThemeRole.Background);
            panel.raycastTarget = true;
            Stretch(panel.rectTransform);
            viewerPanel = panel.gameObject;
            if (statePanel != null) panel.transform.SetSiblingIndex(statePanel.transform.GetSiblingIndex());

            var safe = NewRect("SafeArea", panel.rectTransform);
            Stretch(safe);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            var column = NewRect("Column", safe);
            Stretch(column);
            var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(44, 44, 20, 40);
            layout.spacing = 24;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var bar = NewRect("TopBar", column);
            Element(bar.gameObject, 110f);
            var title = NewText("Title", bar, style.headingFont, 44f, ThemeRole.TextPrimary);
            title.text = "Look closer";
            title.fontStyle = FontStyles.Bold;
            title.alignment = TextAlignmentOptions.Center;
            Stretch(title.rectTransform, 130f, 0f);
            viewerCloseButton = NewIconButton("CloseButton", bar, CloseIcon);
            var closeRect = (RectTransform)viewerCloseButton.transform;
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(1f, 0.5f);
            closeRect.pivot = new Vector2(1f, 0.5f);
            closeRect.anchoredPosition = Vector2.zero;
            closeRect.sizeDelta = new Vector2(100f, 100f);

            var frame = Card("ViewerCard", column);
            Element(frame.gameObject, 600f, flexible: 1f);
            var glow = NewImage("Glow", frame.rectTransform, style.softGlow, ThemeRole.None);
            Stretch(glow.rectTransform, -40f, -40f);
            glow.color = new Color(0.706f, 0.549f, 1f, 0.3f);
            var large = NewRaw("CharacterLarge", frame.rectTransform);
            Stretch(large.rectTransform, 12f, 12f);
            large.texture = view;
            large.raycastTarget = true;
            var fitter = large.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = 1f;
            large.gameObject.AddComponent<CharacterViewInput>().SetOrbit(characterOrbit);

            var hint = NewText("Hint", column, style.bodyFont, 28f, ThemeRole.TextSecondary);
            hint.text = "Drag to turn · Pinch or scroll to zoom · Two fingers or right-drag to move";
            hint.alignment = TextAlignmentOptions.Center;
            hint.enableAutoSizing = true;
            hint.fontSizeMin = 20f;
            hint.fontSizeMax = 28f;
            Element(hint.gameObject, 70f);

            viewerResetButton = NewButton(column, "Reset view", out _, primary: false);
            Element(viewerResetButton.gameObject, 120f);

            ThemeApplier.Apply(panel.gameObject, ThemeManager.Palette);
            ThemeApplier.Apply(expandButton.gameObject, ThemeManager.Palette);
            viewerPanel.SetActive(false);
            return true;
        }

        private const int ExpandIcon = 0, CloseIcon = 1;

        private Button NewIconButton(string name, RectTransform parent, int icon)
        {
            var face = NewImage(name, parent, style.circle, ThemeRole.Pill);
            face.raycastTarget = true;
            var root = face.rectTransform;
            if (icon == CloseIcon)
            {
                foreach (float angle in new[] { 45f, -45f })
                {
                    var bar = NewImage("Bar", root, null, ThemeRole.TextPrimary).rectTransform;
                    bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0.5f);
                    bar.sizeDelta = new Vector2(44f, 7f);
                    bar.localRotation = Quaternion.Euler(0f, 0f, angle);
                }
            }
            else
            {
                foreach (var corner in new[] { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(-1f, -1f), new Vector2(1f, -1f) })
                {
                    var c = corner * 15f;
                    var h = NewImage("CornerH", root, null, ThemeRole.TextPrimary).rectTransform;
                    h.anchorMin = h.anchorMax = new Vector2(0.5f, 0.5f);
                    h.sizeDelta = new Vector2(16f, 5f);
                    h.anchoredPosition = c + new Vector2(-corner.x * 5.5f, 0f);
                    var v = NewImage("CornerV", root, null, ThemeRole.TextPrimary).rectTransform;
                    v.anchorMin = v.anchorMax = new Vector2(0.5f, 0.5f);
                    v.sizeDelta = new Vector2(5f, 16f);
                    v.anchoredPosition = c + new Vector2(0f, -corner.y * 5.5f);
                }
            }
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            return button;
        }

        public void UseSceneCharacter(SignCharacterController stage, RenderTexture view)
        {
            sceneCharacter = stage;
            if (characterImage != null) characterImage.texture = view;
        }
#endif

        private void Update()
        {
            if (spinner != null && spinner.gameObject.activeInHierarchy) spinner.Rotate(0f, 0f, -300f * Time.unscaledDeltaTime);

            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                SceneTransition.MarkBackHandled();
                if (ViewerOpen) CloseViewer();
                else Leave();
            }
        }

        private void OnDisable()
        {
            if (deviceCamera != null) deviceCamera.StopCamera();
            DisposeRecognition();
        }

        private void OnDestroy() => DisposeRecognition();

        private void Leave()
        {
            if (deviceCamera != null) deviceCamera.StopCamera();
            DisposeRecognition();
            LessonNavigation.Close();
        }

        private void DisposeRecognition()
        {
            session?.Dispose();
            session = null;
            if (landmarkOverlay != null) landmarkOverlay.Clear();
        }

        private async Task LoadAsync()
        {
            ShowState("Loading lesson…", null, loading: true);
            try
            {
                var learning = LearningService.Create();
                if (learning == null)
                {
                    ShowState("Can't load this lesson", "Accounts aren't connected in this build.", retry: false);
                    return;
                }
                string userId = await learning.GetUserIdAsync();
                if (this == null) return;
                if (userId == null)
                {
                    ShowState("Please log in", "Log in to start this lesson.", retry: false);
                    return;
                }

                string lessonId = LessonNavigation.SelectedLessonId ?? await FirstLessonIdAsync(learning);
                if (this == null) return;
                if (lessonId == null)
                {
                    ShowState("Lesson not found", "No published lesson is available yet.", retry: false);
                    return;
                }

                var result = await learning.Content.GetLessonContentAsync(lessonId);
                if (this == null) return;
                if (!result.Success)
                {
                    ShowState("Couldn't load the lesson",
                        result.Error.Kind == Supabase.SupabaseErrorKind.Network
                            ? "Can't reach the server. Check your connection and try again."
                            : "Something went wrong while loading the lesson.", retry: true);
                    return;
                }
                if (result.Value == null)
                {
                    ShowState("Lesson not available", "This lesson isn't published right now.", retry: false);
                    return;
                }

                lesson = result.Value;
                exercises.Clear();
                var unsupported = new HashSet<string>();
                foreach (var exercise in lesson.Exercises)
                {
                    if (string.Equals(exercise.Type, GuidedSignType, StringComparison.OrdinalIgnoreCase)) exercises.Add(exercise);
                    else unsupported.Add(exercise.Type);
                }
                if (unsupported.Count > 0)
                {
                    ShowState("Not available yet", Loc.T("This lesson has exercise types the app can't show yet ({0}).",
                                                   string.Join(", ", unsupported)), retry: false);
                    return;
                }
                if (exercises.Count == 0)
                {
                    ShowState("No exercises yet", "This lesson doesn't have any exercises yet.", retry: false);
                    return;
                }
                if (lesson.SkippedExercises > 0)
                    Debug.LogWarning($"[Lesson] {lesson.SkippedExercises} exercise(s) were skipped as invalid; see the warnings above.");

                titleLabel.text = lesson.Lesson.Title;
                HideState();
                practiceUserId = userId;
                recognizedSigns.Clear();
                foreach (var saved in PracticeProgressStore.Load(userId, lesson.Lesson.Id))
                    if (exercises.Exists(e => e.Id == saved.ExerciseId)) recognizedSigns[saved.ExerciseId] = saved;
                int resume = exercises.FindIndex(e => !recognizedSigns.ContainsKey(e.Id));
                ShowExercise(resume < 0 ? exercises.Count - 1 : resume);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (this != null) ShowState("Couldn't load the lesson", "Something went wrong. Please try again.", retry: true);
            }
        }

        private static async Task<string> FirstLessonIdAsync(LearningService learning)
        {
            var roadmap = await learning.LoadRoadmapAsync();
            if (!roadmap.Success || roadmap.Value.Units.Count == 0 || roadmap.Value.Units[0].Lessons.Count == 0) return null;
            return roadmap.Value.Units[0].Lessons[0].Lesson.Id;
        }

        private void ShowExercise(int i)
        {
            index = Mathf.Clamp(i, 0, exercises.Count - 1);
            var exercise = exercises[index];

            progressLabel.text = $"{index + 1} / {exercises.Count}";
            StartCoroutine(AnimateProgress((index + 1) / (float)exercises.Count));

            expected = -1;
            expectedSign = null;
            string letter = LetterCatalog.IsLetter(exercise.ExpectedLabel) ? exercise.ExpectedLabel
                : exercise.Sign != null && LetterCatalog.IsLetter(exercise.Sign.Label) ? exercise.Sign.Label : null;
            string health = letter != null ? null
                : HealthCatalog.IsHealthSign(exercise.ExpectedLabel) ? exercise.ExpectedLabel
                : exercise.Sign != null && HealthCatalog.IsHealthSign(exercise.Sign.Label) ? exercise.Sign.Label : null;
            if (letter != null)
            {
                expectedSign = letter;
                SignBadgeLayout.Show(numberLabel, LetterCatalog.Display(letter), style != null ? style.roundedRect : null);
                Debug.Log($"[Lesson] Exercise {index + 1}: teaches letter {letter} ({LetterCatalog.Display(letter)}).");
            }
            else if (health != null)
            {
                expectedSign = health;
                SignBadgeLayout.Show(numberLabel, health, style != null ? style.roundedRect : null);
                Debug.Log($"[Lesson] Exercise {index + 1}: teaches the Health sign {health}.");
            }
            else if (ExpectedNumber.TryResolve(exercise, out expected, out string source))
            {
                expectedSign = expected.ToString();
                SignBadgeLayout.Show(numberLabel, expectedSign, style != null ? style.roundedRect : null);
                Debug.Log($"[Lesson] Exercise {index + 1}: expects number {expected} (from {source}).");
            }
            else
            {
                expected = -1;
                SignBadgeLayout.Show(numberLabel, "?", style != null ? style.roundedRect : null);
                Debug.LogWarning($"[Lesson] Exercise {exercise.Id}: couldn't tell which sign it teaches " +
                                 "(no letter or number in its expected label, sign, content or prompt). Recognition is off for it.");
            }

            string text = !string.IsNullOrWhiteSpace(exercise.Instructions) ? exercise.Instructions
                : !string.IsNullOrWhiteSpace(exercise.Prompt) ? exercise.Prompt
                : expected >= 0 ? $"Watch, then sign the number {expected}."
                : letter != null ? $"Watch, then sign the letter {LetterCatalog.Display(letter)}."
                : health != null ? $"Watch, then sign {health}." : "Watch, then practice the sign.";
            SetText(instructionsLabel, text);

            bool demonstrated = false;
            if (characterOrbit != null) characterOrbit.ResetView();
            if (character != null)
            {
                if (expectedSign != null) demonstrated = character.ShowSign(expectedSign);
                else character.StopSign();
            }
            characterCaption.text = demonstrated ? "Watch Sima sign it" : "Sima's demonstration of this sign is coming soon";
            if (replayButton != null) replayButton.gameObject.SetActive(demonstrated);

            ResolveRecognitionTarget(exercise);
            signTimer = targetModelKey != null && exercise.IsCamera && targetModelKey == exercise.RecognitionModelKey
                        && targetLabel == exercise.ExpectedLabel
                ? new CameraQuestionTimer(targetLabel) : null;
            lastStepTime = -1f;
            session?.Reset();
            if (landmarkOverlay != null) landmarkOverlay.Clear();
            UpdateFeedback();
            continueLabel.text = index == exercises.Count - 1 ? "Finish" : "Continue";
            signRequired = exercise.IsCamera && (signTimer != null || RecognitionTarget.TryGetModelKey(exercise, out _, out _));
            SawtakBeidak.Core.SoundManager.Stop(SawtakBeidak.Core.Sfx.Correct);
            UpdateContinue();
        }

        private bool CurrentSigned => index >= 0 && index < exercises.Count && recognizedSigns.ContainsKey(exercises[index].Id);

        private void UpdateContinue()
        {
            bool open = !signRequired || CurrentSigned;
            continueButton.interactable = open && !saving;
            if (continueButton.TryGetComponent<CanvasGroup>(out var fade)) fade.alpha = open ? 1f : 0.55f;
        }

        private void OnContinue()
        {
            if (signRequired && !CurrentSigned)
            {
                UpdateFeedback();
                return;
            }
            if (index < exercises.Count - 1)
            {
                ShowExercise(index + 1);
                return;
            }
            if (deviceCamera != null) deviceCamera.StopCamera();
            DisposeRecognition();
            if (character != null) character.StopSign();
            _ = SaveCompletionAsync();
        }

        private void RecordRecognizedSign()
        {
            if (signTimer == null || session == null || index < 0 || index >= exercises.Count) return;
            var exercise = exercises[index];
            if (recognizedSigns.ContainsKey(exercise.Id)) return;
            float now = Time.unscaledTime;
            float delta = lastStepTime < 0f ? 0f : Mathf.Min(now - lastStepTime, 0.5f);
            lastStepTime = now;
            var outcome = signTimer.Update(delta, session.LastResult);
            if (outcome == CameraQuestionTimer.Event.WrongReading) SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.Incorrect);
            if (outcome != CameraQuestionTimer.Event.Accepted || session.Model == null) return;
            recognizedSigns[exercise.Id] = ExerciseAnswer.CameraRecognized(exercise.Id, session.ModelKey, session.Model.Version,
                                                                             targetLabel, signTimer.AcceptedConfidence);
            PracticeProgressStore.Save(practiceUserId, lesson.Lesson.Id, recognizedSigns.Values);
            SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.Correct);
            UpdateContinue();
        }

        private async Task SaveCompletionAsync()
        {
            if (saving) return;
            saving = true;
            ShowState("Saving your progress…", null, loading: true);
            try
            {
                var answers = new List<ExerciseAnswer>();
                foreach (var exercise in exercises)
                {
                    if (!exercise.IsCamera) continue;
                    answers.Add(recognizedSigns.TryGetValue(exercise.Id, out var answer) ? answer : ExerciseAnswer.CameraSkip(exercise.Id));
                }

                var learning = LearningService.Create();
                var result = learning == null
                    ? Supabase.SupabaseResult<LessonCompletionResult>.Fail(Supabase.SupabaseErrorKind.NotConfigured, "Accounts aren't connected.")
                    : await learning.Progress.SubmitLessonAsync(lesson.Lesson.Id, answers);
                if (this == null) return;

                bool letters = exercises.Exists(e => LetterCatalog.IsLetter(e.ExpectedLabel));
                bool healthSigns = exercises.Exists(e => HealthCatalog.IsHealthSign(e.ExpectedLabel));
                string done = Loc.T(letters ? "You went through all {0} letters." : healthSigns ? "You went through all {0} signs." : "You went through all {0} numbers.", exercises.Count);
                if (result.Success)
                {
                    string signed = recognizedSigns.Count > 0 ? "\n" + Loc.T("You signed {0} of {1} with the camera.", recognizedSigns.Count, exercises.Count) : "";
                    string xp = result.Value.XpAwarded > 0 ? "\n<b>" + Loc.T("+{0} XP", result.Value.XpAwarded) + "</b>" : "";
                    Debug.Log($"[Lesson] Saved '{lesson.Lesson.Title}': {result.Value.Status}, score {result.Value.Score}, " +
                              $"XP +{result.Value.XpAwarded}, streak {result.Value.CurrentStreak}.");
                    PracticeProgressStore.Clear(practiceUserId, lesson.Lesson.Id);
                    SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.LessonComplete);
                    ShowState("Level complete!", done + signed + xp + "\n\n<size=80%>" + Loc.T("Your progress is saved.") + "</size>", finished: true);
                    return;
                }

                string reason = result.Error.Message ?? "";
                Debug.LogWarning($"[Lesson] Couldn't save '{lesson.Lesson.Title}': {result.Error}");
                string why =
                    reason.Contains("lesson_locked") ? "Finish the previous level first, then this one can be saved." :
                    reason.Contains("submitted_too_recently") ? "It was just saved a moment ago. Wait a few seconds and try again." :
                    result.Error.Kind == Supabase.SupabaseErrorKind.Network ? "Can't reach the server. Check your connection and try again." :
                    "Something went wrong while saving. Please try again.";
                ShowState("Level complete!", done + "\n\n<size=80%>" + Loc.T("Your progress wasn't saved: {0}", Loc.T(why)) + "</size>",
                          retry: true, onRetry: () => _ = SaveCompletionAsync());
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (this != null)
                    ShowState("Level complete!", "<size=80%>" + Loc.T("Your progress wasn't saved. Please try again.") + "</size>",
                              retry: true, onRetry: () => _ = SaveCompletionAsync());
            }
            finally
            {
                saving = false;
            }
        }

        private IEnumerator AnimateProgress(float target)
        {
            float from = progressFill.anchorMax.x;
            yield return UIMotion.Tween(0.35f, t => progressFill.anchorMax = new Vector2(Mathf.Lerp(from, target, Ease.OutCubic(t)), 1f));
        }

        private void OnCameraButton()
        {
            if (deviceCamera.State == DeviceCameraState.Running) deviceCamera.StopCamera();
            else deviceCamera.StartOrOpenSettings();
        }

        private void OnCameraState(DeviceCameraState state)
        {
            bool running = state == DeviceCameraState.Running;
            cameraOverlay.SetActive(!running);
            if (cameraPlaceholder != null) cameraPlaceholder.SetActive(!running);
            stopCameraButton.gameObject.SetActive(running);
            cameraButton.gameObject.SetActive(state != DeviceCameraState.RequestingPermission && state != DeviceCameraState.Starting);

            switch (state)
            {
                case DeviceCameraState.Off:
                    cameraStatus.text = "Practice in front of your camera";
                    cameraButtonLabel.text = "Start practice";
                    break;
                case DeviceCameraState.RequestingPermission:
                    cameraStatus.text = "Waiting for camera permission…";
                    break;
                case DeviceCameraState.Starting:
                    cameraStatus.text = "Starting the camera…";
                    break;
                case DeviceCameraState.PermissionDenied:
                    bool blocked = deviceCamera.PermissionBlocked;
                    cameraStatus.text = blocked ? DeviceCameraController.BlockedMessage
                        : "Camera access is off. Allow Idak Sawtak to use the camera in your phone's Settings.";
                    cameraButtonLabel.text = blocked ? DeviceCameraController.OpenSettingsLabel : "Try again";
                    break;
                case DeviceCameraState.NoCamera:
                    cameraStatus.text = "No camera was found on this device.";
                    cameraButton.gameObject.SetActive(false);
                    break;
                case DeviceCameraState.Failed:
                    cameraStatus.text = "The camera couldn't start.";
                    cameraButtonLabel.text = "Try again";
                    break;
            }

            if (!running && landmarkOverlay != null) landmarkOverlay.Clear();
            if (session != null) session.Reset();
            UpdateFeedback();
            if (running && !recognizing) StartCoroutine(RecognitionLoop());
        }

        private void ResolveRecognitionTarget(Exercise exercise)
        {
            targetModelKey = null;
            targetLabel = null;
            recognitionOffReason = null;

            if (!RecognitionTarget.TryGetModelKey(exercise, out string key, out string keySource))
            {
                string devKey = DevelopmentModelKeyFor(out string devSource);
                if (devKey == null)
                {
                    recognitionOffReason = "Sign checking isn't set up for this exercise yet, so the camera is for practice only.";
                    Debug.Log($"[Lesson] Exercise {exercise.Id}: no recognition_model_key in the database" +
                              (lesson.RecognitionMetadataAvailable ? "" : " (column not created yet)") + "; recognition off.");
                    return;
                }
                key = devKey;
                keySource = devSource;
                Debug.LogWarning($"[Lesson] Exercise {exercise.Id}: using {key} from the {keySource}.");
            }
            if (!RecognitionModelKeys.IsKnown(key))
            {
                recognitionOffReason = "This exercise asks for a sign checker the app doesn't have.";
                Debug.LogWarning($"[Lesson] Exercise {exercise.Id}: unknown recognition model '{key}' ({keySource}).");
                return;
            }

            if (session == null) session = SignRecognitionSession.Create(key);
            else if (session.ModelKey != key) session.SwitchModel(key);
            if (session.Model == null || !session.IsReady)
            {
                recognitionOffReason = RecognitionDiagnostics.UnavailableMessage;
                Debug.LogWarning($"[Lesson] Recognition unavailable: {session.Problem}");
                return;
            }

            if (!RecognitionTarget.TryGetExpectedLabel(exercise, session.Model, out targetLabel, out string labelSource))
            {
                recognitionOffReason = "Sign checking is off for this exercise (its expected sign isn't set).";
                Debug.LogWarning($"[Lesson] Exercise {exercise.Id}: no valid expected label for {key} ({labelSource ?? "none found"}).");
                return;
            }
            targetModelKey = key;
            Debug.Log($"[Lesson] Exercise {index + 1}: model {key} ({keySource}), expects '{targetLabel}' ({labelSource}).");
        }

        private string DevelopmentModelKeyFor(out string source)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (RecognitionModelKeys.IsKnown(developmentModelKey?.Trim()))
            {
                source = "DEVELOPMENT override set in the LessonScreen Inspector (not from the database)";
                return developmentModelKey.Trim();
            }
            if (expected >= 0)
            {
                source = "DEVELOPMENT default for number exercises (Editor/Development build only, not from the database)";
                return RecognitionModelKeys.Numbers;
            }
#endif
            source = null;
            return null;
        }

        private IEnumerator RecognitionLoop()
        {
            recognizing = true;
            while (deviceCamera != null && deviceCamera.State == DeviceCameraState.Running)
            {
                // One step per new camera frame. MediaPipe runs synchronously (VIDEO mode, like the Python demos).
                if (targetModelKey != null && session != null && session.IsReady && deviceCamera.HasNewFrame)
                {
                    session.Step(deviceCamera.Frame, deviceCamera.FrameInfo);
                    RecordRecognizedSign();
                    if (showDiagnostics && RecognitionDiagnostics.Enabled)
                    {
                        if (landmarkOverlay == null) landmarkOverlay = LandmarkOverlay.Create(deviceCamera.Viewport, deviceCamera, style.bodyFont);
                        landmarkOverlay.Show(session.LastFrame, session.LastResult.UsedHands);
                    }
                    UpdateFeedback();
                }
                yield return null;
            }
            recognizing = false;
        }

        private void UpdateFeedback()
        {
            if (feedbackLabel == null) return;
            Color tone = ThemeManager.Palette.Get(ThemeRole.TextSecondary);
            string text;

            if (CurrentSigned)
            {
                text = Loc.T("Correct! You signed it. Tap Continue.");
                tone = ThemeManager.Palette.Get(ThemeRole.Success);
            }
            else if (targetModelKey == null)
                text = signRequired ? Loc.T(recognitionOffReason ?? "Sign checking isn't available for this exercise.") + " " +
                                      Loc.T("Continue unlocks after the sign is recognized.")
                                    : recognitionOffReason ?? "Sign checking isn't available for this exercise.";
            else if (deviceCamera == null || deviceCamera.State != DeviceCameraState.Running)
                text = signRequired ? "Start practice and sign it to continue." : "Start practice to check your sign.";
            else
            {
                var r = session.LastResult;
                switch (r.Status)
                {
                    case SignRecognitionStatus.NoHand: text = "No hand detected. Show your hand to the camera."; break;
                    case SignRecognitionStatus.Collecting: text = "…"; break;
                    case SignRecognitionStatus.Uncertain: text = "Not sure – hold still."; break;
                    case SignRecognitionStatus.Unknown: text = "I don't recognise that sign. Try again slowly."; break;
                    default:
                        if (r.Label == targetLabel)
                        {
                            text = $"That's {Inline(LetterCatalog.Display(targetLabel))}! Nicely signed.";
                            tone = ThemeManager.Palette.Get(ThemeRole.Success);
                        }
                        else
                        {
                            text = $"I see {Inline(LetterCatalog.Display(r.Label))}. Try signing {Inline(LetterCatalog.Display(targetLabel))}.";
                            tone = ThemeManager.Palette.Get(ThemeRole.TextPrimary);
                        }
                        break;
                }
                if (showDiagnostics && RecognitionDiagnostics.Enabled)
                    text += $"\n<size=60%>{session.ModelKey} · {r.Status} · top {r.ModelTopForDiagnostics ?? "-"} " +
                            $"{Mathf.RoundToInt(r.Confidence * 100f)}% · {session.ProcessedFps:0} fps · {session.FrameMilliseconds:0} ms</size>";
            }
            feedbackLabel.text = text;
            feedbackLabel.color = tone;
        }

        private bool ViewerOpen => viewerPanel != null && viewerPanel.activeSelf;

        private void OpenViewer()
        {
            if (viewerPanel == null) return;
            viewerPanel.SetActive(true);
            viewerPanel.transform.SetAsLastSibling();
            if (statePanel != null && statePanel.activeSelf) statePanel.transform.SetAsLastSibling();
        }

        private void CloseViewer()
        {
            if (viewerPanel != null) viewerPanel.SetActive(false);
        }

        private void ShowState(string title, string message, bool retry = false, bool loading = false, bool finished = false,
                               Action onRetry = null)
        {
            CloseViewer();
            statePanel.SetActive(true);
            statePanel.transform.SetAsLastSibling();
            stateTitle.text = title;
            stateMessage.text = message ?? "";
            spinner.gameObject.SetActive(loading);

            statePrimary.gameObject.SetActive(!loading);
            statePrimary.onClick.RemoveAllListeners();
            stateSecondary.gameObject.SetActive(!loading && retry);
            stateSecondary.onClick.RemoveAllListeners();

            if (finished || !retry)
            {
                statePrimaryLabel.text = finished ? "Back to roadmap" : "Back";
                statePrimary.onClick.AddListener(Leave);
            }
            else
            {
                statePrimaryLabel.text = "Try again";
                statePrimary.onClick.AddListener(() => { if (onRetry != null) onRetry(); else _ = LoadAsync(); });
                stateSecondaryLabel.text = "Back";
                stateSecondary.onClick.AddListener(Leave);
            }
        }

        private void HideState() => statePanel.SetActive(false);

#if UNITY_EDITOR

        private void BuildUi(bool forEditor)
        {
            layoutRoot = NewRect("LessonLayout", transform);
            Stretch(layoutRoot);
            var root = layoutRoot;

            var background = NewImage("Background", root, null, ThemeRole.Background);
            Stretch(background.rectTransform);

            safeArea = NewRect("SafeArea", root);
            Stretch(safeArea);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();

            var column = NewRect("Column", safeArea);
            Stretch(column);
            var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(44, 44, 20, 40);
            layout.spacing = 22;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            BuildTopBar(column);
            BuildProgressBar(column);
            BuildCharacterCard(column);
            BuildCameraCard(column);

            instructionsLabel = NewText("Instructions", column, style.bodyFont, 34f, ThemeRole.TextPrimary);
            instructionsLabel.alignment = TextAlignmentOptions.Center;
            instructionsLabel.enableAutoSizing = true;
            instructionsLabel.fontSizeMin = 24f;
            instructionsLabel.fontSizeMax = 34f;
            Element(instructionsLabel.gameObject, 96f);

            feedbackPill = NewImage("Feedback", column, style.roundedRect, ThemeRole.Pill);
            feedbackPill.type = Image.Type.Sliced;
            feedbackPill.pixelsPerUnitMultiplier = 1.4f;
            Element(feedbackPill.gameObject, 88f);
            feedbackLabel = NewText("Label", feedbackPill.rectTransform, style.bodyFont, 30f, ThemeRole.None);
            Stretch(feedbackLabel.rectTransform, 24f, 4f);
            feedbackLabel.alignment = TextAlignmentOptions.Center;
            feedbackLabel.enableAutoSizing = true;
            feedbackLabel.fontSizeMin = 22f;
            feedbackLabel.fontSizeMax = 30f;
            ThemedGraphic.Exclude(feedbackLabel.gameObject);

            continueButton = NewButton(column, "Continue", out continueLabel, primary: true);
            Element(continueButton.gameObject, 136f);

            BuildStatePanel(root);
            if (forEditor) FillSampleContent();
        }

        private void FillSampleContent()
        {
            titleLabel.text = "Lesson title";
            progressLabel.text = "1 / 6";
            progressFill.anchorMax = new Vector2(1f / 6f, 1f);
            numberLabel.text = "0";
            characterCaption.text = "Watch Sima sign it";
            instructionsLabel.text = "Watch, then sign the number shown.";
            feedbackLabel.text = "Start practice to check your sign.";
            feedbackLabel.color = ThemeManager.Palette.Get(ThemeRole.TextSecondary);
            cameraStatus.text = "Practice in front of your camera";
            cameraButtonLabel.text = "Start practice";
            stopCameraButton.gameObject.SetActive(false);
            stateTitle.text = "Loading lesson…";
            statePanel.SetActive(false);
        }

        private void BuildTopBar(RectTransform parent)
        {
            var bar = NewRect("TopBar", parent);
            Element(bar.gameObject, 110f);

            var back = NewImage("BackButton", bar, style.circle, ThemeRole.Pill);
            back.raycastTarget = true;
            Place(back.rectTransform, new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(100f, 100f));
            var chevron = NewImage("Icon", back.rectTransform, style.chevronLeft, ThemeRole.TextPrimary);
            Place(chevron.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-3f, 0f), new Vector2(48f, 48f));
            backButton = back.gameObject.AddComponent<Button>();
            backButton.targetGraphic = back;

            titleLabel = NewText("Title", bar, style.headingFont, 44f, ThemeRole.TextPrimary);
            titleLabel.text = LessonNavigation.SelectedLessonTitle ?? "Lesson";
            titleLabel.fontStyle = FontStyles.Bold;
            titleLabel.alignment = TextAlignmentOptions.Center;
            titleLabel.enableAutoSizing = true;
            titleLabel.fontSizeMin = 30f;
            titleLabel.fontSizeMax = 44f;
            Stretch(titleLabel.rectTransform, 130f, 0f);

            progressLabel = NewText("Progress", bar, style.headingFont, 34f, ThemeRole.Accent);
            progressLabel.fontStyle = FontStyles.Bold;
            progressLabel.alignment = TextAlignmentOptions.MidlineRight;
            var rect = progressLabel.rectTransform;
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.sizeDelta = new Vector2(120f, 0f);
            rect.anchoredPosition = Vector2.zero;
        }

        private void BuildProgressBar(RectTransform parent)
        {
            var track = NewImage("ProgressTrack", parent, style.roundedRect, ThemeRole.Track);
            track.type = Image.Type.Sliced;
            track.pixelsPerUnitMultiplier = 6f;
            Element(track.gameObject, 20f);
            var fill = NewImage("Fill", track.rectTransform, style.roundedRect, ThemeRole.Completed);
            fill.type = Image.Type.Sliced;
            fill.pixelsPerUnitMultiplier = 6f;
            progressFill = fill.rectTransform;
            progressFill.anchorMin = Vector2.zero;
            progressFill.anchorMax = new Vector2(0f, 1f);
            progressFill.offsetMin = progressFill.offsetMax = Vector2.zero;
        }

        private void BuildCharacterCard(RectTransform parent)
        {
            var card = Card("CharacterCard", parent);
            Element(card.gameObject, 420f, flexible: 1.2f);

            var glow = NewImage("Glow", card.rectTransform, style.softGlow, ThemeRole.None);
            Stretch(glow.rectTransform, -40f, -40f);
            glow.color = new Color(0.706f, 0.549f, 1f, 0.3f);

            characterImage = NewRaw("Character", card.rectTransform);
            Stretch(characterImage.rectTransform, 0f, 50f);
            var fitter = characterImage.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            // Set explicitly: in Edit Mode the image has no height yet, and Unity would otherwise store width/0 (1000),
            // squashing Sima to a 1-pixel strip. The character texture is square.
            fitter.aspectRatio = 1f;

            var badge = NewImage("NumberBadge", card.rectTransform, style.circle, ThemeRole.Completed);
            Place(badge.rectTransform, new Vector2(0f, 1f), new Vector2(96f, -96f), new Vector2(140f, 140f));
            numberLabel = NewText("Number", badge.rectTransform, style.headingFont, 84f, ThemeRole.OnAccent);
            numberLabel.fontStyle = FontStyles.Bold;
            numberLabel.alignment = TextAlignmentOptions.Center;
            Stretch(numberLabel.rectTransform);
            numberLabel.text = "";

            characterCaption = NewText("Caption", card.rectTransform, style.bodyFont, 26f, ThemeRole.TextSecondary);
            characterCaption.alignment = TextAlignmentOptions.Center;
            var rect = characterCaption.rectTransform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(-40f, 50f);
            rect.anchoredPosition = new Vector2(0f, 14f);
        }

        private void BuildCameraCard(RectTransform parent)
        {
            var card = Card("CameraCard", parent);
            Element(card.gameObject, 360f, flexible: 1f);

            var viewport = NewRect("Viewport", card.rectTransform);
            Stretch(viewport, 10f, 10f);
            viewport.gameObject.AddComponent<RectMask2D>();

            var placeholder = NewImage("CameraPlaceholder", viewport, style.roundedRect, ThemeRole.Track);
            placeholder.type = Image.Type.Sliced;
            placeholder.pixelsPerUnitMultiplier = 1.2f;
            Stretch(placeholder.rectTransform);
            cameraPlaceholder = placeholder.gameObject;

            var preview = NewRaw("Preview", viewport);
            preview.enabled = false;
            ThemedGraphic.Exclude(preview.gameObject);

            deviceCamera = card.gameObject.AddComponent<DeviceCameraController>();
            deviceCamera.Configure(preview, viewport);

            cameraOverlay = NewRect("Overlay", card.rectTransform).gameObject;
            Stretch((RectTransform)cameraOverlay.transform);
            cameraStatus = NewText("Status", (RectTransform)cameraOverlay.transform, style.bodyFont, 30f, ThemeRole.TextSecondary);
            cameraStatus.alignment = TextAlignmentOptions.Center;
            var statusRect = cameraStatus.rectTransform;
            statusRect.anchorMin = new Vector2(0.08f, 0.5f);
            statusRect.anchorMax = new Vector2(0.92f, 1f);
            statusRect.offsetMin = new Vector2(0f, 10f);
            statusRect.offsetMax = new Vector2(0f, -20f);

            cameraButton = NewButton((RectTransform)cameraOverlay.transform, "Start practice", out cameraButtonLabel, primary: true);
            var buttonRect = (RectTransform)cameraButton.transform;
            buttonRect.anchorMin = buttonRect.anchorMax = new Vector2(0.5f, 0.32f);
            buttonRect.sizeDelta = new Vector2(440f, 116f);

            stopCameraButton = NewButton(card.rectTransform, "Stop", out _, primary: false);
            var stopRect = (RectTransform)stopCameraButton.transform;
            stopRect.anchorMin = stopRect.anchorMax = new Vector2(1f, 1f);
            stopRect.pivot = new Vector2(1f, 1f);
            stopRect.anchoredPosition = new Vector2(-22f, -22f);
            stopRect.sizeDelta = new Vector2(150f, 76f);
        }

        private void BuildStatePanel(RectTransform root)
        {
            var panel = NewImage("StatePanel", root, null, ThemeRole.Background);
            panel.raycastTarget = true;
            Stretch(panel.rectTransform);
            statePanel = panel.gameObject;

            var box = NewRect("Box", panel.rectTransform);
            box.anchorMin = new Vector2(0.08f, 0.3f);
            box.anchorMax = new Vector2(0.92f, 0.72f);
            box.offsetMin = box.offsetMax = Vector2.zero;

            spinner = NewImage("Spinner", box, style.spinnerArc, ThemeRole.Completed).rectTransform;
            Place(spinner, new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(110f, 110f));

            stateTitle = NewText("Title", box, style.headingFont, 56f, ThemeRole.TextPrimary);
            stateTitle.fontStyle = FontStyles.Bold;
            stateTitle.alignment = TextAlignmentOptions.Center;
            Band(stateTitle.rectTransform, 0.62f, 0.8f);
            stateMessage = NewText("Message", box, style.bodyFont, 34f, ThemeRole.TextSecondary);
            stateMessage.alignment = TextAlignmentOptions.Top;
            Band(stateMessage.rectTransform, 0.3f, 0.6f);

            statePrimary = NewButton(box, "Back", out statePrimaryLabel, primary: true);
            Band((RectTransform)statePrimary.transform, 0.08f, 0.24f);
            stateSecondary = NewButton(panel.rectTransform, "Back", out stateSecondaryLabel, primary: false);
            var secondaryRect = (RectTransform)stateSecondary.transform;
            secondaryRect.anchorMin = new Vector2(0.08f, 0.2f);
            secondaryRect.anchorMax = new Vector2(0.92f, 0.27f);
            secondaryRect.offsetMin = secondaryRect.offsetMax = Vector2.zero;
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
            text.fontSizeMin = 24f;
            text.fontSizeMax = 40f;
            Stretch(text.rectTransform, 20f, 0f);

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
            if (role != ThemeRole.None) SetRole(text, role);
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
