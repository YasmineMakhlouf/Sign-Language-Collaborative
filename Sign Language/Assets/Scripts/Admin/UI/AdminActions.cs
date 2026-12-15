using System;
using System.Threading.Tasks;

namespace SawtakBeidak.Admin.UI
{
    public static class AdminActions
    {
        public const int WarnOnly = 0;
        public const int Ban = -1;
        public const int Lift = -2;

        public static void Moderate(AdminDashboardController d, string userId, string userLabel, string reportId, Action done) =>
            Moderate(d, userId, userLabel, reportId, null, done);

        public static void Moderate(AdminDashboardController d, string userId, string userLabel, string reportId, string currentStatus, Action done)
        {
            bool restricted = currentStatus == "suspended" || currentStatus == "banned";
            bool canLift = restricted && (currentStatus != "banned" || d.IsOwner);
            var list = new System.Collections.Generic.List<(string, int)>();
            if (canLift) list.Add((currentStatus == "banned" ? "Lift ban" : "Remove suspension", Lift));
            list.Add(("Warning", WarnOnly));
            if (currentStatus != "banned")
            {
                list.AddRange(new[] { ("1 day", 24), ("3 days", 72), ("7 days", 168), ("30 days", 720) });
                if (d.IsOwner) list.Add(("1 year", 8760));
            }
            if (d.IsOwner && currentStatus != "banned") list.Add(("Ban", Ban));
            var options = list.ToArray();
            d.Dialog.Show(new DialogRequest
            {
                Title = "Take action: " + userLabel,
                Body = (restricted ? AdminText.AccountStatus(currentStatus, null) + ". " +
                                     (canLift ? "Choose \"" + options[0].Item1 + "\" to give full access back now, with or without an appeal. " : "")
                                   : string.Empty) +
                       "Choose a warning, a temporary suspension or a permanent ban. The user sees the reason. " +
                       "Suspended and banned users can't use Community, lessons or profile editing, and may appeal.",
                Options = options,
                DefaultOption = canLift ? Lift : WarnOnly,
                Field1Label = "Reason (shown to the user, kept in the history)",
                Field1Placeholder = "e.g. Insulting another learner in chat",
                ConfirmLabel = "Apply",
                Danger = true,
                OnConfirm = async r =>
                {
                    if (string.IsNullOrWhiteSpace(r.Field1) || r.Field1.Length < 3) return "Please write a reason.";
                    int option = r.Option ?? WarnOnly;
                    string action = option == Lift ? "reactivate" : option == WarnOnly ? "warn" : option == Ban ? "ban" : "suspend";
                    int? hours = option > 0 ? option : (int?)null;
                    string error = await d.Run(d.Repository.ModerateAsync(userId, action, r.Field1, hours, reportId),
                        action == "reactivate" ? "Restriction removed; the account is active again." :
                        action == "warn" ? "Warning sent." : action == "ban" ? "Account banned." : "Account suspended.");
                    if (error == null) done?.Invoke();
                    return error;
                },
            });
        }

        public static void Reactivate(AdminDashboardController d, string userId, string userLabel, Action done)
        {
            d.Dialog.Show(new DialogRequest
            {
                Title = "Reactivate " + userLabel + "?",
                Body = "Ends the suspension or ban now. The account gets full access again.",
                Field1Label = "Reason",
                Field1Placeholder = "e.g. Suspension served / decided on appeal",
                ConfirmLabel = "Reactivate",
                OnConfirm = async r =>
                {
                    if (string.IsNullOrWhiteSpace(r.Field1) || r.Field1.Length < 3) return "Please write a reason.";
                    string error = await d.Run(d.Repository.ModerateAsync(userId, "reactivate", r.Field1, null, null), "Account reactivated.");
                    if (error == null) done?.Invoke();
                    return error;
                },
            });
        }

        public static void Delete(AdminDashboardController d, string userId, string username, Action done)
        {
            string expected = string.IsNullOrEmpty(username) ? userId : username;
            d.Dialog.Show(new DialogRequest
            {
                Title = "Delete this account permanently?",
                Body = "This removes the account, its progress, friendships and chats. It can't be undone.\n" +
                       "Reports, their evidence and the moderation history are kept.\n\nType  " + expected + "  to confirm.",
                Field1Label = "Reason",
                Field1Placeholder = "Why is this account being deleted?",
                Field2Label = "Confirmation",
                Field2Placeholder = expected,
                ConfirmLabel = "Delete forever",
                Danger = true,
                OnConfirm = async r =>
                {
                    if (string.IsNullOrWhiteSpace(r.Field1) || r.Field1.Length < 3) return "Please write a reason.";
                    if (r.Field2 != expected) return "Type the username exactly to confirm.";
                    string error = await d.Run(d.Repository.DeleteUserAsync(userId, r.Field2, r.Field1), "Account deleted.");
                    if (error == null) done?.Invoke();
                    return error;
                },
            });
        }

        public static void DecideAppeal(AdminDashboardController d, AppealRow appeal, Action done)
        {
            var original = appeal.original_action;
            string body = "From " + appeal.user?.Label + " (" + appeal.status_at_submission + ")  ·  " + AdminText.Time(appeal.created_at) +
                          "\n\n\"" + appeal.message + "\"" +
                          (original != null && !string.IsNullOrEmpty(original.action)
                              ? "\n\nOriginal action: " + AdminText.Action(original.action) + " by @" + (original.actor ?? "?") + " on " +
                                AdminText.Time(original.created_at) + (string.IsNullOrEmpty(original.expires_at) ? "" : ", until " + AdminText.Time(original.expires_at)) +
                                "\nReason: " + original.reason
                              : string.Empty);
            if (appeal.status != "pending")
            {
                d.Dialog.Show(new DialogRequest { Title = "Appeal " + appeal.status, Body = body + "\n\nDecision: " + appeal.decision_note, InfoOnly = true });
                return;
            }
            d.Dialog.Show(new DialogRequest
            {
                Title = "Appeal from " + appeal.user?.Label,
                Body = body,
                Options = new[] { ("Accept: restore access", 1), ("Reject", 0) },
                Field1Label = "Decision note (shown to the user)",
                Field1Placeholder = "Explain the decision",
                ConfirmLabel = "Record decision",
                OnConfirm = async r =>
                {
                    if (string.IsNullOrWhiteSpace(r.Field1) || r.Field1.Length < 3) return "Please write a decision note.";
                    bool accept = r.Option == 1;
                    string error = await d.Run(d.Repository.DecideAppealAsync(appeal.id, accept, r.Field1),
                        accept ? "Appeal accepted; access restored." : "Appeal rejected.");
                    if (error == null) done?.Invoke();
                    return error;
                },
            });
        }
    }
}
