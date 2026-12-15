using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class MessageOptionsSheet : MonoBehaviour
    {
        [SerializeField] private TMP_Text previewLabel;
        [SerializeField] private Button reportButton;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button deleteForMeButton;
        [SerializeField] private Button deleteForEveryoneButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button backdropButton;

        [Header("Reply + reactions (optional)")]
        [SerializeField] private Button replyButton;
        [SerializeField] private GameObject reactionsRow;
        [SerializeField, Tooltip("One button per reaction, in the same order as the keys.")]
        private Button[] reactionButtons;
        [SerializeField] private string[] reactionKeys = { "like", "love", "laugh", "wow", "sad", "clap" };
        [SerializeField, Tooltip("Shown behind the reaction I already chose.")]
        private Image[] reactionSelections;

        public bool IsOpen => gameObject.activeSelf;

        public event Action<ChatEntry> ReportRequested;
        public event Action<ChatEntry> RetryRequested;
        public event Action<ChatEntry> DeleteForMeRequested;
        public event Action<ChatEntry> DeleteForEveryoneRequested;
        public event Action<ChatEntry> ReplyRequested;
        public event Action<ChatEntry, string> ReactionRequested;

        private ChatEntry entry;

        private void Awake()
        {
            reportButton.onClick.AddListener(() => Choose(ReportRequested));
            retryButton.onClick.AddListener(() => Choose(RetryRequested));
            deleteForMeButton.onClick.AddListener(() => Choose(DeleteForMeRequested));
            deleteForEveryoneButton.onClick.AddListener(() => Choose(DeleteForEveryoneRequested));
            cancelButton.onClick.AddListener(Close);
            if (backdropButton != null) backdropButton.onClick.AddListener(Close);
            if (previewLabel != null) previewLabel.richText = false;
            if (replyButton != null) replyButton.onClick.AddListener(() => Choose(ReplyRequested));
            if (reactionButtons != null)
                for (int i = 0; i < reactionButtons.Length; i++)
                {
                    if (reactionButtons[i] == null || reactionKeys == null || i >= reactionKeys.Length) continue;
                    string key = reactionKeys[i];
                    reactionButtons[i].onClick.AddListener(() =>
                    {
                        var chosen = entry;
                        Close();
                        if (chosen != null) ReactionRequested?.Invoke(chosen, key);
                    });
                }
        }

        public void Show(ChatEntry message, bool mine, string myUserId = null, bool canInteract = true)
        {
            entry = message;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            string body = message.Body ?? string.Empty;
            previewLabel.text = body.Length > 90 ? body.Substring(0, 90) + "…" : body;
            bool stored = message.Id != null;
            bool gone = message.Deleted || message.Hidden;
            bool interact = stored && !gone && canInteract;
            reportButton.gameObject.SetActive(!mine && stored && !gone);
            retryButton.gameObject.SetActive(mine && message.Status == MessageStatus.Failed);
            deleteForMeButton.gameObject.SetActive(true);
            deleteForEveryoneButton.gameObject.SetActive(mine && stored && !message.Deleted);
            if (replyButton != null) replyButton.transform.parent.gameObject.SetActive(interact);
            if (reactionsRow != null) reactionsRow.SetActive(interact);

            string mineReaction = message.ReactionOf(myUserId);
            if (reactionSelections != null && reactionKeys != null)
                for (int i = 0; i < reactionSelections.Length; i++)
                    if (reactionSelections[i] != null)
                        reactionSelections[i].enabled = i < reactionKeys.Length && reactionKeys[i] == mineReaction;
        }

        public void Close()
        {
            entry = null;
            gameObject.SetActive(false);
        }

        private void Choose(Action<ChatEntry> action)
        {
            var chosen = entry;
            Close();
            if (chosen != null) action?.Invoke(chosen);
        }
    }
}
