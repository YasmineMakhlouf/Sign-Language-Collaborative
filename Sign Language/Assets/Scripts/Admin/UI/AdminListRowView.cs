using System;
using System.Collections.Generic;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AdminListRowView : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text subtitleLabel;
        [SerializeField] private TMP_Text metaLabel;
        [SerializeField] private GameObject badge;
        [SerializeField] private Image badgeBackground;
        [SerializeField] private TMP_Text badgeLabel;
        [SerializeField] private Button button;
        [SerializeField] private Button actionButton;
        [SerializeField] private TMP_Text actionLabel;

        public object Tag { get; set; }
        public event Action<AdminListRowView> Clicked;
        public event Action<AdminListRowView> ActionClicked;

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
            if (actionButton != null) actionButton.onClick.AddListener(() => ActionClicked?.Invoke(this));
            if (subtitleLabel != null) subtitleLabel.richText = false;
            if (titleLabel != null) titleLabel.richText = false;
        }

        public void Bind(string title, string subtitle, string meta, string badgeText, Color badgeColor, string action = null, bool clickable = true)
        {
            titleLabel.text = title;
            subtitleLabel.text = subtitle ?? string.Empty;
            bool hasAction = !string.IsNullOrEmpty(action);
            metaLabel.gameObject.SetActive(!hasAction && !string.IsNullOrEmpty(meta));
            metaLabel.text = meta ?? string.Empty;
            badge.SetActive(!hasAction && !string.IsNullOrEmpty(badgeText));
            badgeLabel.text = badgeText ?? string.Empty;
            badgeBackground.color = badgeColor;
            actionButton.gameObject.SetActive(hasAction);
            if (hasAction) actionLabel.text = action;
            if (button != null) button.interactable = clickable;
        }

        public void SetActionInteractable(bool on) { if (actionButton != null) actionButton.interactable = on; }
    }
}
