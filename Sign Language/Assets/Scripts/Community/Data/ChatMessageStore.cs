using System;
using System.Collections.Generic;

namespace SawtakBeidak.Community
{
    public enum MessageStatus
    {
        Sending,
        Sent,
        Failed,
    }

    public sealed class ChatEntry
    {
        public string Id;
        public string ClientId;
        public string SenderId;
        public string Body;
        public DateTimeOffset CreatedAt;
        public MessageStatus Status;
        public bool Hidden;
        public bool Deleted;
        public string ReplyToId;
        public ReplyPreviewDto ReplyPreview;
        public ReactionDto[] Reactions = Array.Empty<ReactionDto>();
        public DateTimeOffset UpdatedAt;

        public bool HasReply => !string.IsNullOrEmpty(ReplyToId) || (ReplyPreview != null && !string.IsNullOrEmpty(ReplyPreview.id));
        public bool HasReactions => Reactions != null && Reactions.Length > 0 && !Deleted && !Hidden;

        public string ReactionOf(string userId)
        {
            if (Reactions == null || userId == null) return null;
            foreach (var reaction in Reactions)
                if (reaction != null && reaction.u != null && Array.IndexOf(reaction.u, userId) >= 0) return reaction.r;
            return null;
        }

        internal void CopyServerFields(ChatMessageDto dto)
        {
            ReplyToId = string.IsNullOrEmpty(dto.reply_to_id) ? null : dto.reply_to_id;
            ReplyPreview = dto.reply_preview != null && !string.IsNullOrEmpty(dto.reply_preview.id) ? dto.reply_preview : null;
            Reactions = dto.reactions ?? Array.Empty<ReactionDto>();
            if (ServerTime.TryParse(dto.updated_at, out var updated)) UpdatedAt = updated;
        }
    }

    public enum UpsertResult
    {
        Duplicate,
        Added,
        Confirmed,
        Updated,
    }

    public sealed class ChatMessageStore
    {
        private readonly List<ChatEntry> entries = new List<ChatEntry>();
        private readonly Dictionary<string, ChatEntry> byId = new Dictionary<string, ChatEntry>();
        private readonly Dictionary<string, ChatEntry> byClientId = new Dictionary<string, ChatEntry>();
        private readonly HashSet<string> removedIds = new HashSet<string>();

        public string ConversationId { get; }
        public string MyUserId { get; }
        public IReadOnlyList<ChatEntry> Entries => entries;
        public bool HasOlder { get; set; }
        public DateTimeOffset? OtherLastReadAt { get; private set; }

        public ChatMessageStore(string conversationId, string myUserId)
        {
            ConversationId = conversationId;
            MyUserId = myUserId;
        }

        public ChatEntry OldestStored
        {
            get
            {
                foreach (var e in entries) if (e.Id != null) return e;
                return null;
            }
        }

        public ChatEntry Latest => entries.Count > 0 ? entries[entries.Count - 1] : null;

        public ChatEntry AddPending(string clientId, string body, DateTimeOffset now, ChatEntry replyTo = null)
        {
            var entry = new ChatEntry { ClientId = clientId, SenderId = MyUserId, Body = body, CreatedAt = now, Status = MessageStatus.Sending };
            if (replyTo != null && replyTo.Id != null)
            {
                entry.ReplyToId = replyTo.Id;
                entry.ReplyPreview = new ReplyPreviewDto { id = replyTo.Id, sender_id = replyTo.SenderId, body = replyTo.Body };
            }
            byClientId[clientId] = entry;
            entries.Add(entry);
            return entry;
        }

        public void MarkFailed(string clientId)
        {
            if (byClientId.TryGetValue(clientId, out var entry) && entry.Id == null) entry.Status = MessageStatus.Failed;
        }

        public void MarkSending(string clientId)
        {
            if (byClientId.TryGetValue(clientId, out var entry) && entry.Id == null) entry.Status = MessageStatus.Sending;
        }

        public ChatEntry FindById(string id) => id != null && byId.TryGetValue(id, out var entry) ? entry : null;

        public ChatEntry FindByClientId(string clientId) =>
            clientId != null && byClientId.TryGetValue(clientId, out var entry) ? entry : null;

        public UpsertResult Upsert(ChatMessageDto dto)
        {
            if (dto == null || string.IsNullOrEmpty(dto.id) || dto.conversation_id != ConversationId) return UpsertResult.Duplicate;
            if (removedIds.Contains(dto.id)) return UpsertResult.Duplicate;
            if (byId.TryGetValue(dto.id, out var known))
            {
                bool deleted = known.Deleted || dto.IsDeleted;
                bool hidden = known.Hidden || dto.IsHidden;
                bool newer = ServerTime.TryParse(dto.updated_at, out var updated) && updated > known.UpdatedAt;
                if (deleted == known.Deleted && hidden == known.Hidden && !newer) return UpsertResult.Duplicate;
                if (deleted != known.Deleted || hidden != known.Hidden) known.Body = dto.body;
                known.Deleted = deleted;
                known.Hidden = hidden;
                if (newer) known.CopyServerFields(dto);
                if (known.Deleted || known.Hidden) known.Reactions = Array.Empty<ReactionDto>();
                return UpsertResult.Updated;
            }

            var time = ServerTime.ParseOrMin(dto.created_at);
            if (dto.sender_id == MyUserId && dto.client_id != null && byClientId.TryGetValue(dto.client_id, out var pending))
            {
                if (!entries.Contains(pending)) return UpsertResult.Duplicate;
                pending.Id = dto.id;
                pending.Body = dto.body;
                pending.CreatedAt = time;
                pending.Status = MessageStatus.Sent;
                pending.Deleted = dto.IsDeleted;
                pending.Hidden = dto.IsHidden;
                pending.CopyServerFields(dto);
                byId[dto.id] = pending;
                entries.Remove(pending);
                Insert(pending);
                return UpsertResult.Confirmed;
            }

            var entry = new ChatEntry
            {
                Id = dto.id, ClientId = dto.client_id, SenderId = dto.sender_id, Body = dto.body, CreatedAt = time,
                Status = MessageStatus.Sent, Hidden = dto.IsHidden, Deleted = dto.IsDeleted,
            };
            entry.CopyServerFields(dto);
            byId[dto.id] = entry;
            if (dto.client_id != null && dto.sender_id == MyUserId) byClientId[dto.client_id] = entry;
            Insert(entry);
            return UpsertResult.Added;
        }

        public bool Remove(ChatEntry entry)
        {
            if (entry == null || !entries.Remove(entry)) return false;
            if (entry.Id != null) byId.Remove(entry.Id);
            if (entry.ClientId != null) byClientId[entry.ClientId] = entry;
            if (entry.Id != null) removedIds.Add(entry.Id);
            return true;
        }

        public void SetOtherLastRead(string value)
        {
            if (!ServerTime.TryParse(value, out var time)) return;
            if (!OtherLastReadAt.HasValue || time > OtherLastReadAt.Value) OtherLastReadAt = time;
        }

        public bool IsSeen(ChatEntry entry) =>
            entry.SenderId == MyUserId && entry.Id != null && OtherLastReadAt.HasValue && OtherLastReadAt.Value >= entry.CreatedAt;

        private void Insert(ChatEntry entry)
        {
            int index = entries.Count;
            while (index > 0)
            {
                var before = entries[index - 1];
                if (before.Id != null && Compare(before, entry) <= 0) break;
                index--;
            }
            entries.Insert(index, entry);
        }

        private static int Compare(ChatEntry a, ChatEntry b)
        {
            int byTime = a.CreatedAt.CompareTo(b.CreatedAt);
            return byTime != 0 ? byTime : string.CompareOrdinal(a.Id, b.Id);
        }
    }
}
