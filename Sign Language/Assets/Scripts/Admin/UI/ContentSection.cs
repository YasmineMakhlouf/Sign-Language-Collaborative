using System.Threading.Tasks;
using UnityEngine;

namespace SawtakBeidak.Admin.UI
{
    public class ContentSection : AdminSection
    {
        [SerializeField] private RectTransform listRoot;
        [SerializeField] private AdminTextCardView info;

        private int version;

        protected override void OnInitialize()
        {
            info.Set("Content availability", "Unpublished units and lessons disappear from the app for learners. Progress is never deleted. " +
                                             "Hiding a lesson the roadmap depends on can lock later levels, so prefer publishing changes together.");
        }

        public override void Refresh() => _ = LoadAsync();

        private async Task LoadAsync()
        {
            int v = ++version;
            ShowLoading(true);
            ShowState(null);
            var result = await Repo.ListContentAsync();
            if (this == null || v != version) return;
            ShowLoading(false);
            Clear(listRoot);
            if (!result.Success) { ShowState(AdminText.Error(result.Error)); return; }
            var units = result.Value.units ?? System.Array.Empty<UnitAdmin>();
            if (units.Length == 0) ShowState("No units yet.");
            foreach (var u in units)
            {
                int lessons = u.lessons?.Length ?? 0;
                var unitRow = Row(listRoot, "Unit: " + u.title, lessons + " lessons", null,
                    u.is_published ? "Published" : "Hidden", u.is_published ? AdminDashboardController.ActiveColor : AdminDashboardController.NeutralColor,
                    null, Dashboard.IsOwner ? (u.is_published ? "Unpublish" : "Publish") : null,
                    r => Toggle("unit", u.unit_id, u.title, !u.is_published));
                if (u.lessons == null) continue;
                foreach (var l in u.lessons)
                {
                    int decided = l.sessions_completed + l.sessions_failed;
                    string rate = decided == 0 ? "no finished sessions" : Mathf.RoundToInt(100f * l.sessions_completed / decided) + "% of finished sessions passed";
                    Row(listRoot, "   " + l.title + "  (" + l.lesson_type + ")",
                        "   " + l.exercise_count + " exercises · completed by " + l.learners_completed + " learners\n   " + l.sessions + " sessions · " + rate,
                        null, l.is_published ? "Published" : "Hidden",
                        l.is_published ? AdminDashboardController.ActiveColor : AdminDashboardController.NeutralColor,
                        null, Dashboard.IsOwner ? (l.is_published ? "Unpublish" : "Publish") : null,
                        r => Toggle("lesson", l.lesson_id, l.title, !l.is_published));
                }
            }
        }

        private void Toggle(string kind, string id, string title, bool publish)
        {
            Dashboard.Dialog.Show(new DialogRequest
            {
                Title = (publish ? "Publish " : "Unpublish ") + kind + "?",
                Body = "\"" + title + "\" will be " + (publish ? "visible to learners." : "hidden from learners. Their progress is kept."),
                Field1Label = "Reason (kept in the audit log)",
                Field1Placeholder = publish ? "e.g. Lesson ready" : "e.g. Fixing a mistake in the content",
                ConfirmLabel = publish ? "Publish" : "Unpublish",
                Danger = !publish,
                OnConfirm = r =>
                {
                    if (string.IsNullOrWhiteSpace(r.Field1) || r.Field1.Length < 3) return Task.FromResult("Please write a reason.");
                    return Dashboard.Run(Repo.SetPublishedAsync(kind, id, publish, r.Field1), publish ? "Published." : "Unpublished.");
                },
            });
        }
    }
}
