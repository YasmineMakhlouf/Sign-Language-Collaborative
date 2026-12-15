using System;
using System.Collections.Generic;
using SawtakBeidak.Learning;
using SawtakBeidak.Learning.Character;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.ProgressPage
{
    public class MistakeReviewPanel : MonoBehaviour
    {
        [Header("Sima")]
        [SerializeField] private SignCharacterController character;
        [SerializeField] private CharacterOrbitCamera orbit;
        [SerializeField] private RawImage characterImage;
        [SerializeField] private RectTransform characterCard;
        [SerializeField] private TMP_Text characterHint;

        [Header("Text")]
        [SerializeField] private TMP_Text signLabel;
        [SerializeField] private TMP_Text contextLabel;
        [SerializeField] private TMP_Text answerLabel;
        [SerializeField] private TMP_Text noteLabel;

        [Header("Matching (one button per wrongly matched sign)")]
        [SerializeField] private GameObject pairRow;
        [SerializeField] private Button[] pairButtons = new Button[0];
        [SerializeField] private TMP_Text[] pairLabels = new TMP_Text[0];
        [SerializeField] private Image[] pairFaces = new Image[0];

        [Header("Buttons")]
        [SerializeField] private Button closeButton;
        [SerializeField] private Button replayButton;
        [SerializeField] private Button resetViewButton;
        [SerializeField] private Button fullscreenButton;
        [SerializeField] private TMP_Text fullscreenLabel;
        [SerializeField] private GameObject[] hiddenInFullscreen = new GameObject[0];
        [SerializeField] private RectTransform fullscreenArea;

        public event Action<ReviewMistakeDto> RetryRequested;

        public bool IsOpen => gameObject.activeSelf;
        public bool IsFullscreen => fullscreen;

        private ReviewMistakeDto mistake;
        private int pair;
        private string demoSign;
        private bool fullscreen;
        private bool characterReady;
        private Transform cardParent;
        private int cardSibling;
        private Vector2 cardAnchorMin, cardAnchorMax, cardOffsetMin, cardOffsetMax;
        private float replayAt = -1f;

        private void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(() => HandleBack());
            if (replayButton != null) replayButton.onClick.AddListener(RequestRetry);
            if (resetViewButton != null) resetViewButton.onClick.AddListener(() => { if (orbit != null) orbit.ResetView(); });
            if (fullscreenButton != null) fullscreenButton.onClick.AddListener(ToggleFullscreen);
            for (int i = 0; i < pairButtons.Length; i++)
            {
                int index = i;
                if (pairButtons[i] != null) pairButtons[i].onClick.AddListener(() => SelectPair(index));
            }
            if (characterCard != null)
            {
                cardParent = characterCard.parent;
                cardSibling = characterCard.GetSiblingIndex();
                cardAnchorMin = characterCard.anchorMin;
                cardAnchorMax = characterCard.anchorMax;
                cardOffsetMin = characterCard.offsetMin;
                cardOffsetMax = characterCard.offsetMax;
            }
        }

        public void Open(ReviewMistakeDto item)
        {
            mistake = item;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            SetFullscreen(false);
            if (!characterReady && character != null)
            {
                characterReady = character.Build();
                if (characterReady && characterImage != null) characterImage.texture = character.Texture;
            }
            if (character != null) character.SetRendering(true);
            BindPairs();
            SelectPair(0);
        }

        public void Close()
        {
            if (!gameObject.activeSelf) return;
            SetFullscreen(false);
            if (character != null)
            {
                character.StopSign();
                character.SetRendering(false);
            }
            replayAt = -1f;
            gameObject.SetActive(false);
        }

        public bool HandleBack()
        {
            if (!gameObject.activeSelf) return false;
            if (fullscreen) SetFullscreen(false);
            else Close();
            return true;
        }

        private void BindPairs()
        {
            var pairs = mistake?.summary?.wrong_pairs ?? new WrongPairDto[0];
            bool show = mistake?.summary != null && mistake.summary.IsMatching && pairs.Length > 1;
            if (pairRow != null) pairRow.SetActive(show);
            for (int i = 0; i < pairButtons.Length; i++)
            {
                bool used = show && i < pairs.Length;
                if (pairButtons[i] != null) pairButtons[i].gameObject.SetActive(used);
                if (used && i < pairLabels.Length && pairLabels[i] != null) pairLabels[i].text = SignName(pairs[i].item);
            }
        }

        private void SelectPair(int index)
        {
            pair = index;
            var summary = mistake?.summary ?? new AnswerSummaryDto();
            var palette = Theming.ThemeManager.Palette;
            for (int i = 0; i < pairFaces.Length; i++)
                if (pairFaces[i] != null) pairFaces[i].color = palette.Get(i == index ? Theming.ThemeRole.Completed : Theming.ThemeRole.Pill);

            demoSign = LearningDetailsMath.DemoSign(summary, index);
            if (signLabel != null) signLabel.text = demoSign != null ? SignName(demoSign) : Loc.T("Mistake to review");
            if (contextLabel != null) contextLabel.text = Context(mistake);
            if (answerLabel != null) answerLabel.text = Explain(summary, index);
            if (noteLabel != null)
                noteLabel.text = mistake != null && !mistake.IsActive
                    ? Loc.T("You fixed this one in a later quiz.")
                    : Loc.T("Tap Try Again and answer this question correctly to clear it. Watching Sima doesn't clear it.");
            Play();
        }

        private void Play()
        {
            replayAt = -1f;
            bool shown = demoSign != null && characterReady && character != null && character.ShowSign(demoSign);
            if (orbit != null) orbit.ResetView(instant: true);
            if (characterHint != null)
                characterHint.text = shown ? Loc.T("Drag to turn · pinch or scroll to zoom")
                    : demoSign == null ? Loc.T("This mistake has no single sign to show.")
                    : Loc.T("Sima can't show this sign yet.");
            if (replayButton != null) replayButton.interactable = CanRetry(mistake);
            if (shown) replayAt = Time.unscaledTime + character.SignLength(demoSign) + 0.8f;
        }

        public static bool CanRetry(ReviewMistakeDto item) =>
            item != null && item.IsActive && !string.IsNullOrEmpty(item.exercise_id) && !string.IsNullOrEmpty(item.lesson_id);

        private void RequestRetry()
        {
            if (!CanRetry(mistake) || RetryRequested == null) return;
            if (replayButton != null) replayButton.interactable = false;
            RetryRequested(mistake);
        }

        private void Replay()
        {
            if (demoSign == null || character == null || !characterReady) return;
            character.ShowSign(demoSign);
            replayAt = Time.unscaledTime + character.SignLength(demoSign) + 0.8f;
        }

        private void Update()
        {
            if (replayAt > 0f && Time.unscaledTime >= replayAt + 1.6f) Replay();
        }

        private void ToggleFullscreen() => SetFullscreen(!fullscreen);

        private void SetFullscreen(bool on)
        {
            if (characterCard == null || fullscreen == on) { fullscreen = on && characterCard != null; UpdateFullscreenLabel(); return; }
            fullscreen = on;
            foreach (var go in hiddenInFullscreen) if (go != null) go.SetActive(!on);
            if (on && fullscreenArea != null)
            {
                characterCard.SetParent(fullscreenArea, false);
                characterCard.anchorMin = Vector2.zero;
                characterCard.anchorMax = Vector2.one;
                characterCard.offsetMin = Vector2.zero;
                characterCard.offsetMax = Vector2.zero;
            }
            else
            {
                characterCard.SetParent(cardParent, false);
                characterCard.SetSiblingIndex(cardSibling);
                characterCard.anchorMin = cardAnchorMin;
                characterCard.anchorMax = cardAnchorMax;
                characterCard.offsetMin = cardOffsetMin;
                characterCard.offsetMax = cardOffsetMax;
            }
            if (fullscreenArea != null) fullscreenArea.gameObject.SetActive(on);
            UpdateFullscreenLabel();
        }

        private void UpdateFullscreenLabel()
        {
            if (fullscreenLabel != null) fullscreenLabel.text = Loc.T(fullscreen ? "Exit full screen" : "Full screen");
        }

        public static string SignName(string label)
        {
            if (string.IsNullOrEmpty(label)) return string.Empty;
            return Loc.T(LetterCatalog.Display(label));
        }

        private static string Context(ReviewMistakeDto item)
        {
            if (item == null) return string.Empty;
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(item.unit_title)) parts.Add(Loc.T(item.unit_title));
            if (!string.IsNullOrEmpty(item.lesson_title)) parts.Add(Loc.T(item.lesson_title));
            if (item.wrong_count > 1) parts.Add(Loc.T("Missed {0} times", item.wrong_count));
            return string.Join("  ·  ", parts);
        }

        public static string Explain(AnswerSummaryDto summary, int pairIndex)
        {
            if (summary == null) return string.Empty;
            if (summary.IsCamera)
            {
                string target = SignName(summary.expected_label);
                if (summary.skipped || string.IsNullOrEmpty(summary.chosen_text))
                    return Loc.T("You were asked to sign {0} and skipped it.", target);
                return Loc.T("You were asked to sign {0}; the camera saw {1}.", target, SignName(summary.chosen_text));
            }
            if (summary.IsMatching)
            {
                var pairs = summary.wrong_pairs ?? new WrongPairDto[0];
                if (pairs.Length == 0) return Loc.T("One of the pairs in this matching question was wrong.");
                var p = pairs[Math.Max(0, Math.Min(pairIndex, pairs.Length - 1))];
                return Loc.T("You matched {0} with the sign for {1}. Sima shows the correct sign for {0}.", SignName(p.item), SignName(p.chosen_sign));
            }
            string correct = SignName(summary.correct_text);
            string chosen = string.IsNullOrEmpty(summary.chosen_text) ? null : SignName(summary.chosen_text);
            if (summary.IsSignChoice)
                return chosen != null
                    ? Loc.T("You picked the sign for {0}. The correct sign is {1}.", chosen, correct)
                    : Loc.T("The correct sign is {0}.", correct);
            return chosen != null
                ? Loc.T("Sima signed {0}. You answered {1}.", correct, chosen)
                : Loc.T("Sima signed {0}.", correct);
        }

        private void OnDisable()
        {
            if (character != null) character.StopSign();
        }
    }
}
