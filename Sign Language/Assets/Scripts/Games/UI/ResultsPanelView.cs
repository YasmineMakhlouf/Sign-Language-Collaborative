using System;
using System.Collections;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class ResultsPanelView : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text subtitleLabel;
        [SerializeField] private TMP_Text scoreLabel;
        [SerializeField] private TMP_Text accuracyLabel;
        [SerializeField] private TMP_Text correctLabel;
        [SerializeField] private TMP_Text mistakesLabel;
        [SerializeField] private TMP_Text noteLabel;
        [SerializeField] private Button replayButton;
        [SerializeField] private Button backButton;

        public event Action ReplayClicked;
        public event Action BackClicked;

        private const float EntranceDuration = 0.26f;
        private const float CountDelay = 0.12f;
        private const float CountDuration = 0.55f;

        private Coroutine entrance;

        private void Awake()
        {
            replayButton.onClick.AddListener(() => ReplayClicked?.Invoke());
            backButton.onClick.AddListener(() => BackClicked?.Invoke());
        }

        public void Show(GameResult result, string correctCaption, string note)
        {
            gameObject.SetActive(true);
            titleLabel.text = !result.Completed ? "Out of hearts!" : result.Accuracy >= 80 ? "Amazing work!" : result.Accuracy >= 50 ? "Nice job!" : "Keep practicing!";
            subtitleLabel.text = result.Title;
            scoreLabel.text = result.Score.ToString();
            accuracyLabel.text = result.Accuracy + "%";
            correctLabel.text = result.Correct.ToString();
            mistakesLabel.text = result.Mistakes.ToString();
            if (correctLabel.transform.parent != null)
            {
                var caption = correctLabel.transform.parent.Find("Caption");
                if (caption != null) caption.GetComponent<TMP_Text>().text = correctCaption;
            }
            noteLabel.text = note;

            if (entrance != null) StopCoroutine(entrance);
            entrance = StartCoroutine(Entrance(result));
        }

        public void SetNote(string note)
        {
            if (noteLabel != null) noteLabel.text = note;
        }

        public void SetButtonLabels(string replay, string back)
        {
            var r = replayButton != null ? replayButton.GetComponentInChildren<TMP_Text>(true) : null;
            if (r != null && replay != null) r.text = replay;
            var b = backButton != null ? backButton.GetComponentInChildren<TMP_Text>(true) : null;
            if (b != null && back != null) b.text = back;
        }

        public void Hide()
        {
            StopEntrance();
            gameObject.SetActive(false);
        }

        private void OnDisable() => StopEntrance();

        private IEnumerator Entrance(GameResult result)
        {
            var group = UIMotion.GroupOf(this);
            var card = transform.Find("Card");

            SetNumbers(0f, result);
            yield return UIMotion.Tween(EntranceDuration, t =>
            {
                group.alpha = Ease.OutCubic(t);
                if (card != null) card.localScale = Vector3.one * Mathf.LerpUnclamped(0.92f, 1f, Ease.OutBack(t, 1.1f));
            });

            for (float waited = 0f; waited < CountDelay; waited += Time.unscaledDeltaTime) yield return null;
            yield return UIMotion.Tween(CountDuration, t => SetNumbers(Ease.OutCubic(t), result));
            entrance = null;
        }

        private void SetNumbers(float progress, GameResult result)
        {
            scoreLabel.text = Mathf.RoundToInt(result.Score * progress).ToString();
            accuracyLabel.text = Mathf.RoundToInt(result.Accuracy * progress) + "%";
            correctLabel.text = Mathf.RoundToInt(result.Correct * progress).ToString();
            mistakesLabel.text = Mathf.RoundToInt(result.Mistakes * progress).ToString();
        }

        private void StopEntrance()
        {
            if (entrance != null) StopCoroutine(entrance);
            entrance = null;
            var group = GetComponent<CanvasGroup>();
            if (group != null) group.alpha = 1f;
            var card = transform.Find("Card");
            if (card != null) card.localScale = Vector3.one;
        }
    }
}
