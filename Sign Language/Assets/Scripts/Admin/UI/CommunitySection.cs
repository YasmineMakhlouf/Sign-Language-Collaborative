using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class CommunitySection : AdminSection
    {
        [SerializeField] private AdminChipGroup modeChips;
        [SerializeField] private TMP_InputField searchInput;
        [SerializeField] private RectTransform listRoot;
        [SerializeField] private Button loadMoreButton;
        [SerializeField] private TMP_Text totalLabel;
        [SerializeField] private AdminTextCardView privacyNote;

        private int offset;
        private int version;

        protected override void OnInitialize()
        {
            modeChips.Changed += _ => Refresh();
            OnTyping(searchInput, Refresh);
            loadMoreButton.onClick.AddListener(() => _ = LoadAsync(false));
            privacyNote.Set("Privacy", "Private conversations stay private. Moderators only see message text that a user " +
                                       "explicitly submitted in a report (the reported message and up to 5 earlier messages they chose to share).");
        }

        public override void Refresh() => _ = LoadAsync(true);

        private async Task LoadAsync(bool reset)
        {
            int v = ++version;
            if (reset) offset = 0;
            ShowLoading(true);
            ShowState(null);
            string mode = modeChips.Value;

            if (mode == "reported")
            {
                var reports = await Repo.ListReportsAsync("all", searchInput.text, "message", offset);
                if (this == null || v != version) return;
                ShowLoading(false);
                if (reset) Clear(listRoot);
                if (!reports.Success) { ShowState(AdminText.Error(reports.Error)); return; }
                var items = reports.Value.items ?? System.Array.Empty<ReportRow>();
                foreach (var r in items)
                {
                    var row = Row(listRoot, "\"" + Short(r.message_preview, 60) + "\"",
                        "Sent by " + r.reported.Label + "  ·  reported by " + r.reporter.Label + "\n" + (r.reason_label ?? r.reason) + "  ·  " + AdminText.Time(r.created_at),
                        r.previous_violations + " prior violations", AdminText.ReportStatus(r.status), AdminDashboardController.ReportColor(r.status),
                        x => Dashboard.OpenReport((string)x.Tag));
                    row.Tag = r.id;
                }
                Finish(items.Length, reports.Value.total, "reported message", "No reported messages.");
                return;
            }

            var result = await Repo.ListConversationsAsync(searchInput.text, mode == "reported_conversations", offset);
            if (this == null || v != version) return;
            ShowLoading(false);
            if (reset) Clear(listRoot);
            if (!result.Success) { ShowState(AdminText.Error(result.Error)); return; }
            var conversations = result.Value.items ?? System.Array.Empty<AdminConversationRow>();
            foreach (var c in conversations)
            {
                var row = Row(listRoot, c.participant_a.Label + "  ↔  " + c.participant_b.Label,
                    "Started " + AdminText.Date(c.created_at) + "  ·  last activity " + AdminText.Time(c.last_message_at) + "\n" +
                    c.message_count + " messages" + (c.hidden_count > 0 ? " · " + c.hidden_count + " removed" : "") +
                    (c.deleted_count > 0 ? " · " + c.deleted_count + " deleted by sender" : ""),
                    "id " + c.conversation_id.Substring(0, 8),
                    c.report_count > 0 ? c.report_count + " reports" : null, AdminDashboardController.DangerColor,
                    x => ShowConversation((AdminConversationRow)x.Tag));
                row.Tag = c;
            }
            Finish(conversations.Length, result.Value.total, "conversation", "No conversations.");
        }

        private void ShowConversation(AdminConversationRow c)
        {
            Dashboard.Dialog.Show(new DialogRequest
            {
                Title = "Conversation " + c.conversation_id.Substring(0, 8),
                Body = "Participants: " + c.participant_a.Label + " (" + AdminText.AccountStatus(c.participant_a.status) + ") and " +
                       c.participant_b.Label + " (" + AdminText.AccountStatus(c.participant_b.status) + ")\n" +
                       "Conversation id: " + c.conversation_id + "\nStarted: " + AdminText.Time(c.created_at) +
                       "\nLast activity: " + AdminText.Time(c.last_message_at) + "\nMessages: " + c.message_count +
                       "  ·  removed by moderators: " + c.hidden_count + "\nReports linked to this conversation: " + c.report_count +
                       "\n\nMessage text is private. To review messages, open the reports in Reports or Reported messages.",
                InfoOnly = true,
            });
        }

        private void Finish(int count, int total, string noun, string empty)
        {
            offset += count;
            totalLabel.text = total + " " + noun + (total == 1 ? "" : "s");
            loadMoreButton.gameObject.SetActive(offset < total);
            if (offset == 0) ShowState(empty);
        }

        private static string Short(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace('\n', ' ');
            return text.Length > max ? text.Substring(0, max) + "…" : text;
        }
    }
}
