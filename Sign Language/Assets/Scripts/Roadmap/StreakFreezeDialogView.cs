using System;
using SawtakBeidak.Core;
using SawtakBeidak.Localization;
using SawtakBeidak.Profile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Roadmap
{
    public class StreakFreezeDialogView : MonoBehaviour, IBackHandler
    {
        public const string PrefabResource = "UI/StreakFreezeDialog";

        [SerializeField] private CanvasGroup group;
        [SerializeField] private RectTransform card;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text messageLabel;
        [SerializeField] private TMP_Text gemsLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Button confirmButton;
        [SerializeField] private TMP_Text confirmLabel;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button backdropButton;
        [SerializeField] private GameObject loadingIndicator;

        private MyStatsDto stats;
        private Action<StreakFreezeResult> protectedCallback;
        private bool busy;

        public static StreakFreezeDialogView Show(Transform canvas, MyStatsDto stats, Action<StreakFreezeResult> onProtected)
        {
            var prefab = Resources.Load<StreakFreezeDialogView>(PrefabResource);
            if (prefab == null || canvas == null) return null;
            var view = Instantiate(prefab, canvas, false);
            var rect = (RectTransform)view.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            view.transform.SetAsLastSibling();
            Theming.ThemeManager.ApplyTo(view.gameObject);
            UI.TextScaler.Apply(view.gameObject);
            view.Bind(stats, onProtected);
            return view;
        }

        private void Awake()
        {
            if (confirmButton != null) confirmButton.onClick.AddListener(() => _ = ConfirmAsync());
            if (cancelButton != null) cancelButton.onClick.AddListener(Close);
            if (backdropButton != null) backdropButton.onClick.AddListener(Close);
        }

        private void Bind(MyStatsDto data, Action<StreakFreezeResult> onProtected)
        {
            stats = data;
            protectedCallback = onProtected;
            int cost = Mathf.Max(1, data.freeze_cost);
            if (titleLabel != null) titleLabel.text = Loc.T("Your streak is frozen");
            if (messageLabel != null)
                messageLabel.text = Loc.T("You missed a day. Spend {0} gems to protect your {1}-day streak. If you skip another day, it goes back to 0.",
                                          cost, data.at_risk_streak);
            if (gemsLabel != null) gemsLabel.text = Loc.T("You have {0} gems", data.gems);
            if (confirmLabel != null) confirmLabel.text = Loc.T("Use {0} gems", cost);
            SetStatus(data.can_freeze ? string.Empty : Loc.T("You need {0} gems. Earn gems by unlocking achievements.", cost), !data.can_freeze);
            if (confirmButton != null) confirmButton.interactable = data.can_freeze;
            if (loadingIndicator != null) loadingIndicator.SetActive(false);
            StartCoroutine(UIMotion.Tween(0.25f, t =>
            {
                if (group != null) group.alpha = Ease.OutCubic(t);
                if (card != null) card.localScale = Vector3.one * Mathf.LerpUnclamped(0.9f, 1f, Ease.OutBack(t));
            }));
        }

        private async System.Threading.Tasks.Task ConfirmAsync()
        {
            if (busy || stats == null || !stats.can_freeze) return;
            busy = true;
            if (confirmButton != null) confirmButton.interactable = false;
            if (loadingIndicator != null) loadingIndicator.SetActive(true);
            var result = await MyStatsRepository.UseStreakFreezeAsync(Supabase.SupabaseClient.Shared?.Database);
            if (this == null) return;
            busy = false;
            if (loadingIndicator != null) loadingIndicator.SetActive(false);
            if (result.Success && result.Value.ok)
            {
                SoundManager.Play(Sfx.Correct);
                protectedCallback?.Invoke(result.Value);
                Destroy(gameObject);
                return;
            }
            string code = result.Success ? result.Value.error : result.Error?.Message;
            SetStatus(Loc.T(Problem(code)), true);
            if (confirmButton != null) confirmButton.interactable = code == null || code.Contains("network");
        }

        private static string Problem(string code)
        {
            code = code ?? string.Empty;
            if (code.Contains("not_enough_gems")) return "You don't have enough gems yet.";
            if (code.Contains("streak_safe") || code.Contains("already_protected")) return "Your streak is already safe.";
            if (code.Contains("streak_lost")) return "This streak can't be protected anymore.";
            if (code.Contains("nothing_to_protect")) return "There's no streak to protect.";
            return "Couldn't protect your streak. Check your connection and try again.";
        }

        private void SetStatus(string text, bool error)
        {
            if (statusLabel == null) return;
            statusLabel.text = text;
            statusLabel.color = Theming.ThemeManager.Palette.Get(error ? Theming.ThemeRole.Error : Theming.ThemeRole.TextSecondary);
            statusLabel.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        private void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;
            SceneTransition.MarkBackHandled();
            Close();
        }

        public bool HandleBack()
        {
            Close();
            return true;
        }

        public void Close()
        {
            if (busy) return;
            Destroy(gameObject);
        }
    }
}
