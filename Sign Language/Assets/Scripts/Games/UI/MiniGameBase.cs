using System;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public abstract class MiniGameBase : MonoBehaviour
    {
        public const string PracticeNote = "Practice round: XP rewards for games aren't connected yet.";

        [Header("Shell")]
        [SerializeField] private GameId game;
        [SerializeField] private string title;
        [SerializeField] private Button backButton;
        [SerializeField] private GameObject playArea;
        [SerializeField] private UnavailablePanelView unavailable;
        [SerializeField] private ResultsPanelView results;
        [SerializeField] protected FeedbackView feedback;

        [Header("HUD")]
        [SerializeField] private TMP_Text progressLabel;
        [SerializeField] private Image progressFill;
        [SerializeField] private TMP_Text scoreLabel;
        [SerializeField] protected HeartsView hearts;

        protected GameSession Session { get; private set; }
        protected readonly System.Random Random = new System.Random();

        public GameId Game => game;

        public virtual GameAvailability Availability => GameContent.Availability(game);
        public string Title => title;
        public bool IsOpen => gameObject.activeSelf && !closing;

        public event Action Closed;

        private bool closing;

        protected virtual int MaxHearts => GameSession.DefaultHearts;
        protected virtual string CorrectCaption => "Correct";

        protected virtual void Awake()
        {
            backButton.onClick.AddListener(OnBackRequested);
            results.ReplayClicked += Replay;
            results.BackClicked += OnResultsBack;
            unavailable.BackClicked += Close;
        }

        protected virtual void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Core.SceneTransition.MarkBackHandled();
                OnBackRequested();
            }
        }

        public void Open()
        {
            closing = false;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            ThemeManager.ApplyTo(gameObject);
            results.Hide();
            feedback.Hide();

            var availability = Availability;
            if (!availability.Available)
            {
                playArea.SetActive(false);
                hearts.Set(0, 0);
                SetProgress(0, 0);
                if (scoreLabel != null) scoreLabel.text = "0";
                unavailable.Show(availability.Reason);
                return;
            }
            unavailable.Hide();
            playArea.SetActive(true);
            StartRound();
        }

        public void Close()
        {
            if (!IsOpen) return;
            closing = true;
            StopAllCoroutines();
            OnStopped();
            if (Closed != null) Closed.Invoke();
            else gameObject.SetActive(false);
        }

        private void Replay()
        {
            StopAllCoroutines();
            OnStopped();
            results.Hide();
            feedback.Hide();
            ReplayRound();
        }

        protected virtual void OnBackRequested() => Close();

        protected virtual void OnResultsBack() => Close();

        protected virtual void ReplayRound() => StartRound();

        protected bool ResultsVisible => results != null && results.gameObject.activeSelf;

        protected void HideResults() => results.Hide();

        protected ResultsPanelView Results => results;

        protected void SetPlayAreaVisible(bool visible) => playArea.SetActive(visible);

        protected abstract void StartRound();

        protected virtual void OnStopped() { }

        protected void BeginSession()
        {
            Session = new GameSession(MaxHearts);
            RefreshHud();
        }

        protected void RefreshHud()
        {
            if (Session == null) return;
            if (scoreLabel != null) scoreLabel.text = Session.Score.ToString();
            hearts.Set(Session.HeartsLeft, Session.MaxHearts);
        }

        protected void SetProgress(int done, int total)
        {
            if (progressLabel != null) progressLabel.text = total > 0 ? $"{Mathf.Min(done + 1, total)} / {total}" : string.Empty;
            if (progressFill != null) progressFill.fillAmount = total > 0 ? Mathf.Clamp01(done / (float)total) : 0f;
        }

        protected void SetProgressText(string text, float fill)
        {
            if (progressLabel != null) progressLabel.text = text;
            if (progressFill != null) progressFill.fillAmount = Mathf.Clamp01(fill);
        }

        protected void Finish(bool completed) => Finish(completed, PracticeNote);

        protected void Finish(bool completed, string note)
        {
            OnStopped();
            feedback.Hide();
            if (progressFill != null && completed) progressFill.fillAmount = 1f;
            results.Show(new GameResult(title, Session, completed), CorrectCaption, note);
            ThemeManager.ApplyTo(results.gameObject);
        }

        /// <summary>
        /// Accent color as "#RRGGBB" for TMP rich-text tags (follows the theme). The "#" is required: without it TMP
        /// doesn't recognize &lt;color=…&gt; and prints the tag as text (this showed as random letters and digits
        /// in the Missing Letter word).
        /// </summary>
        protected static string AccentHex() => "#" + ColorUtility.ToHtmlStringRGB(ThemeManager.Palette.Get(ThemeRole.Accent));
    }
}
