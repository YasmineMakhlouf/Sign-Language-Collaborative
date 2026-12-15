using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Localization;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AccountNoticeController : MonoBehaviour, IBackHandler
    {
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text messageLabel;
        [SerializeField] private RectTransform warningsRoot;
        [SerializeField] private AdminTextCardView cardPrefab;
        [SerializeField] private GameObject appealSection;
        [SerializeField] private FormField appealField;
        [SerializeField] private Button submitAppealButton;
        [SerializeField] private TMP_Text appealStatusLabel;
        [SerializeField] private Button acknowledgeButton;
        [SerializeField] private Button continueButton;
        [SerializeField] private Button refreshButton;
        [SerializeField] private GameObject logoutButton;
        [SerializeField] private GameObject loadingIndicator;

        private AdminRepository repository;
        private AccountStatusResult status;

        private void Awake()
        {
            acknowledgeButton.onClick.AddListener(() => _ = AcknowledgeAsync());
            submitAppealButton.onClick.AddListener(() => _ = AppealAsync());
            continueButton.onClick.AddListener(GoHome);
            refreshButton.onClick.AddListener(() => _ = LoadAsync());
        }

        private async void Start()
        {
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;
            repository = AdminRepository.CreateDefault();
            await LoadAsync();
        }

        public bool HandleBack()
        {
            if (status == null || status.IsRestricted) return true;
            GoHome();
            return true;
        }

        private void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;
            if (SceneTransition.BackHandledThisFrame || SceneTransition.IsLoading) return;
            SceneTransition.MarkBackHandled();
            HandleBack();
        }

        private void GoHome()
        {
            if (SceneTransition.CanPop) SceneTransition.Pop();
            else SceneTransition.LoadScene(SceneNames.Roadmap);
        }

        private async Task LoadAsync()
        {
            if (repository == null) return;
            loadingIndicator.SetActive(true);
            var result = await repository.GetMyAccountStatusAsync();
            if (this == null) return;
            loadingIndicator.SetActive(false);
            if (!result.Success)
            {
                titleLabel.text = "Couldn't check your account";
                messageLabel.text = "Check your connection and try again.";
                return;
            }
            status = result.Value;
            Bind();
        }

        private void Bind()
        {
            for (int i = warningsRoot.childCount - 1; i >= 0; i--) Destroy(warningsRoot.GetChild(i).gameObject);
            bool restricted = status.IsRestricted;

            string appealLine = status.state == "appealed" ? "\n\n" + Loc.T("Appeal sent: the owner will review it.")
                              : status.state == "rejected" ? "\n\n" + Loc.T("Your appeal was rejected.") : string.Empty;
            if (status.status == "banned")
            {
                titleLabel.text = Loc.T("Your account is banned");
                messageLabel.text = Loc.T("You can't use Idak Sawtak with this account because it broke the Community rules.") +
                                    "\n\n" + Loc.T("Reason: {0}", status.reason) + appealLine;
            }
            else if (status.status == "suspended")
            {
                titleLabel.text = Loc.T("Your account is suspended");
                messageLabel.text = Loc.T("Until {0}.", AdminText.Time(status.suspended_until)) + "\n\n" + Loc.T("Reason: {0}", status.reason) +
                                    "\n\n" + Loc.T("You can use the app again when the suspension ends.") + appealLine;
            }
            else if (status.WasRestored)
            {
                bool approved = status.state == "approved" || status.restored.action == "appeal_accepted";
                titleLabel.text = Loc.T(approved ? "Your appeal was accepted" : "Your account is active again");
                messageLabel.text = Loc.T(approved ? "The owner accepted your appeal and lifted the restriction." : "The owner removed the restriction on your account.") +
                                    (string.IsNullOrEmpty(status.restored.reason) ? string.Empty : "\n\n" + Loc.T("Note: {0}", status.restored.reason)) +
                                    "\n\n" + Loc.T("You can use the whole app again.");
            }
            else if (status.HasWarnings)
            {
                titleLabel.text = "You received a warning";
                messageLabel.text = "Please read it and keep the Community friendly and safe. Repeated problems can lead to a suspension.";
            }
            else
            {
                titleLabel.text = "Your account is active";
                messageLabel.text = "Everything is fine. You can continue learning.";
            }

            foreach (var w in status.warnings ?? System.Array.Empty<WarningItem>())
            {
                var card = Instantiate(cardPrefab, warningsRoot);
                Theming.ThemeManager.ApplyTo(card.gameObject);
                card.Set("Warning · " + AdminText.Time(w.created_at), w.reason, true);
            }

            appealSection.SetActive(restricted);
            appealField.gameObject.SetActive(restricted && status.can_appeal);
            submitAppealButton.gameObject.SetActive(restricted && status.can_appeal);
            var last = status.last_appeal;
            appealStatusLabel.text = status.pending_appeal ? "Your appeal was sent. We'll review it soon."
                : last != null && last.status == "rejected" ? "Your last appeal was rejected: " + last.decision_note
                : restricted && !status.can_appeal ? "You can't send another appeal right now."
                : restricted ? "Think this is a mistake? Explain what happened (20-1000 characters)." : string.Empty;

            acknowledgeButton.gameObject.SetActive(!restricted && status.NeedsNotice);
            continueButton.gameObject.SetActive(!restricted && !status.NeedsNotice);
            logoutButton.SetActive(restricted);
        }

        private async Task AcknowledgeAsync()
        {
            acknowledgeButton.interactable = false;
            var result = await repository.AcknowledgeWarningsAsync();
            if (this == null) return;
            acknowledgeButton.interactable = true;
            if (result.Success) GoHome();
        }

        private async Task AppealAsync()
        {
            string text = appealField.TrimmedValue;
            if (text.Length < 20)
            {
                appealField.SetError("Please write at least 20 characters.");
                return;
            }
            submitAppealButton.interactable = false;
            var result = await repository.SubmitAppealAsync(text);
            if (this == null) return;
            submitAppealButton.interactable = true;
            if (!result.Success)
            {
                appealField.SetError(result.Error.Code == "appeal_pending" ? "You already have an appeal waiting." :
                                     result.Error.Code == "rate_limited" ? "You've sent too many appeals recently." : AdminText.Error(result.Error));
                return;
            }
            appealField.Input.SetTextWithoutNotify(string.Empty);
            await LoadAsync();
        }
    }
}
