using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class ConfirmPanel : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text messageLabel;
        [SerializeField] private Button confirmButton;
        [SerializeField] private TMP_Text confirmLabel;
        [SerializeField] private Button cancelButton;

        public bool IsOpen => gameObject.activeSelf;

        private Action onConfirm;

        private void Awake()
        {
            cancelButton.onClick.AddListener(Close);
            confirmButton.onClick.AddListener(() =>
            {
                var action = onConfirm;
                Close();
                action?.Invoke();
            });
        }

        public void Show(string title, string message, string confirm, Action confirmed)
        {
            onConfirm = confirmed;
            titleLabel.text = title;
            messageLabel.text = message;
            confirmLabel.text = confirm;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void Close()
        {
            onConfirm = null;
            gameObject.SetActive(false);
        }
    }
}
