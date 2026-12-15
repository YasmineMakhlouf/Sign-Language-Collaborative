using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using SawtakBeidak.Supabase.Realtime;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class ConversationPanel : MonoBehaviour, IKeyboardLayoutOwner
    {
        private const int PageSize = 30;
        private const int MaxLength = 1000;

        [Header("Header")]
        [SerializeField] private Button backButton;
        [SerializeField] private Button profileButton;
        [SerializeField] private Button menuButton;
        [SerializeField] private AvatarView avatar;
        [SerializeField] private TMP_Text nameLabel;
        [SerializeField] private TMP_Text statusLabel;

        [Header("Messages")]
        [SerializeField] private ScrollRect scroll;
        [SerializeField] private RectTransform messagesRoot;
        [SerializeField] private MessageBubbleView bubblePrefab;
        [SerializeField] private Button loadOlderButton;
        [SerializeField] private GameObject loadingIndicator;
        [SerializeField] private GameObject emptyState;
        [SerializeField] private GameObject errorState;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private Button retryButton;

        [Header("Composer")]
        [SerializeField] private GameObject composer;
        [SerializeField] private TMP_InputField input;
        [SerializeField] private ChatSendButton sendButton;
        [SerializeField] private TMP_Text counterLabel;
        [SerializeField] private GameObject notice;
        [SerializeField] private TMP_Text noticeLabel;

        [Header("Menu")]
        [SerializeField] private GameObject menu;
        [SerializeField] private Button menuProfileButton;
        [SerializeField] private Button menuReportButton;
        [SerializeField] private Button menuBlockButton;
        [SerializeField] private Button menuCloseArea;

        [Header("Message options")]
        [SerializeField, Tooltip("Tap / long-press menu for a message (report, delete). Added by Idak Sawtak > Community > Apply Message Options patch.")]
        private MessageOptionsSheet messageOptions;

        [Header("Reply bar (optional, Idak Sawtak > Gamification > Apply Patches)")]
        [SerializeField, Tooltip("Shown above the composer while replying: who / what you're answering, with a cancel button.")]
        private GameObject replyBar;
        [SerializeField] private TMP_Text replyBarSender;
        [SerializeField] private TMP_Text replyBarBody;
        [SerializeField] private Button replyCancelButton;

        public event Action Closed;
        public event Action<CommunityUser> ProfileRequested;
        public event Action<CommunityUser> ReportUserRequested;
        public event Action<CommunityUser, ChatEntry> ReportMessageRequested;
        public event Action<CommunityUser> BlockRequested;
        public event Action<string> Toast;

        public bool IsOpen => gameObject.activeSelf;
        public string ConversationId => store?.ConversationId;
        public CommunityUser Other { get; private set; }

        private readonly Dictionary<ChatEntry, MessageBubbleView> bubbles = new Dictionary<ChatEntry, MessageBubbleView>();
        private CommunityRepository repository;
        private CommunityLive live;
        private string myUserId;
        private ChatMessageStore store;
        private int openVersion;
        private bool loadingOlder;
        private bool markReadQueued;
        private ChatEntry replyingTo;
        private readonly HashSet<string> reacting = new HashSet<string>();
        private string pendingJumpId;
        private const float NearBottomUnits = 80f;
        private RectTransform scrollRect;
        private RectTransform composerRect;
        private RectTransform noticeRect;
        private RectTransform replyBarRect;
        private Vector2 scrollRestMin;
        private Vector2 composerRest;
        private Vector2 noticeRest;
        private Vector2 replyBarRest;
        private bool layoutCaptured;
        private float appliedLift;
    #if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool diagnosticStateInitialized;
        private bool previousInputFocused;
        private bool previousKeyboardVisible;
    #endif

        private void Awake()
        {
            backButton.onClick.AddListener(Close);
            if (profileButton != null) profileButton.onClick.AddListener(() => { if (Other != null) ProfileRequested?.Invoke(Other); });
            menuButton.onClick.AddListener(() => menu.SetActive(!menu.activeSelf));
            menuCloseArea.onClick.AddListener(() => menu.SetActive(false));
            menuProfileButton.onClick.AddListener(() => { menu.SetActive(false); if (Other != null) ProfileRequested?.Invoke(Other); });
            menuReportButton.onClick.AddListener(() => { menu.SetActive(false); if (Other != null) ReportUserRequested?.Invoke(Other); });
            menuBlockButton.onClick.AddListener(() => { menu.SetActive(false); if (Other != null) BlockRequested?.Invoke(Other); });
            sendButton.Clicked += Send;
            loadOlderButton.onClick.AddListener(() => _ = LoadOlderAsync());
            retryButton.onClick.AddListener(() => _ = ReloadAsync(openVersion));
            input.onValueChanged.AddListener(_ => UpdateComposer());
            input.onSubmit.AddListener(_ => Send());
            input.onEndEdit.AddListener(LogInputEndEdit);
            if (messageOptions != null)
            {
                messageOptions.gameObject.SetActive(false);
                messageOptions.ReportRequested += e => ReportMessageRequested?.Invoke(Other, e);
                messageOptions.RetryRequested += Retry;
                messageOptions.DeleteForMeRequested += e => _ = DeleteAsync(e, false);
                messageOptions.DeleteForEveryoneRequested += e => _ = DeleteAsync(e, true);
                messageOptions.ReplyRequested += StartReply;
                messageOptions.ReactionRequested += (e, reaction) => _ = ReactAsync(e, reaction);
            }
            if (replyCancelButton != null) replyCancelButton.onClick.AddListener(CancelReply);
            if (replyBar != null) replyBar.SetActive(false);
            if (replyBarBody != null) replyBarBody.richText = false;
        }

        public void Initialize(CommunityRepository repo, string userId)
        {
            repository = repo;
            myUserId = userId;
        }

        public void Open(CommunityUser other) => _ = OpenAsync(other, null, null);

        public void Open(ConversationSummary summary) =>
            _ = OpenAsync(summary.other, summary.conversation_id, summary.other_last_read_at);

        public void Open(CommunityUser other, string messageId)
        {
            pendingJumpId = messageId;
            _ = OpenAsync(other, null, null);
        }

        public void Close()
        {
            if (!gameObject.activeSelf) return;
            if (input.isFocused) input.DeactivateInputField();
            ApplyKeyboardLift(0f);
            openVersion++;
            Detach();
            gameObject.SetActive(false);
            Closed?.Invoke();
        }

        private async System.Threading.Tasks.Task RefreshOtherAsync()
        {
            if (repository == null || Other == null) return;
            string id = Other.user_id;
            var result = await repository.GetProfileAsync(id);
            if (this == null || Other == null || Other.user_id != id) return;
            if (result.Success && result.Value.user != null) UpdateOther(result.Value.user);
            else if (!result.Success && result.Error.Code == "not_found")
            {
                Other.message_status = "unavailable";
                UpdateComposer();
            }
        }

        public void UpdateOther(CommunityUser other)
        {
            if (Other == null || other == null || other.user_id != Other.user_id) return;
            Other = other;
            BindHeader();
            UpdateComposer();
        }

        private async Task OpenAsync(CommunityUser other, string conversationId, string otherLastRead)
        {
            int version = ++openVersion;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            menu.SetActive(false);
            Other = other ?? new CommunityUser();
            ClearBubbles();
            store = null;
            CancelReply();
            input.SetTextWithoutNotify(string.Empty);
            BindHeader();
            ShowState(loading: true);
            Attach();

            if (conversationId == null)
            {
                var opened = await repository.OpenConversationAsync(Other.user_id);
                if (version != openVersion) return;
                if (!opened.Success)
                {
                    ShowState(error: CommunityText.Error(opened.Error));
                    return;
                }
                conversationId = opened.Value.conversation_id;
                if (opened.Value.other != null && !string.IsNullOrEmpty(opened.Value.other.user_id)) Other = opened.Value.other;
                otherLastRead = opened.Value.other_last_read_at;
                BindHeader();
            }

            store = new ChatMessageStore(conversationId, myUserId);
            store.SetOtherLastRead(otherLastRead);
            await ReloadAsync(version);
        }

        private async Task ReloadAsync(int version)
        {
            if (store == null) return;
            if (store.Entries.Count == 0) ShowState(loading: true);
            var page = await repository.GetMessagesAsync(store.ConversationId, null, null, PageSize);
            if (version != openVersion || store == null) return;
            if (!page.Success)
            {
                if (store.Entries.Count == 0) ShowState(error: CommunityText.Error(page.Error));
                else Toast?.Invoke(CommunityText.Error(page.Error));
                return;
            }

            bool firstLoad = store.Entries.Count == 0;
            foreach (var message in page.Value.messages ?? Array.Empty<ChatMessageDto>()) store.Upsert(message);
            if (firstLoad) store.HasOlder = page.Value.has_more;
            store.SetOtherLastRead(page.Value.other_last_read_at);
            NoteLatest();
            ShowState();
            Render(scrollToBottom: pendingJumpId == null);
            QueueMarkRead();
            if (pendingJumpId != null)
            {
                string target = pendingJumpId;
                pendingJumpId = null;
                _ = JumpToAsync(target);
            }
        }

        private async Task LoadOlderAsync()
        {
            var oldest = store?.OldestStored;
            if (loadingOlder || oldest == null || !store.HasOlder) return;
            loadingOlder = true;
            loadOlderButton.interactable = false;
            int version = openVersion;
            var page = await repository.GetMessagesAsync(store.ConversationId, ServerTime.Format(oldest.CreatedAt), oldest.Id, PageSize);
            loadingOlder = false;
            if (this == null || version != openVersion || store == null) return;
            loadOlderButton.interactable = true;
            if (!page.Success)
            {
                Toast?.Invoke(CommunityText.Error(page.Error));
                return;
            }

            float heightBefore = messagesRoot.rect.height;
            float positionBefore = scroll.verticalNormalizedPosition;
            foreach (var message in page.Value.messages ?? Array.Empty<ChatMessageDto>()) store.Upsert(message);
            store.HasOlder = page.Value.has_more;
            Render(scrollToBottom: false);
            StartSafely(KeepPosition(heightBefore, positionBefore));
        }

        private void Send()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DiagnosticLog(() => $"[ChatSendDiag] Send entered frame={Time.frameCount} focused={input != null && input.isFocused} selected={SelectedObjectName()} keyboard={TouchScreenKeyboard.visible} chars={(input != null ? input.text?.Length ?? 0 : 0)}");
#endif
            if (store == null || !CanSend())
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                DiagnosticLog(() => $"[ChatSendDiag] Send ignored: storeReady={store != null} canSend={CanSend()}");
#endif
                return;
            }
            string body = (input.text ?? string.Empty).Trim();
            if (body.Length == 0)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                DiagnosticLog(() => "[ChatSendDiag] Send ignored: body is empty after trimming.");
#endif
                return;
            }
            if (body.Length > MaxLength)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                DiagnosticLog(() => $"[ChatSendDiag] Send ignored: body length {body.Length} exceeds {MaxLength}.");
#endif
                Toast?.Invoke("Messages can be up to 1000 characters.");
                return;
            }
            input.SetTextWithoutNotify(string.Empty);
            UpdateComposer();

            var replyTo = replyingTo != null && replyingTo.Id != null && !replyingTo.Deleted && !replyingTo.Hidden ? replyingTo : null;
            CancelReply();
            var entry = store.AddPending(Guid.NewGuid().ToString(), body, DateTimeOffset.UtcNow, replyTo);
            Render(scrollToBottom: true);
            _ = DeliverAsync(entry);
            input.ActivateInputField();
        }

        private async Task DeliverAsync(ChatEntry entry)
        {
            var currentStore = store;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DiagnosticLog(() => $"[ChatSendDiag] Delivery started frame={Time.frameCount} chars={entry.Body?.Length ?? 0}");
#endif
            var result = await repository.SendMessageAsync(currentStore.ConversationId, entry.ClientId, entry.Body, entry.ReplyToId);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DiagnosticLog(() => $"[ChatSendDiag] Delivery completed success={result.Success} errorCode={(result.Success ? "none" : result.Error?.Code ?? "unknown")}");
#endif
            if (currentStore != store) return;
            if (result.Success)
            {
                store.Upsert(result.Value.message);
                NoteLatest();
            }
            else
            {
                store.MarkFailed(entry.ClientId);
                string code = result.Error.Code;
                if (code == "reply_unavailable")
                {
                    entry.ReplyToId = null;
                    entry.ReplyPreview = null;
                }
                if (code == "not_friends" || code == "unavailable" || code == "messages_off")
                {
                    Other.can_message = false;
                    UpdateComposer(code);
                    _ = RefreshOtherAsync();
                }
                Toast?.Invoke(CommunityText.Error(result.Error));
            }
            Render(scrollToBottom: false);
        }

        private void OnBubbleTapped(MessageBubbleView view)
        {
            var entry = view.Entry;
            if (entry == null || store == null) return;
            bool mine = entry.SenderId == myUserId;
            if (messageOptions != null)
            {
                if (entry.Status == MessageStatus.Sending) return;
                messageOptions.Show(entry, mine, myUserId, CanSend());
                return;
            }
            if (mine) { if (entry.Status == MessageStatus.Failed) Retry(entry); }
            else if (entry.Id != null && !entry.Hidden && !entry.Deleted) ReportMessageRequested?.Invoke(Other, entry);
        }

        private void Retry(ChatEntry entry)
        {
            if (store == null || entry.Status != MessageStatus.Failed) return;
            store.MarkSending(entry.ClientId);
            Render(scrollToBottom: false);
            _ = DeliverAsync(entry);
        }

        private async Task DeleteAsync(ChatEntry entry, bool forEveryone)
        {
            var currentStore = store;
            if (currentStore == null || entry == null) return;
            if (entry.Id == null)
            {
                if (!forEveryone && currentStore.Remove(entry)) RemoveBubble(entry);
                return;
            }
            var result = await repository.DeleteMessageAsync(entry.Id, forEveryone);
            if (currentStore != store) return;
            if (!result.Success)
            {
                Toast?.Invoke(CommunityText.Error(result.Error));
                return;
            }
            if (forEveryone)
            {
                if (result.Value.message != null) store.Upsert(result.Value.message);
                Render(scrollToBottom: false);
            }
            else if (store.Remove(entry))
            {
                RemoveBubble(entry);
                Render(scrollToBottom: false);
            }
            Toast?.Invoke(forEveryone ? "Message deleted for everyone." : "Message deleted for you.");
        }

        private void RemoveBubble(ChatEntry entry)
        {
            if (!bubbles.TryGetValue(entry, out var view)) return;
            bubbles.Remove(entry);
            if (view != null) Destroy(view.gameObject);
        }

        private void StartReply(ChatEntry entry)
        {
            if (entry == null || entry.Id == null || entry.Deleted || entry.Hidden || !CanSend()) return;
            replyingTo = entry;
            if (replyBar != null)
            {
                replyBar.SetActive(true);
                if (replyBarSender != null) replyBarSender.text = "Replying to " + (entry.SenderId == myUserId ? "yourself" : Other.NameOrHandle);
                if (replyBarBody != null)
                {
                    string body = (entry.Body ?? string.Empty).Replace('\n', ' ');
                    replyBarBody.text = body.Length > 90 ? body.Substring(0, 90) + "…" : body;
                }
            }
            input.ActivateInputField();
        }

        private void CancelReply()
        {
            replyingTo = null;
            if (replyBar != null) replyBar.SetActive(false);
        }

        private async Task JumpToAsync(string messageId)
        {
            if (store == null || string.IsNullOrEmpty(messageId)) return;
            var currentStore = store;
            for (int attempt = 0; attempt < 5 && store == currentStore; attempt++)
            {
                var entry = store.FindById(messageId);
                if (entry != null)
                {
                    if (bubbles.TryGetValue(entry, out var view) && view != null) StartSafely(ScrollTo(view));
                    return;
                }
                if (!store.HasOlder) break;
                await LoadOlderAsync();
                if (this == null) return;
            }
            if (store == currentStore) Toast?.Invoke("The original message isn't available anymore.");
        }

        private IEnumerator ScrollTo(MessageBubbleView view)
        {
            yield return null;
            LayoutRebuilder.ForceRebuildLayoutImmediate(messagesRoot);
            float content = messagesRoot.rect.height;
            float viewport = scroll.viewport.rect.height;
            if (content > viewport && view != null)
            {
                var rect = (RectTransform)view.transform;
                float fromTop = -rect.anchoredPosition.y - rect.rect.height * 0.5f;
                float target = Mathf.Clamp(fromTop - viewport * 0.4f, 0f, content - viewport);
                scroll.verticalNormalizedPosition = 1f - target / (content - viewport);
            }
            if (view != null) view.Highlight();
        }

        private async Task ReactAsync(ChatEntry entry, string reaction)
        {
            var currentStore = store;
            if (currentStore == null || entry?.Id == null || !reacting.Add(entry.Id)) return;
            try
            {
                var result = await repository.ToggleReactionAsync(entry.Id, reaction);
                if (currentStore != store) return;
                if (!result.Success)
                {
                    Toast?.Invoke(CommunityText.Error(result.Error));
                    return;
                }
                if (result.Value.message != null && store.Upsert(result.Value.message) != UpsertResult.Duplicate) Render(scrollToBottom: false);
            }
            finally
            {
                reacting.Remove(entry.Id);
            }
        }

        private void ShowReactors(MessageBubbleView view)
        {
            var entry = view.Entry;
            if (entry == null || !entry.HasReactions) return;
            var catalog = ReactionCatalog.Load();
            var parts = new List<string>();
            foreach (var reaction in entry.Reactions)
            {
                if (reaction?.u == null) continue;
                var names = new List<string>();
                foreach (var id in reaction.u) names.Add(id == myUserId ? "You" : Other?.NameOrHandle ?? "Them");
                parts.Add(catalog.Label(reaction.r) + ": " + string.Join(", ", names));
            }
            Toast?.Invoke(string.Join("  ·  ", parts));
        }

        private void Attach()
        {
            Detach();
            live = CommunityLive.EnsureStarted();
            if (live == null) return;
            live.MessageReceived += OnLiveMessage;
            live.MessageUpdated += OnLiveUpdate;
            live.ReadMarkerChanged += OnReadMarker;
            live.StateChanged += OnConnectionState;
            live.Resynced += OnResynced;
            OnConnectionState(live.State);
        }

        private void Detach()
        {
            if (live == null) return;
            live.MessageReceived -= OnLiveMessage;
            live.MessageUpdated -= OnLiveUpdate;
            live.ReadMarkerChanged -= OnReadMarker;
            live.StateChanged -= OnConnectionState;
            live.Resynced -= OnResynced;
            live = null;
        }

        private void LateUpdate()
        {
            float lift = KeyboardLift();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DiagnosticLog(() =>
            {
                bool focused = input != null && input.isFocused;
                bool keyboardVisible = TouchScreenKeyboard.visible;
                if (!diagnosticStateInitialized || focused != previousInputFocused || keyboardVisible != previousKeyboardVisible)
                {
                    diagnosticStateInitialized = true;
                    previousInputFocused = focused;
                    previousKeyboardVisible = keyboardVisible;
                    return $"[ChatSendDiag] Focus/keyboard changed frame={Time.frameCount} focused={focused} selected={SelectedObjectName()} keyboard={keyboardVisible} keyboardPixels={KeyboardAvoider.KeyboardPixels:F1}";
                }
                return null;
            });
#endif
            if (Mathf.Abs(lift - appliedLift) < 0.5f && (lift > 0f || appliedLift == 0f)) return;
            ApplyKeyboardLift(lift);
        }

        private void LogInputEndEdit(string _)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            DiagnosticLog(() => $"[ChatSendDiag] Input end-edit frame={Time.frameCount} focused={input != null && input.isFocused} selected={SelectedObjectName()} keyboard={TouchScreenKeyboard.visible}");
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static void DiagnosticLog(Func<string> messageFactory)
        {
            try
            {
                string message = messageFactory();
                if (message != null) Debug.Log(message);
            }
            catch (Exception)
            {
            }
        }

        private static string SelectedObjectName()
        {
            var selected = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
            return selected != null ? selected.name : "<none>";
        }
#endif

        private void OnDisable() => ApplyKeyboardLift(0f);

        private float KeyboardLift()
        {
            if (input == null || KeyboardAvoider.ActiveInput != input) return 0f;
            var panel = (RectTransform)transform;
            float pixels = KeyboardAvoider.KeyboardPixels - KeyboardAvoider.BottomPixels(panel);
            return pixels > 0.5f ? Mathf.Max(0f, KeyboardAvoider.PixelsToLocal(panel, pixels)) : 0f;
        }

        private void CaptureLayout()
        {
            if (layoutCaptured) return;
            if (scroll == null || composer == null || messagesRoot == null) return;

            var capturedScrollRect = scroll.transform as RectTransform;
            var capturedComposerRect = composer.transform as RectTransform;
            if (capturedScrollRect == null || capturedComposerRect == null) return;

            scrollRect = capturedScrollRect;
            composerRect = capturedComposerRect;
            noticeRect = notice != null ? notice.transform as RectTransform : null;
            replyBarRect = replyBar != null ? replyBar.transform as RectTransform : null;
            scrollRestMin = scrollRect.offsetMin;
            composerRest = composerRect.anchoredPosition;
            if (noticeRect != null) noticeRest = noticeRect.anchoredPosition;
            if (replyBarRect != null) replyBarRest = replyBarRect.anchoredPosition;
            layoutCaptured = true;
        }

        private void ApplyKeyboardLift(float lift)
        {
            if (!layoutCaptured && lift <= 0f) return;
            CaptureLayout();
            if (!layoutCaptured) return;
            float viewport = scroll.viewport != null ? scroll.viewport.rect.height : scrollRect.rect.height;
            float content = messagesRoot.rect.height;
            bool nearBottom = content > viewport && content - viewport - messagesRoot.anchoredPosition.y <= NearBottomUnits;

            var up = new Vector2(0f, lift);
            composerRect.anchoredPosition = composerRest + up;
            if (noticeRect != null) noticeRect.anchoredPosition = noticeRest + up;
            if (replyBarRect != null) replyBarRect.anchoredPosition = replyBarRest + up;
            scrollRect.offsetMin = new Vector2(scrollRestMin.x, scrollRestMin.y + lift);
            appliedLift = lift;

            float newViewport = scroll.viewport != null ? scroll.viewport.rect.height : scrollRect.rect.height;
            if (nearBottom && content > newViewport)
            {
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = 0f;
            }
        }

        private void OnDestroy()
        {
            if (sendButton != null) sendButton.Clicked -= Send;
            if (input != null) input.onEndEdit.RemoveListener(LogInputEndEdit);
            openVersion++;
            store = null;
            Detach();
        }

        private void StartSafely(IEnumerator routine)
        {
            if (this != null && isActiveAndEnabled) StartCoroutine(routine);
        }

        private void OnLiveMessage(ChatMessageDto message)
        {
            if (store == null || message.conversation_id != store.ConversationId) return;
            bool nearBottom = scroll.verticalNormalizedPosition < 0.05f || messagesRoot.rect.height <= scroll.viewport.rect.height;
            if (store.Upsert(message) == UpsertResult.Duplicate) return;
            ShowState();
            Render(scrollToBottom: nearBottom || message.sender_id == myUserId);
            if (message.sender_id != myUserId) QueueMarkRead();
        }

        private void OnLiveUpdate(ChatMessageDto message)
        {
            if (store == null || message.conversation_id != store.ConversationId) return;
            if (store.Upsert(message) == UpsertResult.Duplicate) return;
            if (messageOptions != null && messageOptions.IsOpen && (message.IsDeleted || message.IsHidden)) messageOptions.Close();
            if (replyingTo != null && replyingTo.Id == message.id && (replyingTo.Deleted || replyingTo.Hidden)) CancelReply();
            Render(scrollToBottom: false);
        }

        private void OnReadMarker(string conversationId, string userId, string lastReadAt)
        {
            if (store == null || conversationId != store.ConversationId || userId == myUserId) return;
            store.SetOtherLastRead(lastReadAt);
            Render(scrollToBottom: false);
        }

        private void OnResynced()
        {
            if (store != null) _ = ReloadAsync(openVersion);
        }

        private void OnConnectionState(RealtimeState state) => BindHeader();

        private void QueueMarkRead()
        {
            if (markReadQueued || !isActiveAndEnabled) return;
            markReadQueued = true;
            StartCoroutine(MarkReadSoon());
        }

        private IEnumerator MarkReadSoon()
        {
            yield return new WaitForSecondsRealtime(0.6f);
            markReadQueued = false;
            if (store != null && Application.isFocused) _ = repository.MarkReadAsync(store.ConversationId);
        }

        private void NoteLatest()
        {
            var latest = store?.Latest;
            if (latest != null && latest.Id != null) live?.NoteSeen(ServerTime.Format(latest.CreatedAt));
        }

        private void BindHeader()
        {
            nameLabel.text = Other.NameOrHandle;
            string status = Other.Handle;
            var state = live?.State ?? RealtimeState.Offline;
            if (live != null && state != RealtimeState.Live)
                status = state == RealtimeState.Offline ? "Offline" : "Connecting…";
            statusLabel.text = status;
            CommunityAvatars.Show(avatar, Other.avatar_path);
            menuBlockButton.gameObject.SetActive(Other.relation != Relation.Blocked);
        }

        private bool CanSend() => CommunityText.CanMessage(Other);

        private void UpdateComposer(string reasonCode = null)
        {
            if (Other == null)
            {
                composer.SetActive(false);
                notice.SetActive(false);
                return;
            }
            bool can = CanSend();
            composer.SetActive(can);
            notice.SetActive(!can);
            if (!can)
            {
                noticeLabel.text = CommunityText.MessageNotice(Other, reasonCode);
            }
            int length = (input.text ?? string.Empty).Length;
            sendButton.Interactable = can && input.text != null && input.text.Trim().Length > 0;
            if (counterLabel != null)
            {
                counterLabel.gameObject.SetActive(length > MaxLength - 100);
                counterLabel.text = length + " / " + MaxLength;
            }
        }

        private void ShowState(bool loading = false, string error = null)
        {
            loadingIndicator.SetActive(loading);
            errorState.SetActive(error != null);
            if (error != null) errorLabel.text = error;
            bool ready = !loading && error == null;
            emptyState.SetActive(ready && (store == null || store.Entries.Count == 0));
            UpdateComposer();
        }

        private void Render(bool scrollToBottom)
        {
            if (store == null) return;
            var now = DateTimeOffset.UtcNow;
            loadOlderButton.gameObject.SetActive(store.HasOlder);
            loadOlderButton.transform.SetSiblingIndex(0);
            emptyState.SetActive(store.Entries.Count == 0 && !loadingIndicator.activeSelf && !errorState.activeSelf);

            for (int i = 0; i < store.Entries.Count; i++)
            {
                var entry = store.Entries[i];
                if (!bubbles.TryGetValue(entry, out var view))
                {
                    view = Instantiate(bubblePrefab, messagesRoot);
                    view.gameObject.name = "Message";
                    view.Tapped += OnBubbleTapped;
                    view.LongPressed += OnBubbleTapped;
                    view.ReplyTapped += v => { if (v.Entry != null && v.Entry.ReplyToId != null) _ = JumpToAsync(v.Entry.ReplyToId); };
                    view.ReactionsTapped += ShowReactors;
                    Theming.ThemeManager.ApplyTo(view.gameObject);
                    bubbles[entry] = view;
                }
                view.Bind(entry, entry.SenderId == myUserId, store.IsSeen(entry), now, myUserId, Other?.NameOrHandle);
                view.transform.SetSiblingIndex(i + 1);
            }

            LayoutRebuilder.ForceRebuildLayoutImmediate(messagesRoot);
            if (scrollToBottom) StartSafely(ScrollToBottom());
        }

        private IEnumerator ScrollToBottom()
        {
            yield return null;
            LayoutRebuilder.ForceRebuildLayoutImmediate(messagesRoot);
            scroll.verticalNormalizedPosition = 0f;
        }

        private IEnumerator KeepPosition(float heightBefore, float positionBefore)
        {
            yield return null;
            LayoutRebuilder.ForceRebuildLayoutImmediate(messagesRoot);
            float viewport = scroll.viewport.rect.height;
            float heightAfter = messagesRoot.rect.height;
            if (heightAfter <= viewport) yield break;
            float offsetBefore = (1f - positionBefore) * Mathf.Max(0f, heightBefore - viewport);
            float offsetAfter = offsetBefore + (heightAfter - heightBefore);
            scroll.verticalNormalizedPosition = Mathf.Clamp01(1f - offsetAfter / (heightAfter - viewport));
        }

        private void ClearBubbles()
        {
            foreach (var view in bubbles.Values) if (view != null) Destroy(view.gameObject);
            bubbles.Clear();
        }
    }
}
