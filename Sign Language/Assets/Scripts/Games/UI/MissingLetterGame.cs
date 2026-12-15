using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.Learning.Quiz;
using SawtakBeidak.Learning.Recognition;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class MissingLetterGame : MiniGameBase
    {
        public const int QuestionsPerRound = 10;
        public const string LockedMessage = "Complete the previous level to unlock this one!";

        [Header("Missing Letter")]
        [SerializeField] private Image picture;
        [SerializeField] private TMP_Text wordLabel;
        [Tooltip("Light panel behind the word (Apply App Fixes adds it). With it the word is dark purple in every theme.")]
        [SerializeField] private Image wordPanel;
        [SerializeField] private TMP_Text hintLabel;
        [SerializeField] private Button nextButton;

        [Header("Camera")]
        [SerializeField] private DeviceCameraController deviceCamera;
        [SerializeField] private GameObject cameraPlaceholder;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button skipButton;

        [Header("Level (title above the word card)")]
        [SerializeField] private TMP_Text levelLabel;

        [Header("Level selection (Idak Sawtak > Fixes > Apply App Fixes adds these)")]
        [SerializeField] private GameObject levelSelect;
        [SerializeField] private GameObject hud;
        [SerializeField] private GameObject levelGrid;
        [SerializeField] private MissingLetterLevelCardView[] levelCards;
        [SerializeField] private TMP_Text selectStatus;
        [SerializeField] private Button selectRetryButton;
        [SerializeField] private Button practiceButton;
        [SerializeField] private GameObject lockedBanner;
        [SerializeField] private TMP_Text lockedBannerLabel;

        [Header("Leave a level")]
        [SerializeField] private GameObject leaveDialog;
        [SerializeField] private Button keepPlayingButton;
        [SerializeField] private Button leaveButton;

        private enum Mode { Select, Level, Practice }

        private sealed class Question
        {
            public MissingLetterQuestion Q;
            public Sprite Image;
            public string English;
            public string ItemId;
        }

        private readonly List<Question> questions = new List<Question>();
        private readonly List<GameItemAnswer> answers = new List<GameItemAnswer>();
        private Mode mode = Mode.Select;
        private MissingLetterLevelDto[] levels;
        private MissingLetterLevelDto currentLevel;
        private Task pendingSave;
        private int loadVersion;
        private int index;
        private SignRecognitionSession recognition;
        private CameraQuestionTimer timer;
        private Learning.Character.SignRevealView reveal;
        private float lastStepTime = -1f;
        private float messageUntil;
        private float lockedBannerUntil;
        private bool answered;

        protected override void Awake()
        {
            base.Awake();
            nextButton.onClick.AddListener(Next);
            if (retryButton != null) retryButton.onClick.AddListener(Retry);
            if (skipButton != null) skipButton.onClick.AddListener(Skip);
            if (deviceCamera != null) deviceCamera.StateChanged += OnCameraState;
            SawtakBeidak.UI.TextFit.Wrap(lockedBannerLabel, 24f);
            SawtakBeidak.UI.TextFit.Wrap(selectStatus, 24f);
            if (levelCards != null)
                for (int i = 0; i < levelCards.Length; i++)
                    if (levelCards[i] != null) { levelCards[i].Index = i; levelCards[i].Clicked += OnCardClicked; }
            if (selectRetryButton != null) selectRetryButton.onClick.AddListener(() => _ = LoadLevelsAsync());
            if (practiceButton != null) practiceButton.onClick.AddListener(BeginPracticeRound);
            if (keepPlayingButton != null) keepPlayingButton.onClick.AddListener(() => leaveDialog.SetActive(false));
            if (leaveButton != null) leaveButton.onClick.AddListener(ShowLevelSelect);
            if (Results != null) Results.SetButtonLabels(null, levelSelect != null ? "Back to Levels" : null);
            Theming.ThemedGraphic.Exclude(picture.gameObject);
            PrepareWordLabel();
        }

        private static readonly Color WordInk = new Color32(0x2E, 0x1A, 0x5C, 0xFF);
        private static readonly Color WordSolved = new Color32(0x1E, 0x8E, 0x5A, 0xFF);
        private static readonly Color WordRevealed = new Color32(0x6B, 0x3F, 0xD8, 0xFF);
        private const string SlotHex = "#8A4DFF";

        /// <summary>
        /// Arabic is a joined script, so the word label must not use TMP's simulated bold: faux bold adds the font's
        /// boldSpacing after EVERY glyph (Almarai: 7 % of an em), which pulls connected letters apart. The weight comes
        /// from the real Almarai Bold font asset instead (set by the builder / Apply App Fixes). No extra character or
        /// word spacing, one line, centred.
        /// </summary>
        private void PrepareWordLabel()
        {
            if (wordLabel == null) return;
            wordLabel.fontStyle &= ~FontStyles.Bold;
            ArabicText.UseShapedArabicFeatures(wordLabel);
            wordLabel.characterSpacing = 0f;
            wordLabel.wordSpacing = 0f;
            wordLabel.textWrappingMode = TextWrappingModes.NoWrap;
            wordLabel.alignment = TextAlignmentOptions.Center;
        }

        private Color Ink(Theming.ThemeRole fallback) => wordPanel != null ? (fallback == Theming.ThemeRole.Success ? WordSolved
            : fallback == Theming.ThemeRole.Accent ? WordRevealed : WordInk) : Theming.ThemeManager.Palette.Get(fallback);

        private void ShowWord(string logical, Theming.ThemeRole role)
        {
            wordLabel.color = Ink(role);
            ArabicText.Apply(wordLabel, logical);
        }

        protected override void StartRound()
        {
            if (levelSelect == null)
            {
                Debug.LogError("[Missing Letter] Games.unity has no level selection yet. Run Idak Sawtak > Fixes > Apply App Fixes (keeps your edits), then press Play again.");
                BeginPracticeRound();
                return;
            }
            ShowLevelSelect();
        }

        protected override void ReplayRound()
        {
            if (mode == Mode.Level && currentLevel != null && currentLevel.unlocked) BeginLevel(currentLevel);
            else if (mode == Mode.Practice) BeginPracticeRound();
            else StartRound();
        }

        protected override void OnBackRequested()
        {
            if (leaveDialog != null && leaveDialog.activeSelf) { leaveDialog.SetActive(false); return; }
            if (mode == Mode.Select || levelSelect == null) { Close(); return; }
            if (ResultsVisible) { ShowLevelSelect(); return; }
            bool started = index > 0 || answers.Count > 0 || answered;
            if (mode == Mode.Level && started && leaveDialog != null) { leaveDialog.SetActive(true); leaveDialog.transform.SetAsLastSibling(); return; }
            ShowLevelSelect();
        }

        protected override void OnResultsBack()
        {
            if (levelSelect == null) Close();
            else ShowLevelSelect();
        }

        private void ShowLevelSelect()
        {
            mode = Mode.Select;
            currentLevel = null;
            OnStopped();
            HideResults();
            feedback.Hide();
            if (leaveDialog != null) leaveDialog.SetActive(false);
            SetPlayAreaVisible(false);
            if (hud != null) hud.SetActive(false);
            levelSelect.SetActive(true);
            HideLockedBanner();
            _ = LoadLevelsAsync();
        }

        private void ShowPlayArea()
        {
            if (levelSelect != null) levelSelect.SetActive(false);
            if (leaveDialog != null) leaveDialog.SetActive(false);
            if (hud != null) hud.SetActive(true);
            SetPlayAreaVisible(true);
        }

        private async Task LoadLevelsAsync()
        {
            int version = ++loadVersion;
            if (levels != null) { BindCards(levels); SetSelectState(null, false, false); }
            else SetSelectState("Loading levels…", false, false, gridVisible: false);

            if (pendingSave != null)
            {
                try { await pendingSave; } catch (Exception e) { Debug.LogException(e); }
                if (this == null || version != loadVersion) return;
            }

            var repository = MissingLetterLevelRepository.CreateDefault();
            if (repository == null)
            {
                levels = null;
                SetSelectState("Sign in to play the levels and save your progress.", true, true, gridVisible: false);
                return;
            }
            var result = await repository.GetLevelsAsync();
            if (this == null || version != loadVersion || mode != Mode.Select) return;
            if (!result.Success)
            {
                Debug.LogWarning("[Missing Letter] Levels couldn't be loaded: " + result.Error);
                if (levels != null) SetSelectState("Couldn't refresh your levels. Check your connection.", true, false);
                else SetSelectState("Couldn't load the levels. Check your connection and try again.", true, true, gridVisible: false);
                return;
            }
            if (result.Value.Length == 0)
            {
                levels = null;
                SetSelectState("No levels are available yet.", true, true, gridVisible: false);
                return;
            }
            levels = result.Value;
            BindCards(levels);
            SetSelectState(null, false, false);
        }

        private void SetSelectState(string message, bool retry, bool practice, bool gridVisible = true)
        {
            if (levelGrid != null) levelGrid.SetActive(gridVisible);
            if (selectStatus != null)
            {
                selectStatus.gameObject.SetActive(!string.IsNullOrEmpty(message));
                selectStatus.text = message ?? "";
            }
            if (selectRetryButton != null) selectRetryButton.gameObject.SetActive(retry);
            if (practiceButton != null) practiceButton.gameObject.SetActive(practice);
        }

        private void BindCards(MissingLetterLevelDto[] data)
        {
            if (levelCards == null) return;
            for (int i = 0; i < levelCards.Length; i++)
            {
                var card = levelCards[i];
                if (card == null) continue;
                if (i >= data.Length) { card.gameObject.SetActive(false); continue; }
                var level = data[i];
                card.Bind(level.level, level.title, CoverOf(level), level.unlocked, level.Completed);
            }
        }

        private static Sprite CoverOf(MissingLetterLevelDto level)
        {
            string key = !string.IsNullOrEmpty(level.cover_image_key) ? level.cover_image_key
                       : level.items != null && level.items.Length > 0 ? level.items[0].image_key : null;
            return key != null ? Resources.Load<Sprite>("Vocabulary/" + key) : null;
        }

        private void OnCardClicked(MissingLetterLevelCardView card)
        {
            if (mode != Mode.Select || levels == null || card.Index >= levels.Length) return;
            var level = levels[card.Index];
            if (!level.unlocked) { ShowLockedBanner(LockedMessage); return; }
            BeginLevel(level);
        }

        private void ShowLockedBanner(string text)
        {
            if (lockedBanner == null) return;
            if (lockedBannerLabel != null) lockedBannerLabel.text = text;
            lockedBanner.SetActive(true);
            lockedBannerUntil = Time.unscaledTime + 2.5f;
        }

        private void HideLockedBanner()
        {
            if (lockedBanner != null) lockedBanner.SetActive(false);
            lockedBannerUntil = 0f;
        }

        private void BeginLevel(MissingLetterLevelDto level)
        {
            if (level == null || !level.unlocked) { ShowLockedBanner(LockedMessage); return; }
            mode = Mode.Level;
            currentLevel = level;
            HideResults();
            questions.Clear();
            foreach (var (item, q) in MissingLetterLevelRepository.Questions(level))
                questions.Add(new Question { Q = q, English = item.english, ItemId = item.id, Image = Resources.Load<Sprite>("Vocabulary/" + item.image_key) });
            if (levelLabel != null) levelLabel.text = $"Level {level.level} · {level.title}";
            ShowPlayArea();
            StartQuestions();
        }

        private void BeginPracticeRound()
        {
            mode = Mode.Practice;
            currentLevel = null;
            HideResults();
            var words = GameContent.Words();
            MissingLetterQuestion.Shuffle(words, Random);
            questions.Clear();
            foreach (var entry in words)
            {
                if (questions.Count >= QuestionsPerRound) break;
                string word = (entry.word ?? string.Empty).Trim();
                var q = MissingLetterQuestion.Create(word, Random, entry.hideableIndices);
                if (q != null) questions.Add(new Question { Q = q, English = entry.english, Image = entry.image });
                else Debug.LogWarning($"[Missing Letter] '{word}' ({entry.english}) has no letter with a trained sign; skipped.");
            }
            if (levelLabel != null) levelLabel.text = "Practice words (not saved)";
            ShowPlayArea();
            StartQuestions();
        }

        private void StartQuestions()
        {
            answers.Clear();
            BeginSession();
            index = 0;
            answered = false;
            if (questions.Count == 0 || deviceCamera == null) { Finish(false, "This level isn't available right now."); return; }

            if (recognition == null) recognition = SignRecognitionSession.Create(RecognitionModelKeys.Alphabet);
            else if (recognition.ModelKey != RecognitionModelKeys.Alphabet) recognition.SwitchModel(RecognitionModelKeys.Alphabet);
            if (recognition == null || !recognition.IsReady)
                Debug.LogWarning("[Missing Letter] Recognition unavailable: " + recognition?.Problem);

            if (deviceCamera.State != DeviceCameraState.Running) deviceCamera.StartCamera();
            Show();
        }

        protected override void OnStopped()
        {
            HideReveal();
            if (deviceCamera != null) deviceCamera.StopCamera();
            recognition?.Dispose();
            recognition = null;
            timer = null;
        }

        private void OnDisable() => OnStopped();

        private void Show()
        {
            var item = questions[index];
            SetProgress(index, questions.Count);
            picture.sprite = item.Image;
            picture.enabled = item.Image != null;
            picture.preserveAspect = true;
            ShowWord(item.Q.MaskedWord(wordPanel != null ? SlotHex : AccentHex(), MissingLetterQuestion.SlotRaiseEm), Theming.ThemeRole.TextPrimary);
            if (hintLabel != null)
                hintLabel.text = string.IsNullOrWhiteSpace(item.English) || SawtakBeidak.Localization.Loc.IsArabic ? "Sign the missing letter" : $"{item.English}: sign the missing letter";
            nextButton.gameObject.SetActive(false);
            feedback.Hide();
            HideReveal();
            answered = false;
            if (deviceCamera != null && deviceCamera.State != DeviceCameraState.Running) deviceCamera.StartCamera();
            StartAttempt();
        }

        private void StartAttempt()
        {
            timer = new CameraQuestionTimer(questions[index].Q.AnswerSign, CameraQuestionTimer.QuizAttempts);
            lastStepTime = -1f;
            messageUntil = 0f;
            recognition?.Reset();
            if (skipButton != null) skipButton.gameObject.SetActive(false);
            if (retryButton != null) retryButton.gameObject.SetActive(true);
            bool ready = recognition != null && recognition.IsReady;
            SetStatus(ready ? "Show your hand to the camera" : RecognitionDiagnostics.UnavailableMessage);
            if (!ready && skipButton != null) skipButton.gameObject.SetActive(true);
        }

        private void Retry()
        {
            if (answered || questions.Count == 0) return;
            if (deviceCamera != null && deviceCamera.PermissionBlocked)
            {
                deviceCamera.StartOrOpenSettings();
                return;
            }
            if (deviceCamera != null && deviceCamera.State != DeviceCameraState.Running) deviceCamera.StartCamera();
            if (timer == null) StartAttempt();
            else { recognition?.Reset(); lastStepTime = -1f; }
            SetStatus("Let's try again. Hold your sign steady");
        }

        protected override void Update()
        {
            base.Update();
            if (lockedBannerUntil > 0f && Time.unscaledTime > lockedBannerUntil) HideLockedBanner();
            if (mode == Mode.Select || (leaveDialog != null && leaveDialog.activeSelf)) return;
            if (answered || timer == null || recognition == null || !recognition.IsReady || deviceCamera == null) return;
            if (deviceCamera.State != DeviceCameraState.Running || !deviceCamera.HasNewFrame) return;

            recognition.Step(deviceCamera.Frame, deviceCamera.FrameInfo);
            float now = Time.unscaledTime;
            float delta = lastStepTime < 0f ? 0f : Mathf.Min(now - lastStepTime, 0.5f);
            lastStepTime = now;
            var r = recognition.LastResult;

            switch (timer.Update(delta, r))
            {
                case CameraQuestionTimer.Event.Accepted:
                    Solved(timer.AcceptedConfidence);
                    return;
                case CameraQuestionTimer.Event.WrongReading:
                    SawtakBeidak.Core.SoundManager.Play(SawtakBeidak.Core.Sfx.Incorrect);
                    SetStatus(Localization.Loc.T("Not quite. You have one more try."));
                    messageUntil = now + 2.5f;
                    break;
                case CameraQuestionTimer.Event.Failed:
                    Missed();
                    return;
                case CameraQuestionTimer.Event.ShowPrompt:
                    timer.KeepTrying();
                    break;
            }
            if (timer.SkipAvailable && skipButton != null && !skipButton.gameObject.activeSelf) skipButton.gameObject.SetActive(true);
            if (now < messageUntil) return;
            SetStatus(r.Status == SignRecognitionStatus.NoHand ? (timer.ShowNoHandTips
                          ? "Keep your whole hand in the frame, in good light"
                          : "Show your hand to the camera")
                      : r.Status == SignRecognitionStatus.Unknown ? "Try again. Sign slowly and clearly"
                      : "Hold your sign steady");
        }

        private void Solved(float confidence)
        {
            answered = true;
            var item = questions[index];
            Session.RecordCorrect();
            if (item.ItemId != null && recognition?.Model != null)
                answers.Add(new GameItemAnswer { ItemId = item.ItemId, ModelKey = recognition.ModelKey, ModelVersion = recognition.Model.Version,
                                                 Label = item.Q.AnswerSign, Confidence = confidence });
            feedback.ShowCorrect("Great job! Sign recognized!");
            ShowWord(item.Q.Word, Theming.ThemeRole.Success);
            EndQuestion();
        }

        private void Missed()
        {
            if (answered || questions.Count == 0) return;
            answered = true;
            var item = questions[index];
            Session.RecordMistake();
            if (item.ItemId != null) answers.Add(new GameItemAnswer { ItemId = item.ItemId, Skipped = true });
            feedback.ShowWrong(Localization.Loc.T("Not quite. The missing letter was {0}.", item.Q.Answer));
            ShowWord(item.Q.Word, Theming.ThemeRole.Accent);
            if (deviceCamera != null) deviceCamera.StopCamera();
            var sima = FindAnyObjectByType<SignSnapshotter>(FindObjectsInactive.Include)?.Sima;
            reveal = Learning.Character.SignRevealView.Show(deviceCamera != null && deviceCamera.Viewport != null ? deviceCamera.Viewport : (RectTransform)transform,
                                                           sima, item.Q.AnswerSign, item.Q.Answer.ToString(), stopRenderingOnHide: true);
            EndQuestion();
        }

        private void HideReveal()
        {
            if (reveal != null) reveal.Hide();
            reveal = null;
        }

        private void Skip()
        {
            if (answered || questions.Count == 0) return;
            answered = true;
            var item = questions[index];
            Session.RecordMistake();
            if (item.ItemId != null) answers.Add(new GameItemAnswer { ItemId = item.ItemId, Skipped = true });
            feedback.ShowWrong("The missing letter was " + item.Q.Answer);
            ShowWord(item.Q.Word, Theming.ThemeRole.Accent);
            EndQuestion();
        }

        private void EndQuestion()
        {
            timer = null;
            SetStatus("");
            if (retryButton != null) retryButton.gameObject.SetActive(false);
            if (skipButton != null) skipButton.gameObject.SetActive(false);
            RefreshHud();
            nextButton.gameObject.SetActive(true);
        }

        private void Next()
        {
            HideReveal();
            if (Session.OutOfHearts) { EndRound(false); return; }
            index++;
            if (index >= questions.Count) EndRound(true);
            else Show();
        }

        private void EndRound(bool completed)
        {
            if (deviceCamera != null) deviceCamera.StopCamera();
            if (mode == Mode.Level && currentLevel != null && answers.Count > 0)
            {
                Finish(completed, "Saving your progress…");
                pendingSave = SaveAsync(currentLevel, new List<GameItemAnswer>(answers));
            }
            else Finish(completed, "Practice round: your progress isn't saved.");
        }

        private async Task SaveAsync(MissingLetterLevelDto level, List<GameItemAnswer> sent)
        {
            var repository = MissingLetterLevelRepository.CreateDefault();
            if (repository == null) { SetResultsNote(level, "You're signed out, so this attempt wasn't saved."); return; }
            var result = await repository.SubmitAsync(level.id, sent);
            if (this == null) return;
            if (!result.Success)
            {
                Debug.LogWarning($"[Missing Letter] Level {level.level} wasn't saved: {result.Error}");
                string code = result.Error?.Message ?? "";
                SetResultsNote(level, code.Contains("level_locked") ? "This level is still locked, so it wasn't saved."
                                    : "Your progress couldn't be saved. Check your connection and play the level again.");
                return;
            }
            var v = result.Value;
            Debug.Log($"[Missing Letter] Level {level.level} saved: {v.status}, {v.correct}/{v.total}" + (v.next_level_unlocked ? ", next level unlocked." : "."));
            if (v.passed)
            {
                level.status = "completed";
                if (levels != null)
                    foreach (var l in levels)
                        if (l.level == level.level) l.status = "completed";
                        else if (l.level == level.level + 1) l.unlocked = true;
            }
            string xp = v.xp_awarded > 0 ? $"  +{v.xp_awarded} XP" : "";
            SetResultsNote(level, !v.passed ? "Progress saved. Lose fewer than 3 hearts to complete this level."
                                 : v.next_level_unlocked ? $"Level complete!{xp} Level {level.level + 1} is now unlocked."
                                 : $"Level complete!{xp} You've finished every level.");
            if (v.achievements != null && v.achievements.Length > 0) Gamification.AchievementCelebration.CheckSoon(1.5f);
        }

        private void SetResultsNote(MissingLetterLevelDto level, string note)
        {
            if (ResultsVisible && currentLevel == level) Results.SetNote(note);
        }

        private void OnCameraState(DeviceCameraState state)
        {
            if (cameraPlaceholder != null) cameraPlaceholder.SetActive(state != DeviceCameraState.Running);
            bool blocked = state == DeviceCameraState.PermissionDenied && deviceCamera != null && deviceCamera.PermissionBlocked;
            SetRetryLabel(blocked ? DeviceCameraController.OpenSettingsLabel : "Try again");
            if (answered || mode == Mode.Select) return;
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
