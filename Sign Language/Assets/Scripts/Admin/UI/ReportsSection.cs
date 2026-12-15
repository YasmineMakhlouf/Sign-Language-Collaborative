using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class ReportsSection : AdminSection
    {
        [SerializeField] private AdminChipGroup modeChips;
        [SerializeField] private AdminChipGroup statusChips;
        [SerializeField] private AdminChipGroup kindChips;
        [SerializeField] private AdminChipGroup appealChips;
        [SerializeField] private TMP_InputField searchInput;
        [SerializeField] private RectTransform listRoot;
        [SerializeField] private Button loadMoreButton;
        [SerializeField] private TMP_Text totalLabel;

        private int offset;
        private int version;

        private bool Appeals => modeChips.Value == "appeals";

        protected override void OnInitialize()
        {
            modeChips.Changed += _ => Refresh();
            statusChips.Changed += _ => Refresh();
            kindChips.Changed += _ => Refresh();
            appealChips.Changed += _ => Refresh();
            OnTyping(searchInput, Refresh);
            loadMoreButton.onClick.AddListener(() => _ = LoadAsync(false));
        }

        public override void Refresh() => _ = LoadAsync(true);

        private async Task LoadAsync(bool reset)
        {
            int v = ++version;
            if (reset) offset = 0;
            statusChips.gameObject.SetActive(!Appeals);
            kindChips.gameObject.SetActive(!Appeals);
            searchInput.gameObject.SetActive(!Appeals);
            appealChips.gameObject.SetActive(Appeals);
            ShowLoading(true);
            ShowState(null);

            if (Appeals)
            {
                var appeals = await Repo.ListAppealsAsync(appealChips.Value, offset);
                if (this == null || v != version) return;
                ShowLoading(false);
                if (reset) Clear(listRoot);
                if (!appeals.Success) { ShowState(AdminText.Error(appeals.Error)); return; }
                var items = appeals.Value.items ?? System.Array.Empty<AppealRow>();
                foreach (var a in items)
                {
                    var row = Row(listRoot, (a.user?.Label ?? "?") + "  ·  appeal (" + a.status_at_submission + ")",
                        Preview(a.message, 110) + "\n" + AdminText.Time(a.created_at),
                        a.user != null ? AdminText.AccountStatus(a.user.status) : null, a.status,
                        a.status == "pending" ? AdminDashboardController.WarnColor
                            : a.status == "accepted" ? AdminDashboardController.ActiveColor : AdminDashboardController.NeutralColor,
                        r => AdminActions.DecideAppeal(Dashboard, (AppealRow)r.Tag, Refresh));
                    row.Tag = a;
                }
                Finish(items.Length, appeals.Value.total, "appeal", "No appeals here.");
                return;
            }

            var result = await Repo.ListReportsAsync(statusChips.Value, searchInput.text, kindChips.Value, offset);
            if (this == null || v != version) return;
            ShowLoading(false);
            if (reset) Clear(listRoot);
            if (!result.Success) { ShowState(AdminText.Error(result.Error)); return; }
            var reports = result.Value.items ?? System.Array.Empty<ReportRow>();
            foreach (var r in reports)
            {
                string title = (r.reason_label ?? r.reason) + "  ·  " + r.reported.Label;
                string subtitle = "By " + r.reporter.Label + "  ·  " + AdminText.Time(r.created_at) + "\n" +
                                  (r.is_message ? "Message: \"" + Preview(r.message_preview, 80) + "\"" : Preview(r.details, 90));
                string meta = r.previous_violations + " prior violations" + (r.open_reports_against > 1 ? " · " + r.open_reports_against + " open reports" : "");
                var row = Row(listRoot, title, subtitle, meta, AdminText.ReportStatus(r.status), AdminDashboardController.ReportColor(r.status),
                    x => Dashboard.OpenReport((string)x.Tag));
                row.Tag = r.id;
            }
            Finish(reports.Length, result.Value.total, "report", "No reports match these filters.");
        }

        private void Finish(int count, int total, string noun, string empty)
        {
            offset += count;
            totalLabel.text = total + " " + noun + (total == 1 ? "" : "s");
            loadMoreButton.gameObject.SetActive(offset < total);
            if (offset == 0) ShowState(empty);
        }

        private static string Preview(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "(no description)";
            text = text.Replace('\n', ' ');
            return text.Length > max ? text.Substring(0, max) + "…" : text;
        }
    }
}
