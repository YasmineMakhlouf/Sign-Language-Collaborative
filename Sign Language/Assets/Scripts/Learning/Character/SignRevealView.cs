using SawtakBeidak.Core;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Learning.Character
{
    public class SignRevealView : MonoBehaviour
    {
        public const string PrefabResource = "UI/SignReveal";

        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform card;
        [SerializeField] private RawImage simaImage;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text answerLabel;
        [SerializeField] private TMP_Text captionLabel;
        [SerializeField, Min(0f)] private float replayPause = 0.7f;

        private SignCharacterController sima;
        private string sign;
        private float replayAt = -1f;
        private bool startedRendering;
        private bool stopRenderingOnHide;

        public bool Demonstrating { get; private set; }

        public static SignRevealView Show(RectTransform area, SignCharacterController sima, string signLabel, string answerText, bool stopRenderingOnHide = false)
        {
            if (area == null) return null;
            var prefab = Resources.Load<SignRevealView>(PrefabResource);
            if (prefab == null)
            {
                Debug.LogWarning("[SignReveal] Resources/" + PrefabResource + " is missing. Run Idak Sawtak > Apply App Update.");
                return null;
            }
            var view = Instantiate(prefab, area, false);
            var rect = (RectTransform)view.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            view.transform.SetAsLastSibling();
            SawtakBeidak.Theming.ThemeManager.ApplyTo(view.gameObject);
            SawtakBeidak.UI.TextScaler.Apply(view.gameObject);
            view.stopRenderingOnHide = stopRenderingOnHide;
            view.Bind(sima, signLabel, answerText);
            return view;
        }

        private void Bind(SignCharacterController character, string signLabel, string answerText)
        {
            sima = character;
            sign = signLabel;
            if (titleLabel != null) titleLabel.text = Loc.T("Here's the correct sign");
            if (answerLabel != null) SawtakBeidak.Games.ArabicText.ApplyAuto(answerLabel, answerText);

            if (sima != null && !sima.IsReady) sima.Build();
            Demonstrating = sima != null && sima.IsReady && sima.HasSign(sign) && sima.Texture != null;
            if (!Demonstrating)
                Debug.LogWarning("[SignReveal] Sima can't demonstrate '" + sign + "': " +
                                 (sima == null ? "no Sima (SignSnapshotter) in this scene"
                                  : !sima.IsReady ? "Sima isn't ready (" + sima.Problem + ")"
                                  : !sima.HasSign(sign) ? "no verified clip for key '" + sign + "' in the Sign Animation Library (expected Letter_" + sign + ".anim)"
                                  : "Sima has no render texture") + ".");
            if (simaImage != null)
            {
                simaImage.gameObject.SetActive(Demonstrating);
                if (Demonstrating) simaImage.texture = sima.Texture;
            }
            if (captionLabel != null)
                captionLabel.text = Loc.T(Demonstrating ? "Watch Sima sign it, then continue" : "The correct answer is shown above.");
            if (Demonstrating)
            {
                sima.SetRendering(true);
                startedRendering = true;
                sima.ShowSign(sign);
                replayAt = Time.unscaledTime + sima.SignLength(sign) + replayPause;
            }
            SawtakBeidak.UI.ScreenReaderBridge.Announce(Loc.T("Here's the correct sign") + ": " + answerText);
            StartCoroutine(UIMotion.Tween(0.3f, t =>
            {
                if (group != null) group.alpha = Ease.OutCubic(t);
                if (card != null) card.localScale = Vector3.one * Mathf.LerpUnclamped(0.92f, 1f, Ease.OutBack(t));
            }));
        }

        private void Update()
        {
            if (!Demonstrating || replayAt < 0f || Time.unscaledTime < replayAt || sima == null) return;
            sima.ShowSign(sign);
            replayAt = Time.unscaledTime + sima.SignLength(sign) + replayPause;
        }

        public void Hide()
        {
            if (sima != null && Demonstrating) sima.StopSign();
            if (sima != null && startedRendering && stopRenderingOnHide) sima.SetRendering(false);
            Demonstrating = false;
            Destroy(gameObject);
        }
    }
}
