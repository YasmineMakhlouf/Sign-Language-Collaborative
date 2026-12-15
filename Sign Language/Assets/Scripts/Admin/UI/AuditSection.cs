using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AuditSection : AdminSection
    {
        [SerializeField] private AdminChipGroup actionChips;
        [SerializeField] private TMP_InputField searchInput;
        [SerializeField] private RectTransform listRoot;
        [SerializeField] private Button loadMoreButton;
        [SerializeField] private TMP_Text totalLabel;

        private int offset;
        private int version;

        protected override void OnInitialize()
        {
            actionChips.Changed += _ => Refresh();
            OnTyping(searchInput, Refresh);
            loadMoreButton.onClick.AddListener(() => _ = LoadAsync(false));
        }

        public override void Refresh()
        {
            if (!Dashboard.IsOwner)
            {
                Clear(listRoot);
                ShowState("The audit log is visible to the owner only.");
                loadMoreButton.gameObject.SetActive(false);
                return;
            }
            _ = LoadAsync(true);
        }

        private async Task LoadAsync(bool reset)
        {
            int v = ++version;
            if (reset) offset = 0;
            ShowLoading(true);
            ShowState(null);
            var result = await Repo.ListAuditAsync(actionChips.Value, searchInput.text, offset);
            if (this == null || v != version) return;
            ShowLoading(false);
            if (reset) Clear(listRoot);
            if (!result.Success) { ShowState(AdminText.Error(result.Error)); return; }
            var items = result.Value.items ?? System.Array.Empty<AuditRow>();
            foreach (var a in items)
            {
                string target = a.target_type + " " + (string.IsNullOrEmpty(a.target_label) ? Short(a.target_id) : "@" + a.target_label);
                var row = Row(listRoot, a.action + "  ·  " + target,
                    "@" + (a.actor ?? Short(a.actor_id)) + " (" + a.actor_role + ")  ·  " + AdminText.Time(a.created_at) +
                    (string.IsNullOrEmpty(a.reason) ? "" : "\n" + a.reason),
                    "#" + a.id, null, Color.clear, x => Details((AuditRow)x.Tag));
                row.Tag = a;
            }
            offset += items.Length;
            totalLabel.text = result.Value.total + " records";
            loadMoreButton.gameObject.SetActive(offset < result.Value.total);
            if (offset == 0) ShowState("No audit records match.");
        }

        private void Details(AuditRow a)
        {
            Dashboard.Dialog.Show(new DialogRequest
            {
                Title = "Audit record #" + a.id,
                Body = "Action: " + a.action + "\nBy: @" + (a.actor ?? "?") + " (" + a.actor_role + "), id " + a.actor_id +
                       "\nTarget: " + a.target_type + " " + a.target_id + (string.IsNullOrEmpty(a.target_label) ? "" : " (@" + a.target_label + ")") +
                       "\nWhen: " + AdminText.Time(a.created_at) +
                       "\nReason / note: " + (string.IsNullOrEmpty(a.reason) ? "(none)" : a.reason) +
                       "\n\nBefore: " + (string.IsNullOrEmpty(a.previous_text) ? "—" : a.previous_text) +
                       "\nAfter: " + (string.IsNullOrEmpty(a.new_text) ? "—" : a.new_text),
                InfoOnly = true,
            });
        }

        private static string Short(string id) => string.IsNullOrEmpty(id) ? "?" : id.Length > 8 ? id.Substring(0, 8) : id;
    }
}
