using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class SettingsSection : AdminSection
    {
        [SerializeField] private RectTransform cardsRoot;
        [SerializeField] private RectTransform categoriesRoot;
        [SerializeField] private Button newCategoryButton;

        private int version;

        protected override void OnInitialize()
        {
            newCategoryButton.onClick.AddListener(() => EditCategory(null));
        }

        public override void Refresh() => _ = LoadAsync();

        private async Task LoadAsync()
        {
            int v = ++version;
            ShowLoading(true);
            ShowState(null);
            var settingsTask = Repo.SettingsAsync();
            var categoriesTask = Repo.ListCategoriesAsync();
            var s = await settingsTask;
            var c = await categoriesTask;
            if (this == null || v != version) return;
            ShowLoading(false);
            Clear(cardsRoot);
            Clear(categoriesRoot);
            if (!s.Success) { ShowState(AdminText.Error(s.Error)); return; }

            var st = s.Value;
            Card(cardsRoot, "Owner account",
                "Username: @" + (st.owner?.username ?? "?") + "\nUser id: " + st.owner?.user_id +
                (string.IsNullOrEmpty(st.owner?.email) ? "" : "\nEmail: " + st.owner.email) +
                "\nRegistered: " + AdminText.Time(st.owner?.created_at) +
                "\nYour role: " + AdminText.Role(st.my_role) +
                "\nAuthorization uses this account's user id and its role in the database, never the email address.");

            var roles = new StringBuilder();
            foreach (var r in st.roles ?? System.Array.Empty<RoleInfo>())
                roles.AppendLine(AdminText.Role(r.role) + " (" + r.count + "): " + r.description);
            Card(cardsRoot, "Roles", roles.ToString().TrimEnd());

            var x = st.restrictions ?? new RestrictionInfo();
            Card(cardsRoot, "Account restrictions",
                "Suspended now: " + x.suspended + "\nBanned: " + x.banned + "\nPending appeals: " + x.pending_appeals +
                "\nSuspended and banned users can only see their status, read warnings and send an appeal. " +
                "The database refuses Community, lesson progress and profile changes for them.");

            Card(cardsRoot, "Community rules", Bullets(st.rules));
            Card(cardsRoot, "Limits and safeguards", Bullets(st.limits));

            if (!c.Success) { ShowState(AdminText.Error(c.Error)); return; }
            foreach (var cat in c.Value.items ?? System.Array.Empty<CategoryRow>())
            {
                var row = Row(categoriesRoot, cat.label + "  (" + cat.key + ")", cat.description + "\n" + cat.report_count + " reports so far",
                    null, cat.is_active ? "Active" : "Inactive",
                    cat.is_active ? AdminDashboardController.ActiveColor : AdminDashboardController.NeutralColor,
                    null, Dashboard.IsOwner ? "Edit" : null, r => EditCategory((CategoryRow)r.Tag));
                row.Tag = cat;
            }
            newCategoryButton.gameObject.SetActive(Dashboard.IsOwner);
        }

        private static string Bullets(string[] lines)
        {
            var sb = new StringBuilder();
            foreach (var line in lines ?? System.Array.Empty<string>()) sb.AppendLine("• " + line);
            return sb.ToString().TrimEnd();
        }

        private void EditCategory(CategoryRow existing)
        {
            bool create = existing == null;
            Dashboard.Dialog.Show(new DialogRequest
            {
                Title = create ? "New report category" : "Edit category: " + existing.key,
                Body = create ? "The key can't be changed later. Categories are never deleted; deactivate one to hide it from the report form."
                              : "Old reports keep this category. Inactive categories disappear from the report form.",
                Field1Label = create ? "Key (lowercase, e.g. cheating)" : null,
                Field1Placeholder = "cheating",
                Field2Label = "Label shown to users",
                Field2Value = existing?.label,
                Field3Label = "Description",
                Field3Value = existing?.description,
                ToggleLabel = "Active (shown in the report form)",
                ToggleValue = existing?.is_active ?? true,
                ConfirmLabel = "Save",
                OnConfirm = r =>
                {
                    string key = create ? r.Field1 : existing.key;
                    return Dashboard.Run(Repo.SaveCategoryAsync(key, r.Field2, r.Field3, r.Toggle), "Category saved.");
                },
            });
        }
    }
}
