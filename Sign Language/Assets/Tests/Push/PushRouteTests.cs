using System.Collections.Generic;
using NUnit.Framework;

namespace SawtakBeidak.Push.Tests
{
    public class PushRouteTests
    {
        private const string NotificationId = "0b0f7a8e-5d4b-4a43-9b6f-1a2b3c4d5e6f";
        private const string Recipient = "67f208f4-9bea-4485-8c7a-3aa3e01c1ec7";
        private const string Friend = "02ec161a-b5e1-4745-9f51-e9b1ca274fe4";
        private const string Conversation = "abc61372-8a46-482f-81cd-6f65524b58fe";

        private static Dictionary<string, string> Data(params (string key, string value)[] extra)
        {
            var data = new Dictionary<string, string> { ["notification_id"] = NotificationId, ["recipient_id"] = Recipient };
            foreach (var (key, value) in extra) data[key] = value;
            return data;
        }

        [Test]
        public void ChatRouteKeepsConversationAndSender()
        {
            Assert.IsTrue(PushRoute.TryParse(Data(("screen", "chat"), ("conversation_id", Conversation), ("user_id", Friend), ("type", "new_message")), out var route));
            Assert.AreEqual("chat", route.Screen);
            Assert.AreEqual(Conversation, route.ConversationId);
            Assert.AreEqual(Friend, route.UserId);
            Assert.AreEqual("new_message", route.Type);
        }

        [Test]
        public void ChatWithoutValidIdsFallsBackToCommunity()
        {
            Assert.IsTrue(PushRoute.TryParse(Data(("screen", "chat"), ("conversation_id", "../../etc"), ("user_id", Friend)), out var route));
            Assert.AreEqual("community", route.Screen);
            Assert.IsNull(route.ConversationId);
        }

        [Test]
        public void FriendRequestOpensRequestsTab()
        {
            Assert.IsTrue(PushRoute.TryParse(Data(("screen", "community"), ("tab", "requests"), ("user_id", Friend)), out var route));
            Assert.AreEqual("community", route.Screen);
            Assert.AreEqual("requests", route.Tab);
        }

        [Test]
        public void UnknownScreenAndTabAreDropped()
        {
            Assert.IsTrue(PushRoute.TryParse(Data(("screen", "admin"), ("tab", "secret")), out var route));
            Assert.IsNull(route.Screen);
            Assert.IsNull(route.Tab);
        }

        [Test]
        public void MissingOrInvalidIdentifiersAreRejected()
        {
            Assert.IsFalse(PushRoute.TryParse(null, out _));
            Assert.IsFalse(PushRoute.TryParse(new Dictionary<string, string> { ["recipient_id"] = Recipient }, out _));
            Assert.IsFalse(PushRoute.TryParse(new Dictionary<string, string> { ["notification_id"] = NotificationId, ["recipient_id"] = "someone" }, out _));
            Assert.IsFalse(PushRoute.TryParse(new Dictionary<string, string> { ["notification_id"] = "1; drop", ["recipient_id"] = Recipient }, out _));
        }

        [Test]
        public void RouteBelongsOnlyToItsRecipient()
        {
            Assert.IsTrue(PushRoute.TryParse(Data(("screen", "achievements")), out var route));
            Assert.IsTrue(route.BelongsTo(Recipient));
            Assert.IsTrue(route.BelongsTo(Recipient.ToUpperInvariant()));
            Assert.IsFalse(route.BelongsTo(Friend));
            Assert.IsFalse(route.BelongsTo(null));
            Assert.IsFalse(route.BelongsTo(""));
        }

        [Test]
        public void LeaderboardWeekIsClampedToLastOrThisWeek()
        {
            Assert.IsTrue(PushRoute.TryParse(Data(("screen", "leaderboard"), ("week", "-1")), out var last));
            Assert.AreEqual(-1, last.Week);
            Assert.IsTrue(PushRoute.TryParse(Data(("screen", "leaderboard"), ("week", "-40")), out var far));
            Assert.AreEqual(-1, far.Week);
            Assert.IsTrue(PushRoute.TryParse(Data(("screen", "leaderboard"), ("week", "abc")), out var bad));
            Assert.AreEqual(0, bad.Week);
        }
    }
}
