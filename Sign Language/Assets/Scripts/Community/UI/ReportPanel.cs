using System;
using System.Collections.Generic;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Community.UI
{
    public class ReportPanel : MonoBehaviour
    {
        public const int ContextMessages = 5;

        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text subtitleLabel;
        [SerializeField] private ChipToggleView[] reasonChips;
        [SerializeField] private FormField detailsField;
        [SerializeField] private ToggleSwitch blockSwitch;
        [SerializeField, Tooltip("Row with the 'share earlier messages' switch (message reports only). Optional.")]
        private GameObject contextRow;
        [SerializeField] private ToggleSwitch contextSwitch;
        [SerializeField] private Button submitButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private TMP_Text errorLabel;

        public bool IsOpen => gameObject.activeSelf;

        private readonly List<ChipToggleView> chips = new List<ChipToggleView>();
        private readonly List<string> chipKeys = new List<string>();
        private Action<string, string, bool, int> onSubmit;
        private bool offerContext;

        private void Awake()
        {
            cancelButton.onClick.AddListener(Close);
            submitButton.onClick.AddListener(Submit);
            EnsureChips();
        }

        private void EnsureChips()
        {
            if (chips.Count > 0) return;
            foreach (var chip in reasonChips)
            {
                chips.Add(chip);
                chipKeys.Add(chip.Value);
            }
        }

        public void SetCategories(IReadOnlyList<ReportCategory> categories)
        {
            EnsureChips();
            if (categories == null || categories.Count == 0 || chips.Count == 0) return;
            while (chips.Count < categories.Count)
            {
                var copy = Instantiate(chips[0], chips[0].transform.parent);
                copy.name = "Reason_extra";
                chips.Add(copy);
                chipKeys.Add(null);
            }
            for (int i = 0; i < chips.Count; i++)
            {
                bool used = i < categories.Count;
                chips[i].gameObject.SetActive(used);
                if (!used) continue;
                chipKeys[i] = categories[i].key;
                var label = chips[i].transform.Find("Label")?.GetComponent<TMP_Text>();
                if (label != null) label.text = categories[i].label;
            }
        }

        public void Show(string title, string subtitle, bool isMessage, Action<string, string, bool, int> submit)
        {
            EnsureChips();
            onSubmit = submit;
            offerContext = isMessage && contextRow != null && contextSwitch != null;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            titleLabel.text = title;
            subtitleLabel.text = subtitle;
            foreach (var chip in chips) chip.SetIsOnWithoutNotify(false);
            detailsField.Input.SetTextWithoutNotify(string.Empty);
            detailsField.ClearError();
            blockSwitch.SetIsOnWithoutNotify(false);
            if (contextRow != null) contextRow.SetActive(offerContext);
            if (contextSwitch != null) contextSwitch.SetIsOnWithoutNotify(false);
            errorLabel.text = string.Empty;
            SetBusy(false);
        }

        public void SetBusy(bool busy)
        {
            submitButton.interactable = cancelButton.interactable = !busy;
            detailsField.SetInteractable(!busy);
        }

        public void ShowError(string message) => errorLabel.text = message;

        public void Close() => gameObject.SetActive(false);

        private void Submit()
        {
            string reason = null;
            for (int i = 0; i < chips.Count; i++)
                if (chips[i].gameObject.activeSelf && chips[i].Toggle != null && chips[i].Toggle.isOn) reason = chipKeys[i];
            if (reason == null)
            {
                errorLabel.text = "Please choose a reason.";
                return;
            }
            string details = detailsField.TrimmedValue;
            if (details.Length > 500)
            {
                detailsField.SetError("Up to 500 characters.");
                return;
            }
            errorLabel.text = string.Empty;
            int context = offerContext && contextSwitch.IsOn ? ContextMessages : 0;
            onSubmit?.Invoke(reason, details, blockSwitch.IsOn, context);
        }
    }
}
