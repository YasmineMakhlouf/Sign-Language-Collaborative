using System.Threading.Tasks;
using UnityEngine;

namespace SawtakBeidak.Admin.UI
{
    public class AnalyticsSection : AdminSection
    {
        [SerializeField] private AdminChipGroup periodChips;
        [SerializeField] private AdminBarChart activeChart;
        [SerializeField] private AdminBarChart registrationsChart;
        [SerializeField] private AdminBarChart lessonsChart;
        [SerializeField] private AdminBarChart messagesChart;
        [SerializeField] private AdminBarChart reportsChart;
        [SerializeField] private RectTransform categoriesRoot;
        [SerializeField] private RectTransform unitsRoot;
        [SerializeField] private AdminTextCardView quizCard;
        [SerializeField] private AdminTextCardView definitions;

        private int version;

        protected override void OnInitialize()
        {
            periodChips.Changed += _ => Refresh();
            definitions.Set("Definitions",
                "Daily active users: started a lesson or sent a message that day (UTC).\n" +
                "Lessons completed: lesson sessions finished successfully that day.\n" +
                "Quiz pass rate: passed ÷ (passed + failed) quiz attempts in the period.\n" +
                "Unit progress: learners who completed every published lesson of the unit ÷ learners who started it.\n" +
                "Report categories: reports submitted in the period, by reason.");
        }

        private int Days => int.TryParse(periodChips.Value, out int d) ? d : 30;

        public override void Refresh() => _ = LoadAsync();

        private async Task LoadAsync()
        {
            int v = ++version;
            ShowLoading(true);
            ShowState(null);
            int days = Mathf.Clamp(Days, 7, 90);
            var active = Repo.SeriesAsync("active_users", days);
            var reg = Repo.SeriesAsync("registrations", days);
            var lessons = Repo.SeriesAsync("lessons_completed", days);
            var messages = Repo.SeriesAsync("messages", days);
            var reports = Repo.SeriesAsync("reports", days);
            var analytics = Repo.AnalyticsAsync(days);
            await Task.WhenAll(active, reg, lessons, messages, reports, analytics);
            if (this == null || v != version) return;
            ShowLoading(false);
            if (!analytics.Result.Success) { ShowState(AdminText.Error(analytics.Result.Error)); return; }

            if (active.Result.Success) activeChart.SetSeries("Daily active users", active.Result.Value.items, "user-days");
            if (reg.Result.Success) registrationsChart.SetSeries("New users", reg.Result.Value.items, "new users");
            if (lessons.Result.Success) lessonsChart.SetSeries("Lessons completed", lessons.Result.Value.items, "lessons");
            if (messages.Result.Success) messagesChart.SetSeries("Messages sent", messages.Result.Value.items, "messages");
            if (reports.Result.Success) reportsChart.SetSeries("Reports submitted", reports.Result.Value.items, "reports");

            var a = analytics.Result.Value;
            Clear(categoriesRoot);
            int maxCategory = 1;
            foreach (var c in a.report_categories ?? System.Array.Empty<KeyCount>()) maxCategory = Mathf.Max(maxCategory, c.count);
            foreach (var c in a.report_categories ?? System.Array.Empty<KeyCount>())
                Spawn(Dashboard.MeterPrefab, categoriesRoot).Set(c.label ?? c.key, c.count.ToString(), (float)c.count / maxCategory);

            Clear(unitsRoot);
            foreach (var u in a.units ?? System.Array.Empty<UnitStats>())
            {
                float rate = u.learners_started == 0 ? 0f : (float)u.learners_finished / u.learners_started;
                Spawn(Dashboard.MeterPrefab, unitsRoot).Set(u.title + (u.is_published ? "" : " (hidden)"),
                    u.learners_finished + " / " + u.learners_started + " learners", rate);
            }

            var q = a.quiz ?? new QuizStats();
            quizCard.Set("Quizzes, last " + days + " days",
                q.attempts == 0 ? "No finished quiz attempts in this period."
                    : $"Finished attempts: {q.attempts}\nPassed: {q.passed}  ·  Failed: {q.failed}\nPass rate: {q.pass_rate:0.#}%");
        }
    }
}
