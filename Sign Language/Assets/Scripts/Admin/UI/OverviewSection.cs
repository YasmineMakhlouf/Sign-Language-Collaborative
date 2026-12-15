using System.Threading.Tasks;
using UnityEngine;

namespace SawtakBeidak.Admin.UI
{
    public class OverviewSection : AdminSection
    {
        [SerializeField] private AdminChipGroup periodChips;
        [SerializeField] private AdminStatCardView[] cards;
        [SerializeField] private AdminBarChart registrationsChart;
        [SerializeField] private AdminBarChart messagesChart;
        [SerializeField] private AdminTextCardView definitions;

        private int version;

        protected override void OnInitialize()
        {
            periodChips.Changed += _ => Refresh();
            definitions.Set("How these numbers are counted",
                "Active users: signed in, started a lesson or sent a message in the period.\n" +
                "Pending reports: new or under review. Resolved: resolved, actioned or dismissed.\n" +
                "Completed lessons: lesson sessions finished successfully.\n" +
                "Learning activity: lesson sessions started in the period (and XP earned).\n" +
                "All numbers come straight from the database; nothing is estimated.");
        }

        private int Days => int.TryParse(periodChips.Value, out int d) ? d : 30;

        public override void Refresh() => _ = LoadAsync();

        private async Task LoadAsync()
        {
            int v = ++version;
            ShowLoading(true);
            ShowState(null);
            int days = Days;
            var overviewTask = Repo.OverviewAsync(days);
            var regTask = Repo.SeriesAsync("registrations", Mathf.Min(days, 90));
            var msgTask = Repo.SeriesAsync("messages", Mathf.Min(days, 90));
            var o = await overviewTask;
            var reg = await regTask;
            var msg = await msgTask;
            if (this == null || v != version) return;
            ShowLoading(false);
            if (!o.Success)
            {
                ShowState(AdminText.Error(o.Error));
                return;
            }
            var s = o.Value;
            string period = "last " + s.days + " days";
            foreach (var card in cards)
            {
                switch (card.Key)
                {
                    case "total_users": card.Set(s.total_users.ToString(), s.staff + " staff"); break;
                    case "new_users": card.Set(s.new_users.ToString(), period); break;
                    case "active_users": card.Set(s.active_users.ToString(), period); break;
                    case "restricted": card.Set((s.suspended_users + s.banned_users).ToString(), s.suspended_users + " suspended · " + s.banned_users + " banned"); break;
                    case "friendships": card.Set(s.friendships.ToString(), "accepted"); break;
                    case "conversations": card.Set(s.conversations.ToString(), s.active_conversations + " active, " + period); break;
                    case "messages": card.Set(s.messages_total.ToString(), s.messages_period + " in the " + period); break;
                    case "reports_pending": card.Set(s.reports_pending.ToString(), s.reports_period + " submitted, " + period); break;
                    case "reports_resolved": card.Set(s.reports_resolved.ToString(), "all time"); break;
                    case "appeals_pending": card.Set(s.appeals_pending.ToString(), "waiting for a decision"); break;
                    case "lessons_completed": card.Set(s.lessons_completed.ToString(), s.lessons_completed_period + " in the " + period); break;
                    case "learning_activity": card.Set(s.lesson_sessions_period.ToString(), "sessions · " + s.xp_period + " XP, " + period); break;
                }
            }
            if (reg.Success) registrationsChart.SetSeries("New users per day", reg.Value.items, "new users");
            if (msg.Success) messagesChart.SetSeries("Messages per day", msg.Value.items, "messages");
        }
    }
}
