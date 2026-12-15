using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using SawtakBeidak.Games;
using SawtakBeidak.Learning.CameraInput;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Learning.Quiz;
using SawtakBeidak.Learning.Recognition;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.SignUniverse.UI
{
    public class NameSubmissionPanel : MonoBehaviour
    {
        [Header("Pages")]
        [SerializeField] private GameObject inputPage;
        [SerializeField] private GameObject signingPage;
        [SerializeField] private GameObject savingPage;
        [SerializeField] private GameObject successPage;
        [SerializeField] private Button closeButton;

        [Header("Labels that change for a guest (Apply Sign Universe connects them)")]
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text introLabel;
        [SerializeField] private TMP_Text successMessage;
        [SerializeField] private TMP_Text seeNameLabel;

        [Header("1. Name")]
        [SerializeField] private ArabicInputMirror nameInput;
        [SerializeField] private TMP_Text lettersPreview;
        [SerializeField] private TMP_Text issueLabel;
        [SerializeField] private Button suggestionButton;
        [SerializeField] private TMP_Text suggestionLabel;
        [SerializeField] private Toggle publicToggle;
        [SerializeField] private Button startButton;
        [SerializeField] private GameObject startBusy;

        [Header("2. Signing")]
        [SerializeField] private DeviceCameraController deviceCamera;
        [SerializeField] private GameObject cameraPlaceholder;
        [SerializeField] private TMP_Text progressLabel;
        [SerializeField] private TMP_Text letterLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private TMP_Text[] stripLetters = new TMP_Text[0];
        [SerializeField] private GameObject verifiedBadge;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button showLetterButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private NamePlaybackPanel letterDemo;

        [Header("2. Signing: Sima on the same page (Apply Sign Universe connects these)")]
        [SerializeField] private SignCharacterController sima;
        [SerializeField] private RawImage simaView;
        [SerializeField] private Button replayButton;

        [Header("4. Success")]
        [SerializeField] private TMP_Text successName;
        [SerializeField] private RectTransform successGlow;
        [SerializeField] private Button seeNameButton;

        [Header("Colours")]
        [SerializeField] private Color pendingColor = new Color(1f, 1f, 1f, 0.4f);
        [SerializeField] private Color currentColor = new Color(0.55f, 1f, 1f, 1f);
        [SerializeField] private Color doneColor = new Color(0.62f, 1f, 0.72f, 1f);
        [SerializeField] private Color issueColor = new Color(1f, 0.62f, 0.7f, 1f);

        public event Action<UniverseItem> Completed;
        public event Action<UniverseItem> GuestCompleted;
        public event Action Closed;
        public bool IsOpen => gameObject.activeSelf;

        private SignUniverseRepository repository;
        private string suggestion;
        private UniverseStartResult attempt;
        private readonly List<LetterEvidence> evidence = new List<LetterEvidence>();
        private int index;
        private SignRecognitionSession recognition;
        private CameraQuestionTimer timer;
        private float lastStep = -1f, messageUntil;
        private bool accepted, busy;
        private bool needsRelease;
        private UniverseItem saved;
        private bool guestMode;
        private string guestEditingId;
        private Coroutine advance, glow;
        private bool simaRendering;

        private bool SimaOnPage => sima != null && simaView != null;

        private void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (startButton != null) startButton.onClick.AddListener(() => _ = StartAsync());
            if (suggestionButton != null) suggestionButton.onClick.AddListener(UseSuggestion);
            if (retryButton != null) retryButton.onClick.AddListener(RetryLetter);
            if (showLetterButton != null) showLetterButton.onClick.AddListener(ShowLetter);
            if (replayButton != null) replayButton.onClick.AddListener(ReplayLetter);
            if (cancelButton != null) cancelButton.onClick.AddListener(BackToName);
            if (seeNameButton != null) seeNameButton.onClick.AddListener(FinishAndClose);
            if (nameInput != null) nameInput.Input.onValueChanged.AddListener(_ => Validate());
            if (deviceCamera != null) deviceCamera.StateChanged += OnCameraState;
        }

        public void Open(SignUniverseRepository repo, string currentName, bool isPublic)
        {
            guestMode = false;
            guestEditingId = null;
            OpenInternal(repo, currentName, isPublic);
        }

        public void OpenGuest(SignUniverseRepository repo, string editingId, string currentName)
        {
            guestMode = true;
            guestEditingId = string.IsNullOrEmpty(editingId) ? null : editingId;
            OpenInternal(repo, currentName, true);
        }

        private void OpenInternal(SignUniverseRepository repo, string currentName, bool isPublic)
        {
            repository = repo;
            saved = null;
            SetArabic(titleLabel, guestMode ? UniverseText.GuestSubmitTitle : UniverseText.SubmitTitle);
            SetArabic(introLabel, guestMode ? UniverseText.GuestSubmitIntro : UniverseText.SubmitIntro);
            SetArabic(successMessage, guestMode ? UniverseText.GuestSuccess : UniverseText.Success);
            SetArabic(seeNameLabel, guestMode ? UniverseText.SeeGuestName : UniverseText.SeeMyName);
            if (publicToggle != null) publicToggle.gameObject.SetActive(!guestMode);
            gameObject.SetActive(true);
            ShowPage(inputPage);
            if (nameInput != null) nameInput.SetText(currentName ?? string.Empty);
            if (publicToggle != null) publicToggle.isOn = isPublic;
            SetBusy(false);
            Validate();
        }

        public void Close()
        {
            StopSigning();
            if (letterDemo != null && letterDemo.IsOpen) letterDemo.Close();
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        public bool HandleBack()
        {
            if (!IsOpen) return false;
            if (letterDemo != null && letterDemo.IsOpen) letterDemo.Close();
            else if (signingPage != null && signingPage.activeSelf) BackToName();
            else if (savingPage != null && savingPage.activeSelf) {  }
            else if (successPage != null && successPage.activeSelf) FinishAndClose();
            else Close();
            return true;
        }

        private NameSpelling Validate()
        {
            var spelling = ArabicNameSpeller.Spell(nameInput != null ? nameInput.Input.text : string.Empty);
            bool typedSomething = nameInput != null && !string.IsNullOrWhiteSpace(nameInput.Input.text);
            suggestion = spelling.Issue == NameIssue.UnsupportedLetters ? spelling.Suggestion : null;
            if (issueLabel != null)
            {
                issueLabel.color = issueColor;
                string message = spelling.Ok || !typedSomething ? string.Empty
                    : UniverseText.NameIssueMessage(spelling.Issue, spelling.Unsupported, suggestion != null);
                ArabicText.Apply(issueLabel, message);
                issueLabel.gameObject.SetActive(message.Length > 0);
            }
            if (suggestionButton != null)
            {
                suggestionButton.gameObject.SetActive(suggestion != null);
                if (suggestion != null && suggestionLabel != null) ArabicText.Apply(suggestionLabel, UniverseText.UseSuggestion(suggestion));
            }
            if (lettersPreview != null)
            {
                string preview = spelling.Ok ? UniverseText.LettersToSign + " " + JoinLetters(spelling.Letters) : string.Empty;
                ArabicText.Apply(lettersPreview, preview);
                lettersPreview.gameObject.SetActive(preview.Length > 0);
            }
            if (startButton != null) startButton.interactable = spelling.Ok && !busy;
            return spelling;
        }

        private void UseSuggestion()
        {
            if (suggestion == null || nameInput == null) return;
            nameInput.SetText(suggestion);
            Validate();
        }

        private async System.Threading.Tasks.Task StartAsync()
        {
            if (busy || repository == null) return;
            var spelling = Validate();
            if (!spelling.Ok) return;
            SetBusy(true);
            var result = guestMode
                ? await repository.GuestStartAsync(spelling.Name, guestEditingId)
                : await repository.StartAsync(spelling.Name, publicToggle == null || publicToggle.isOn);
            if (this == null) return;
            SetBusy(false);
            if (!result.Success) { ShowIssue(UniverseText.Error(result.Error)); return; }
            var start = result.Value;
            if (!start.ok)
            {
                var issue = ArabicNameSpeller.FromServerCode(start.error);
                suggestion = issue == NameIssue.UnsupportedLetters && !string.IsNullOrEmpty(start.suggestion) ? start.suggestion : null;
                ShowIssue(issue != NameIssue.None
                    ? UniverseText.NameIssueMessage(issue, start.unsupported, suggestion != null)
                    : UniverseText.Error(new Supabase.SupabaseError(Supabase.SupabaseErrorKind.InvalidInput, 200, start.error, start.error)));
                if (suggestionButton != null)
                {
                    suggestionButton.gameObject.SetActive(suggestion != null);
                    if (suggestion != null && suggestionLabel != null) ArabicText.Apply(suggestionLabel, UniverseText.UseSuggestion(suggestion));
                }
                return;
            }
            if (start.letters == null || start.letters.Length == 0) { ShowIssue(UniverseText.Error(null)); return; }
            attempt = start;
            BeginSigning();
        }

        private void ShowIssue(string message)
        {
            if (issueLabel == null) return;
            issueLabel.color = issueColor;
            ArabicText.Apply(issueLabel, message);
            issueLabel.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        private void SetBusy(bool on)
        {
            busy = on;
            if (startBusy != null) startBusy.SetActive(on);
            if (startButton != null) startButton.interactable = !on;
        }

        private void BeginSigning()
        {
            evidence.Clear();
            index = 0;
            ShowPage(signingPage);
            for (int i = 0; i < stripLetters.Length; i++)
            {
                var label = stripLetters[i];
                if (label == null) continue;
                bool used = i < attempt.letters.Length;
                label.gameObject.SetActive(used);
                if (used) { ArabicText.Apply(label, ArabicNameSpeller.ArabicFor(attempt.letters[i])); label.color = pendingColor; }
            }
            string key = string.IsNullOrEmpty(attempt.model_key) ? RecognitionModelKeys.Alphabet : attempt.model_key;
            if (recognition == null) recognition = SignRecognitionSession.Create(key);
            else if (recognition.ModelKey != key) recognition.SwitchModel(key);
            if (recognition == null || !recognition.IsReady) Debug.LogWarning("[Sign Universe] Recognition unavailable: " + recognition?.Problem);
            if (deviceCamera != null && deviceCamera.State != DeviceCameraState.Running) deviceCamera.StartCamera();
            StartSima();
            ShowLetterToSign();
        }

        private void StartSima()
        {
            if (!SimaOnPage) return;
            if (showLetterButton != null) showLetterButton.gameObject.SetActive(false);
            if (replayButton != null) replayButton.gameObject.SetActive(true);
            sima.Build();
            sima.SetRendering(true);
            simaRendering = true;
            if (sima.Texture != null) simaView.texture = sima.Texture;
            simaView.enabled = simaView.texture != null;
        }

        private void StopSima()
        {
            if (!simaRendering || sima == null) return;
            simaRendering = false;
            sima.StopSign();
            sima.SetRendering(false);
        }

        private bool DemonstrateCurrentLetter()
        {
            if (!SimaOnPage || attempt == null || index >= attempt.letters.Length) return false;
            return sima.IsReady && sima.ShowSign(attempt.letters[index]);
        }

        private void ReplayLetter()
        {
            if (attempt == null || signingPage == null || !signingPage.activeSelf) return;
            if (!DemonstrateCurrentLetter()) ShowTimedStatus(UniverseText.NoClip, 2.5f);
        }

        private void ShowTimedStatus(string text, float seconds)
        {
            SetStatus(text);
            messageUntil = Time.unscaledTime + seconds;
        }

        private void ShowLetterToSign()
        {
            accepted = false;
            if (verifiedBadge != null) verifiedBadge.SetActive(false);
            string id = attempt.letters[index];
            if (progressLabel != null) ArabicText.Apply(progressLabel, UniverseText.LetterProgress(index + 1, attempt.letters.Length));
            if (letterLabel != null) ArabicText.Apply(letterLabel, ArabicNameSpeller.ArabicFor(id));
            for (int i = 0; i < stripLetters.Length && i < attempt.letters.Length; i++)
                if (stripLetters[i] != null) stripLetters[i].color = i < index ? doneColor : i == index ? currentColor : pendingColor;
            StartAttempt();
            if (SimaOnPage)
            {
                bool shown = DemonstrateCurrentLetter();
                bool cameraOk = recognition != null && recognition.IsReady && CameraMessage() == null;
                if (cameraOk) ShowTimedStatus(shown ? UniverseText.WatchAndCopy : UniverseText.NoClip, 2.5f);
            }
        }

        private void StartAttempt()
        {
            timer = new CameraQuestionTimer(attempt.letters[index]);
            needsRelease = index > 0 && evidence.Count == index && attempt.letters[index - 1] == attempt.letters[index];
            lastStep = -1f;
            messageUntil = 0f;
            recognition?.Reset();
            bool ready = recognition != null && recognition.IsReady;
            SetStatus(!ready ? UniverseText.RecognitionUnavailable : CameraMessage() ?? UniverseText.ShowHand);
        }

        private void RetryLetter()
        {
            if (attempt == null || accepted) return;
            if (deviceCamera != null && deviceCamera.PermissionBlocked)
            {
                deviceCamera.StartOrOpenSettings();
                return;
            }
            if (deviceCamera != null && deviceCamera.State != DeviceCameraState.Running) deviceCamera.StartCamera();
            StartAttempt();
            SetStatus(UniverseText.TryAgainNow);
            messageUntil = Time.unscaledTime + 2f;
        }

        private void ShowLetter()
        {
            if (attempt == null || letterDemo == null) return;
            string id = attempt.letters[index];
            letterDemo.Show(ArabicNameSpeller.ArabicFor(id), new[] { id });
        }

        private void BackToName()
        {
            StopSigning();
            attempt = null;
            ShowPage(inputPage);
            Validate();
        }

        private void Update()
        {
            if (attempt == null || accepted || timer == null || signingPage == null || !signingPage.activeSelf) return;
            if (letterDemo != null && letterDemo.IsOpen) return;
            if (recognition == null || !recognition.IsReady || deviceCamera == null) return;
            if (deviceCamera.State != DeviceCameraState.Running || !deviceCamera.HasNewFrame) return;

            recognition.Step(deviceCamera.Frame, deviceCamera.FrameInfo);
            float now = Time.unscaledTime;
            float delta = lastStep < 0f ? 0f : Mathf.Min(now - lastStep, 0.5f);
            lastStep = now;
            var r = recognition.LastResult;
            if (needsRelease)
            {
                if (r.Status == SignRecognitionStatus.Recognized && r.Label == attempt.letters[index])
                {
                    SetStatus(UniverseText.SameLetterAgain);
                    return;
                }
                needsRelease = false;
            }
            switch (timer.Update(delta, r))
            {
                case CameraQuestionTimer.Event.Accepted:
                    Accept(timer.AcceptedConfidence);
                    return;
                case CameraQuestionTimer.Event.WrongReading:
                    SetStatus(UniverseText.DifferentSign);
                    messageUntil = now + 2.5f;
                    break;
                case CameraQuestionTimer.Event.ShowPrompt:
                    timer.KeepTrying();
                    break;
            }
            if (now < messageUntil) return;
            SetStatus(r.Status == SignRecognitionStatus.NoHand ? (timer.ShowNoHandTips ? UniverseText.ShowWholeHand : UniverseText.ShowHand)
                      : r.Status == SignRecognitionStatus.Unknown ? UniverseText.SignClearly
                      : UniverseText.HoldSteady);
        }

        private void Accept(float confidence)
        {
            accepted = true;
            string id = attempt.letters[index];
            var model = recognition.Model;
            evidence.Add(new LetterEvidence(index, id, recognition.ModelKey, model != null ? model.Version : attempt.model_version, confidence));
            if (verifiedBadge != null) verifiedBadge.SetActive(true);
            SetStatus(UniverseText.Verified);
            if (index < stripLetters.Length && stripLetters[index] != null) stripLetters[index].color = doneColor;
            if (advance != null) StopCoroutine(advance);
            advance = StartCoroutine(AdvanceSoon());
        }

        private IEnumerator AdvanceSoon()
        {
            yield return new WaitForSecondsRealtime(0.9f);
            advance = null;
            index++;
            if (index < attempt.letters.Length) ShowLetterToSign();
            else _ = SubmitAsync();
        }

        private void OnCameraState(DeviceCameraState state)
        {
            if (cameraPlaceholder != null) cameraPlaceholder.SetActive(state != DeviceCameraState.Running);
            var retryLabel = retryButton != null ? retryButton.GetComponentInChildren<TMP_Text>(true) : null;
            if (retryLabel != null)
                ArabicText.Apply(retryLabel, state == DeviceCameraState.PermissionDenied && deviceCamera.PermissionBlocked
                    ? UniverseText.OpenSettings : UniverseText.Retry);
            string message = CameraMessage();
            if (message != null && signingPage != null && signingPage.activeSelf) SetStatus(message);
        }

        private string CameraMessage()
        {
            if (deviceCamera == null) return UniverseText.CameraMissing;
            switch (deviceCamera.State)
            {
                case DeviceCameraState.RequestingPermission:
                case DeviceCameraState.Starting: return UniverseText.CameraStarting;
                case DeviceCameraState.PermissionDenied: return deviceCamera.PermissionBlocked ? UniverseText.CameraBlocked : UniverseText.CameraDenied;
                case DeviceCameraState.NoCamera: return UniverseText.CameraMissing;
                case DeviceCameraState.Failed: return UniverseText.CameraFailed;
                default: return null;
            }
        }

        private void SetStatus(string text)
        {
            if (statusLabel != null) ArabicText.Apply(statusLabel, text ?? string.Empty);
        }

        private void StopSigning()
        {
            if (advance != null) { StopCoroutine(advance); advance = null; }
            StopSima();
            timer = null;
            if (deviceCamera != null) deviceCamera.StopCamera();
            recognition?.Dispose();
            recognition = null;
        }

        private async System.Threading.Tasks.Task SubmitAsync()
        {
            StopSigning();
            ShowPage(savingPage);
            var result = guestMode
                ? await repository.GuestSubmitAsync(attempt.attempt_id, evidence)
                : await repository.SubmitAsync(attempt.attempt_id, evidence);
            if (this == null) return;
            if (!result.Success || result.Value.entry == null || result.Value.entry.IsEmpty)
            {
                attempt = null;
                ShowPage(inputPage);
                Validate();
                ShowIssue(UniverseText.Error(result.Success ? null : result.Error));
                return;
            }
            saved = result.Value.entry;
            attempt = null;
            ShowPage(successPage);
            if (successName != null) ArabicText.ApplyAuto(successName, saved.name);
            if (glow != null) StopCoroutine(glow);
            glow = StartCoroutine(Pulse());
        }

        private IEnumerator Pulse()
        {
            if (successGlow == null) yield break;
            float t = 0f;
            while (successPage != null && successPage.activeSelf)
            {
                t += Time.unscaledDeltaTime;
                float intro = Mathf.Clamp01(t / 0.6f);
                float s = Mathf.Lerp(0.4f, 1f, 1f - Mathf.Pow(1f - intro, 3f)) * (1f + 0.06f * Mathf.Sin(t * 3f));
                successGlow.localScale = new Vector3(s, s, 1f);
                successGlow.localRotation = Quaternion.Euler(0f, 0f, t * 20f);
                yield return null;
            }
        }

        private void FinishAndClose()
        {
            var entry = saved;
            saved = null;
            if (glow != null) { StopCoroutine(glow); glow = null; }
            gameObject.SetActive(false);
            if (entry != null)
            {
                if (guestMode) GuestCompleted?.Invoke(entry);
                else Completed?.Invoke(entry);
            }
            Closed?.Invoke();
        }

        private static void SetArabic(TMP_Text label, string text)
        {
            if (label == null) return;
            var arabic = label.GetComponent<ArabicLabel>();
            if (arabic != null) arabic.SetText(text);
            else ArabicText.Apply(label, text);
        }

        private void ShowPage(GameObject page)
        {
            foreach (var p in new[] { inputPage, signingPage, savingPage, successPage })
                if (p != null) p.SetActive(p == page);
            if (closeButton != null) closeButton.gameObject.SetActive(page == inputPage);
        }

        private void OnDisable() => StopSigning();

        private void OnDestroy()
        {
            if (deviceCamera != null) deviceCamera.StateChanged -= OnCameraState;
        }

        private static string JoinLetters(IReadOnlyList<string> ids)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) sb.Append(" - ");
                sb.Append(ArabicNameSpeller.ArabicFor(ids[i]));
            }
            return sb.ToString();
        }
    }
}
