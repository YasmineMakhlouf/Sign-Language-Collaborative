using System;
using System.Collections.Generic;
using System.Globalization;

namespace SawtakBeidak.Push
{
    public sealed class PushRoute
    {
        private static readonly HashSet<string> KnownScreens =
            new HashSet<string>(StringComparer.Ordinal) { "chat", "community", "profile", "achievements", "leaderboard", "roadmap" };

        public string NotificationId { get; private set; }
        public string RecipientId { get; private set; }
        public string Type { get; private set; }
        public string Screen { get; private set; }
        public string Tab { get; private set; }
        public string ConversationId { get; private set; }
        public string UserId { get; private set; }
        public int Week { get; private set; }

        public static bool TryParse(IReadOnlyDictionary<string, string> data, out PushRoute route)
        {
            route = null;
            if (data == null) return false;
            string notificationId = Uuid(Get(data, "notification_id"));
            string recipientId = Uuid(Get(data, "recipient_id"));
            if (notificationId == null || recipientId == null) return false;

            string screen = Get(data, "screen");
            if (screen == null || !KnownScreens.Contains(screen)) screen = null;
            string conversationId = Uuid(Get(data, "conversation_id"));
            string userId = Uuid(Get(data, "user_id"));
            if (screen == "chat" && (conversationId == null || userId == null)) screen = "community";

            int week = 0;
            if (int.TryParse(Get(data, "week"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed < 0) week = -1;

            string tab = Get(data, "tab");
            route = new PushRoute
            {
                NotificationId = notificationId,
                RecipientId = recipientId,
                Type = Get(data, "type"),
                Screen = screen,
                Tab = tab == "requests" || tab == "friends" ? tab : null,
                ConversationId = conversationId,
                UserId = userId,
                Week = week,
            };
            return true;
        }

        public bool BelongsTo(string userId) =>
            !string.IsNullOrEmpty(userId) && string.Equals(RecipientId, Uuid(userId), StringComparison.Ordinal);

        private static string Get(IReadOnlyDictionary<string, string> data, string key) =>
            data.TryGetValue(key, out string value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

        private static string Uuid(string value) =>
            value != null && Guid.TryParseExact(value, "D", out Guid id) ? id.ToString("D") : null;
    }
}
