using SawtakBeidak.Core;
using UnityEngine;

namespace SawtakBeidak.Notifications
{
    public static class NotificationRouter
    {
        public static void Open(NotificationItem item)
        {
            var data = item?.data;
            string screen = data?.screen;
            switch (screen)
            {
                case "chat":
                    CommunityNavigation.Request(CommunityNavigation.Target.Chat, data.conversation_id, data.user_id, data.message_id);
                    Go(SceneNames.Community);
                    break;
                case "community":
                    CommunityNavigation.Request(CommunityNavigation.Target.Discover, null, data.user_id, null);
                    Go(SceneNames.Community);
                    break;
                case "profile":
                    CommunityNavigation.Request(string.IsNullOrEmpty(data.user_id) ? CommunityNavigation.Target.Discover : CommunityNavigation.Target.Profile,
                        null, data.user_id, null);
                    Go(SceneNames.Community);
                    break;
                case "achievements":
                    Go(SceneNames.Progress);
                    break;
                case "leaderboard":
                    LeaderboardNavigation.RequestedWeek = data.week < 0 ? -1 : 0;
                    Push(SceneNames.Leaderboard);
                    break;
                case "roadmap":
                    Go(SceneNames.Roadmap);
                    break;
                case "admin":
                    Push(SceneNames.AdminDashboard);
                    break;
                case "account":
                    Push(SceneNames.AccountNotice);
                    break;
            }
        }

        private static void Go(string scene)
        {
            if (Application.CanStreamedLevelBeLoaded(scene)) SceneTransition.LoadScene(scene);
        }

        private static void Push(string scene)
        {
            if (Application.CanStreamedLevelBeLoaded(scene)) SceneTransition.Push(scene);
        }
    }

    public static class CommunityNavigation
    {
        public enum Target { None, Chat, Discover, Profile }

        public static Target PendingTarget { get; private set; }
        public static string ConversationId { get; private set; }
        public static string UserId { get; private set; }
        public static string MessageId { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Clear();

        public static void Request(Target target, string conversationId, string userId, string messageId)
        {
            PendingTarget = target;
            ConversationId = conversationId;
            UserId = userId;
            MessageId = messageId;
        }

        public static bool TryConsume(out Target target, out string conversationId, out string userId, out string messageId)
        {
            target = PendingTarget;
            conversationId = ConversationId;
            userId = UserId;
            messageId = MessageId;
            Clear();
            return target != Target.None;
        }

        private static void Clear()
        {
            PendingTarget = Target.None;
            ConversationId = UserId = MessageId = null;
        }
    }

    public static class LeaderboardNavigation
    {
        public static int RequestedWeek;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => RequestedWeek = 0;
    }
}
