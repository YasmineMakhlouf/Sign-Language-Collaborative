using System;

namespace SawtakBeidak.Notifications
{
    [Serializable]
    public class NotificationItem
    {
        public string id;
        public string type;
        public string category;
        public string title;
        public string body;
        public NotificationData data;
        public bool read;
        public string created_at;
        public NotificationActor actor;
    }

    [Serializable]
    public class NotificationData
    {
        public string screen;
        public string tab;
        public string conversation_id;
        public string user_id;
        public string message_id;
        public string request_id;
        public string code;
        public string icon;
        public string reaction;
        public int xp;
        public int week;
        public int rank;
    }

    [Serializable]
    public class NotificationActor
    {
        public string user_id;
        public string username;
        public string display_name;
        public string avatar_path;
    }

    [Serializable]
    public class NotificationPage
    {
        public bool ok;
        public string error;
        public NotificationItem[] items;
        public bool has_more;
        public int unread;
    }

    [Serializable]
    public class NotificationSummary
    {
        public bool ok;
        public string error;
        public int unread = -1;
    }

    [Serializable]
    public class NotificationPreferences
    {
        public bool ok;
        public string error;
        public bool enabled = true;
        public bool achievements = true;
        public bool friends = true;
        public bool messages = true;
        public bool reactions = true;
        public bool leaderboard = true;
        public bool reminders = true;
        public bool push = true;
    }
}
