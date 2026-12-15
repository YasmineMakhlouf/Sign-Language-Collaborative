using System;
using System.Collections;
using System.Collections.Generic;
using SawtakBeidak.Games;
using SawtakBeidak.Learning.Character;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.SignUniverse.UI
{
    public class NamePlaybackPanel : MonoBehaviour
    {
        [SerializeField] private SignCharacterController sima;
        [SerializeField] private RawImage simaView;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private TMP_Text currentLetter;
        [SerializeField] private TMP_Text noteLabel;
        [SerializeField] private TMP_Text[] stripLetters = new TMP_Text[0];
        [SerializeField] private Button replayButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private Color pendingColor = new Color(1f, 1f, 1f, 0.4f);
        [SerializeField] private Color currentColor = new Color(0.55f, 1f, 1f, 1f);
        [SerializeField] private Color doneColor = new Color(0.82f, 0.72f, 1f, 1f);
        [SerializeField, Tooltip("Pause between two letters (seconds).")] private float gap = 0.35f;
        [SerializeField, Tooltip("How long a letter stays when Sima has no clip for it.")] private float noClipSeconds = 1.2f;

        private readonly List<string> letters = new List<string>();
        private Coroutine playing;

        public event Action Closed;
        public bool IsOpen => gameObject.activeSelf;

        private void Awake()
        {
            if (replayButton != null) replayButton.onClick.AddListener(Replay);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
        }

        public void Show(string displayName, IReadOnlyList<string> letterIds)
        {
            letters.Clear();
            if (letterIds != null) letters.AddRange(letterIds);
            gameObject.SetActive(true);
            if (nameLabel != null) ArabicText.ApplyAuto(nameLabel, displayName ?? string.Empty);
            if (noteLabel != null) ArabicText.Apply(noteLabel, UniverseText.PlaybackNote);
            for (int i = 0; i < stripLetters.Length; i++)
            {
                var label = stripLetters[i];
                if (label == null) continue;
                bool used = i < letters.Count;
                label.gameObject.SetActive(used);
                if (used) { ArabicText.Apply(label, ArabicNameSpeller.ArabicFor(letters[i])); label.color = pendingColor; }
            }
            if (sima != null)
            {
                sima.Build();
                sima.SetRendering(true);
                if (simaView != null) { simaView.texture = sima.Texture != null ? sima.Texture : simaView.texture; simaView.enabled = true; }
            }
            Replay();
        }

        public void Replay()
        {
            if (!gameObject.activeInHierarchy) return;
            if (playing != null) StopCoroutine(playing);
            playing = StartCoroutine(Play());
        }

        public void Close()
        {
            if (playing != null) StopCoroutine(playing);
            playing = null;
            if (sima != null) { sima.StopSign(); sima.SetRendering(false); }
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        private IEnumerator Play()
        {
            for (int i = 0; i < stripLetters.Length; i++)
                if (stripLetters[i] != null && i < letters.Count) stripLetters[i].color = pendingColor;
            for (int i = 0; i < letters.Count; i++)
            {
                string id = letters[i];
                if (currentLetter != null) ArabicText.Apply(currentLetter, ArabicNameSpeller.ArabicFor(id));
                if (i < stripLetters.Length && stripLetters[i] != null) stripLetters[i].color = currentColor;
                bool shown = sima != null && sima.IsReady && sima.ShowSign(id);
                if (noteLabel != null) ArabicText.Apply(noteLabel, shown ? UniverseText.PlaybackNote : UniverseText.NoClip);
                float wait = shown ? Mathf.Max(0.6f, sima.SignLength(id)) : noClipSeconds;
                yield return new WaitForSecondsRealtime(wait);
                if (i < stripLetters.Length && stripLetters[i] != null) stripLetters[i].color = doneColor;
                yield return new WaitForSecondsRealtime(gap);
            }
            if (sima != null) sima.StopSign();
            if (noteLabel != null) ArabicText.Apply(noteLabel, UniverseText.PlaybackNote);
            playing = null;
        }

        private void OnDisable()
        {
            if (playing != null) StopCoroutine(playing);
            playing = null;
            if (sima != null) sima.SetRendering(false);
        }
    }
}
