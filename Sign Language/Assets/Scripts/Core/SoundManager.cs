using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SawtakBeidak.Core
{
    [DefaultExecutionOrder(-200)]
    public sealed class SoundManager : MonoBehaviour
    {
        private static SoundManager instance;

        private readonly Dictionary<Sfx, float> lastPlayed = new Dictionary<Sfx, float>();
        private readonly List<RaycastResult> hits = new List<RaycastResult>();
        private SoundLibrary library;
        private AudioSource oneShots;
        private AudioSource answers;
        private Sfx? answerCue;
        private Coroutine answerFade;
        private AudioListener fallbackListener;
        private Selectable pressed;
        private Vector2 pressPosition;
        private int clickFrame = -1;
        private int feedbackFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot() => Ensure();

        public static bool Enabled => AppPreferences.SoundEffectsEnabled;

        public static void Play(Sfx cue)
        {
            if (!Application.isPlaying || !Enabled) return;
            Ensure()?.PlayCue(cue);
        }

        public static void Stop(Sfx cue, float fadeSeconds = 0.15f)
        {
            if (instance != null && instance.answerCue == cue) instance.FadeAnswer(fadeSeconds);
        }

        public static void StopAll()
        {
            if (instance == null) return;
            instance.oneShots.Stop();
            instance.SilenceAnswer();
        }

        private static SoundManager Ensure()
        {
            if (instance != null) return instance;
            if (!Application.isPlaying) return null;
            var go = new GameObject("[SoundManager]");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<SoundManager>();
            return instance;
        }

        private void Awake()
        {
            library = Resources.Load<SoundLibrary>(SoundLibrary.ResourcePath);
            if (library == null) Debug.LogWarning("[Sound] Resources/" + SoundLibrary.ResourcePath + " is missing, so the app is silent.");
            oneShots = NewSource();
            answers = NewSource();
            if (library != null)
                foreach (var entry in library.Entries)
                    if (entry?.clip != null && entry.clip.loadState == AudioDataLoadState.Unloaded) entry.clip.LoadAudioData();
            fallbackListener = gameObject.AddComponent<AudioListener>();
            UpdateListener();
            AppPreferences.SoundEffectsChanged += OnSoundSetting;
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private AudioSource NewSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;
            return source;
        }

        private void OnDestroy()
        {
            AppPreferences.SoundEffectsChanged -= OnSoundSetting;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            if (instance == this) instance = null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => UpdateListener();
        private void OnSceneUnloaded(Scene scene) => StartCoroutine(UpdateListenerNextFrame());

        private IEnumerator UpdateListenerNextFrame()
        {
            yield return null;
            UpdateListener();
        }

        private void UpdateListener()
        {
            if (fallbackListener == null) return;
            bool other = false;
            foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (listener != fallbackListener && listener.isActiveAndEnabled) { other = true; break; }
            fallbackListener.enabled = !other;
        }

        private void OnSoundSetting(bool on)
        {
            if (!on) StopAll();
        }

        private void PlayCue(Sfx cue)
        {
            var entry = library != null ? library.Get(cue) : null;
            if (entry?.clip == null) return;
            float now = Time.unscaledTime;
            if (lastPlayed.TryGetValue(cue, out float last) && now - last < entry.minInterval) return;
            lastPlayed[cue] = now;
            if (cue != Sfx.Click) feedbackFrame = Time.frameCount;
            UpdateListener();

            if (cue == Sfx.Correct || cue == Sfx.Incorrect)
            {
                SilenceAnswer();
                answers.clip = entry.clip;
                answers.volume = entry.volume;
                answers.Play();
                answerCue = cue;
                if (entry.maxSeconds > 0f && entry.clip.length > entry.maxSeconds)
                    answerFade = StartCoroutine(FadeAnswerAfter(entry.maxSeconds, 0.25f));
                return;
            }
            oneShots.PlayOneShot(entry.clip, entry.volume);
        }

        private void FadeAnswer(float seconds)
        {
            if (!answers.isPlaying) return;
            if (answerFade != null) StopCoroutine(answerFade);
            answerFade = StartCoroutine(FadeAnswerAfter(0f, seconds));
        }

        private void SilenceAnswer()
        {
            if (answerFade != null) { StopCoroutine(answerFade); answerFade = null; }
            answers.Stop();
            answerCue = null;
        }

        private IEnumerator FadeAnswerAfter(float delay, float fade)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            float from = answers.volume;
            for (float t = 0f; t < fade; t += Time.unscaledDeltaTime)
            {
                answers.volume = Mathf.Lerp(from, 0f, t / fade);
                yield return null;
            }
            answerFade = null;
            SilenceAnswer();
        }

        private void Update()
        {
            var pointer = Pointer.current;
            var events = EventSystem.current;
            if (pointer == null || events == null) return;
            Vector2 position = pointer.position.ReadValue();
            if (pointer.press.wasPressedThisFrame)
            {
                pressed = Hit(events, position);
                pressPosition = position;
            }
            else if (pointer.press.wasReleasedThisFrame)
            {
                var target = pressed;
                pressed = null;
                if (target == null || !target.IsInteractable() || !target.isActiveAndEnabled) return;
                if ((position - pressPosition).sqrMagnitude > Mathf.Pow(events.pixelDragThreshold * 2f, 2f)) return;
                if (Hit(events, position) != target) return;
                clickFrame = Time.frameCount;
            }
        }

        private void LateUpdate()
        {
            if (clickFrame < 0 || Time.frameCount < clickFrame + 1) return;
            int frame = clickFrame;
            clickFrame = -1;
            if (feedbackFrame >= frame) return;
            Play(Sfx.Click);
        }

        private Selectable Hit(EventSystem events, Vector2 position)
        {
            hits.Clear();
            events.RaycastAll(new PointerEventData(events) { position = position }, hits);
            if (hits.Count == 0 || hits[0].gameObject == null) return null;
            var selectable = hits[0].gameObject.GetComponentInParent<Selectable>();
            return selectable is Button || selectable is Toggle ? selectable : null;
        }
    }
}
