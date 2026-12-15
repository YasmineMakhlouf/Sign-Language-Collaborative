using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class ReportDetailPanel : MonoBehaviour
    {
        [SerializeField] private Button closeButton;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Image statusBadge;
        [SerializeField] private RectTransform contentRoot;
        [SerializeField] private GameObject loadingIndicator;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private FormField noteField;
        [SerializeField] private Button saveNoteButton;
        [SerializeField] private Button reviewButton;
        [SerializeField] private Button dismissButton;
        [SerializeField] private Button resolveButton;
        [SerializeField] private Button actionButton;
        [SerializeField] private Button messageButton;
        [SerializeField] private TMP_Text messageButtonLabel;
        [SerializeField] private Button reporterButton;
        [SerializeField] private Button reportedButton;

        private AdminDashboardController dashboard;
        private string reportId;
        private ReportDetailResult data;
        private int version;

        public bool IsOpen => gameObject.activeSelf;

        public void Initialize(AdminDashboardController owner)
        {
            dashboard = owner;
            closeButton.onClick.AddListener(Close);
            saveNoteButton.onClick.AddListener(() => _ = SaveNoteAsync());
            reviewButton.onClick.AddListener(() => _ = SetStatusAsync("under_review", noteField.TrimmedValue));
            dismissButton.onClick.AddListener(() => Decide("dismissed", "Dismiss report", "Why is this report invalid or not a violation?"));
            resolveButton.onClick.AddListener(() => Decide("resolved", "Resolve report", "What was decided? (no account action)"));
            actionButton.onClick.AddListener(() =>
            {
                if (data?.reported == null || !data.reported.exists) return;
                AdminActions.Moderate(dashboard, data.reported.user_id, data.reported.Label, reportId, data.reported.status, Reload);
            });
            messageButton.onClick.AddListener(MessageAction);
            reporterButton.onClick.AddListener(() => { if (data?.reporter?.exists == true) dashboard.OpenUser(data.reporter.user_id); });
            reportedButton.onClick.AddListener(() => { if (data?.reported?.exists == true) dashboard.OpenUser(data.reported.user_id); });
        }

        public void Show(string id)
        {
            reportId = id;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            noteField.Input.SetTextWithoutNotify(string.Empty);
            Reload();
        }

        public void Close() => gameObject.SetActive(false);

        private void Reload() => _ = LoadAsync();

        private async Task LoadAsync()
        {
            int v = ++version;
            loadingIndicator.SetActive(true);
            errorLabel.text = string.Empty;
            var result = await dashboard.Repository.GetReportAsync(reportId);
            if (this == null || v != version) return;
            loadingIndicator.SetActive(false);
            if (!result.Success)
            {
                errorLabel.text = AdminText.Error(result.Error);
                return;
            }
            data = result.Value;
            Bind();
        }

        private void Bind()
        {
            var r = data.report;
            titleLabel.text = (r.reason_label ?? r.reason) + (string.IsNullOrEmpty(r.message_snapshot) ? " · user report" : " · message report");
            statusLabel.text = AdminText.ReportStatus(r.status);
            statusBadge.color = AdminDashboardController.ReportColor(r.status);
            if (string.IsNullOrEmpty(noteField.Value) && !string.IsNullOrEmpty(r.moderator_notes)) noteField.Input.SetTextWithoutNotify(r.moderator_notes);

            for (int i = contentRoot.childCount - 1; i >= 0; i--) Destroy(contentRoot.GetChild(i).gameObject);

            var info = new StringBuilder();
            info.AppendLine("Submitted: " + AdminText.Time(r.created_at));
            info.AppendLine("Reported by: " + data.reporter.Label);
            info.AppendLine("Reported user: " + data.reported.Label + "  (" + AdminText.AccountStatus(data.reported.status, data.reported.suspended_until) + ")");
            info.AppendLine("Previous violations: " + data.reported.previous_violations + "  ·  reports against them: " + data.reported.reports_against);
            info.Append("Description: " + (string.IsNullOrEmpty(r.details) ? "(none)" : r.details));
            if (!string.IsNullOrEmpty(r.decision)) info.Append("\nDecision: " + r.decision + "  (by @" + (r.reviewed_by ?? "?") + ", " + AdminText.Time(r.reviewed_at) + ")");
            Add("Report", info.ToString());

            if (!string.IsNullOrEmpty(r.message_snapshot))
            {
                string state = !data.message.exists ? "The chat was deleted; this is the copy submitted with the report."
                    : data.message.deleted ? "The sender deleted it for everyone on " + AdminText.Time(data.message.deleted_at) + ". This is the copy submitted with the report."
                    : data.message.hidden ? "Removed from the chat on " + AdminText.Time(data.message.hidden_at) + ": " + data.message.hidden_reason
                    : "Still visible in the chat.";
                Add("Evidence submitted with the report", state +
                    "\nOnly the reported message and the earlier messages the reporter chose to share are visible here.");
                if (data.evidence != null && data.evidence.Length > 0)
                    foreach (var e in data.evidence)
                        Add((e.is_reported_message ? "REPORTED MESSAGE · " : "Context · ") + "@" + (e.sender_username ?? "?") + " · " + AdminText.Time(e.sent_at),
                            e.body, e.is_reported_message);
                else Add("REPORTED MESSAGE · " + AdminText.Time(r.message_created_at), r.message_snapshot, true);
            }

            if (data.recent_actions_against_user != null && data.recent_actions_against_user.Length > 0)
            {
                var sb = new StringBuilder();
                foreach (var a in data.recent_actions_against_user)
                    sb.AppendLine(AdminText.Action(a.action) + " · " + AdminText.Date(a.created_at) + " · " + a.reason);
                Add("Previous actions against " + data.reported.Label, sb.ToString().TrimEnd());
            }

            if (data.history != null && data.history.Length > 0)
            {
                var sb = new StringBuilder();
                foreach (var h in data.history)
                    sb.AppendLine(AdminText.Time(h.created_at) + " · @" + (h.actor ?? "?") + " · " + AdminText.Action(h.action) + ": " + h.reason);
                Add("Decisions on this report", sb.ToString().TrimEnd());
            }

            bool decided = r.status == "resolved" || r.status == "dismissed" || r.status == "actioned" || r.status == "reviewed";
            reviewButton.gameObject.SetActive(r.status == "open" || (decided && dashboard.IsOwner));
            var reviewLabel = reviewButton.GetComponentInChildren<TMP_Text>();
            if (reviewLabel != null) reviewLabel.text = decided ? "Reopen" : "Under review";
            dismissButton.gameObject.SetActive(!decided);
            resolveButton.gameObject.SetActive(!decided);
            actionButton.gameObject.SetActive(data.reported.exists && data.reported.role != "owner" && data.reported.role != "admin");

            bool hasMessage = !string.IsNullOrEmpty(r.message_id) && data.message.exists && !data.message.deleted;
            messageButton.gameObject.SetActive(hasMessage && (!data.message.hidden || dashboard.IsOwner));
            messageButtonLabel.text = data.message.hidden ? "Restore message" : "Remove message";
            reporterButton.gameObject.SetActive(data.reporter.exists);
            reportedButton.gameObject.SetActive(data.reported.exists);
        }

        private void Add(string header, string body, bool highlight = false)
        {
            var card = Instantiate(dashboard.TextCardPrefab, contentRoot);
            Theming.ThemeManager.ApplyTo(card.gameObject);
            card.Set(header, body, highlight);
        }

        private void Decide(string status, string title, string prompt)
        {
            dashboard.Dialog.Show(new DialogRequest
            {
                Title = title,
                Field1Label = prompt,
                Field1Value = noteField.TrimmedValue,
                ConfirmLabel = status == "dismissed" ? "Dismiss" : "Resolve",
                OnConfirm = async res =>
                {
                    if (string.IsNullOrWhiteSpace(res.Field1)) return "Please write a note.";
                    string error = await dashboard.Run(dashboard.Repository.UpdateReportAsync(reportId, status, res.Field1),
                        status == "dismissed" ? "Report dismissed." : "Report resolved.");
                    if (error == null) Reload();
                    return error;
                },
            });
        }

        private async Task SetStatusAsync(string status, string note)
        {
            var result = await dashboard.Repository.UpdateReportAsync(reportId, status, string.IsNullOrEmpty(note) ? null : note);
            if (this == null) return;
            if (!result.Success) dashboard.Toast(AdminText.Error(result.Error), true);
            else
            {
                dashboard.Toast(status == "under_review" ? "Marked as under review." : "Updated.");
                dashboard.DataChanged();
                Reload();
            }
        }

        private async Task SaveNoteAsync()
        {
            string note = noteField.TrimmedValue;
            if (note.Length == 0)
            {
                noteField.SetError("Write a note first.");
                return;
            }
            var result = await dashboard.Repository.NoteReportAsync(reportId, note);
            if (this == null) return;
            if (result.Success) dashboard.Toast("Note saved.");
            else dashboard.Toast(AdminText.Error(result.Error), true);
        }

        private void MessageAction()
        {
            if (data == null) return;
            bool restore = data.message.hidden;
            dashboard.Dialog.Show(new DialogRequest
            {
                Title = restore ? "Restore this message?" : "Remove this message from the chat?",
                Body = restore ? "The original text is put back in the conversation."
                               : "Both participants will see \"Message removed by a moderator\". The original text is kept for review only.",
                Field1Label = "Reason",
                Field1Placeholder = restore ? "Why restore it?" : "Which rule does it break?",
                ConfirmLabel = restore ? "Restore" : "Remove",
                Danger = !restore,
                OnConfirm = async res =>
                {
                    if (string.IsNullOrWhiteSpace(res.Field1) || res.Field1.Length < 3) return "Please write a reason.";
                    string error = await dashboard.Run(restore
                            ? dashboard.Repository.RestoreMessageAsync(reportId, res.Field1)
                            : dashboard.Repository.HideMessageAsync(reportId, res.Field1),
                        restore ? "Message restored." : "Message removed.");
                    if (error == null) Reload();
                    return error;
                },
            });
        }
    }
}
