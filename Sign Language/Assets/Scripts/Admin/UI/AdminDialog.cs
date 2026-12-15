using System;
using System.Threading.Tasks;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public sealed class DialogRequest
    {
        public string Title;
        public string Body;
        public string ConfirmLabel = "Confirm";
        public string CancelLabel = "Cancel";
        public bool Danger;
        public bool InfoOnly;
        public string Field1Label, Field1Placeholder, Field1Value;
        public string Field2Label, Field2Placeholder, Field2Value;
        public string Field3Label, Field3Placeholder, Field3Value;
        public (string label, int value)[] Options;
        public int? DefaultOption;
        public string ToggleLabel;
        public bool ToggleValue;
        public Func<DialogResult, Task<string>> OnConfirm;
    }

    public sealed class DialogResult
    {
        public string Field1, Field2, Field3;
        public int? Option;
        public bool Toggle;
    }

    public class AdminDialog : MonoBehaviour
    {
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text bodyLabel;
        [SerializeField] private FormField field1;
        [SerializeField] private TMP_Text field1Label;
        [SerializeField] private FormField field2;
        [SerializeField] private TMP_Text field2Label;
        [SerializeField] private FormField field3;
        [SerializeField] private TMP_Text field3Label;
        [SerializeField] private GameObject optionsRow;
        [SerializeField] private ChipToggleView[] optionChips;
        [SerializeField] private GameObject toggleRow;
        [SerializeField] private TMP_Text toggleLabel;
        [SerializeField] private ToggleSwitch toggle;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private Button confirmButton;
        [SerializeField] private TMP_Text confirmLabel;
        [SerializeField] private Image confirmFace;
        [SerializeField] private Button cancelButton;
        [SerializeField] private TMP_Text cancelLabel;
        [SerializeField] private GameObject busyIndicator;
        [SerializeField] private Color normalColor = new Color32(0x9B, 0x6B, 0xF2, 0xFF);
        [SerializeField] private Color dangerColor = new Color32(0xFF, 0x7A, 0x8A, 0xFF);

        private DialogRequest request;
        private readonly int[] optionValues = new int[16];
        private bool busy;

        public bool IsOpen => gameObject.activeSelf;

        private void Awake()
        {
            cancelButton.onClick.AddListener(Close);
            confirmButton.onClick.AddListener(() => _ = ConfirmAsync());
            if (bodyLabel != null) bodyLabel.richText = false;
        }

        public void Show(DialogRequest r)
        {
            request = r;
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            titleLabel.text = r.Title ?? string.Empty;
            bodyLabel.richText = false;
            bodyLabel.text = r.Body ?? string.Empty;
            bodyLabel.gameObject.SetActive(!string.IsNullOrEmpty(r.Body));
            SetupField(field1, field1Label, r.Field1Label, r.Field1Placeholder, r.Field1Value);
            SetupField(field2, field2Label, r.Field2Label, r.Field2Placeholder, r.Field2Value);
            SetupField(field3, field3Label, r.Field3Label, r.Field3Placeholder, r.Field3Value);

            bool hasOptions = r.Options != null && r.Options.Length > 0;
            optionsRow.SetActive(hasOptions);
            for (int i = 0; i < optionChips.Length; i++)
            {
                bool used = hasOptions && i < r.Options.Length;
                optionChips[i].gameObject.SetActive(used);
                if (!used) continue;
                optionValues[i] = r.Options[i].value;
                var label = optionChips[i].transform.Find("Label")?.GetComponent<TMP_Text>();
                if (label != null) label.text = r.Options[i].label;
                optionChips[i].SetIsOnWithoutNotify(r.DefaultOption.HasValue && r.DefaultOption.Value == r.Options[i].value);
            }

            toggleRow.SetActive(!string.IsNullOrEmpty(r.ToggleLabel));
            if (!string.IsNullOrEmpty(r.ToggleLabel))
            {
                toggleLabel.text = r.ToggleLabel;
                toggle.SetIsOnWithoutNotify(r.ToggleValue);
            }

            confirmButton.gameObject.SetActive(!r.InfoOnly);
            confirmLabel.text = r.ConfirmLabel;
            if (confirmFace != null) confirmFace.color = r.Danger ? dangerColor : normalColor;
            cancelLabel.text = r.InfoOnly ? "Close" : r.CancelLabel;
            errorLabel.text = string.Empty;
            SetBusy(false);
        }

        public void Close()
        {
            if (busy) return;
            gameObject.SetActive(false);
            request = null;
        }

        private static void SetupField(FormField field, TMP_Text label, string title, string placeholder, string value)
        {
            bool used = !string.IsNullOrEmpty(title);
            field.gameObject.SetActive(used);
            if (!used) return;
            if (label != null) label.text = title;
            field.Input.SetTextWithoutNotify(value ?? string.Empty);
            if (field.Input.placeholder is TMP_Text p) p.text = placeholder ?? string.Empty;
            field.ClearError();
        }

        private async Task ConfirmAsync()
        {
            if (request == null || busy) return;
            var result = new DialogResult
            {
                Field1 = field1.gameObject.activeSelf ? field1.TrimmedValue : null,
                Field2 = field2.gameObject.activeSelf ? field2.TrimmedValue : null,
                Field3 = field3.gameObject.activeSelf ? field3.TrimmedValue : null,
                Toggle = toggleRow.activeSelf && toggle.IsOn,
            };
            if (optionsRow.activeSelf)
            {
                for (int i = 0; i < optionChips.Length; i++)
                    if (optionChips[i].gameObject.activeSelf && optionChips[i].Toggle != null && optionChips[i].Toggle.isOn) result.Option = optionValues[i];
                if (!result.Option.HasValue)
                {
                    errorLabel.text = "Please choose an option.";
                    return;
                }
            }
            if (request.OnConfirm == null)
            {
                Close();
                return;
            }
            SetBusy(true);
            string error;
            try { error = await request.OnConfirm(result); }
            catch (Exception e) { error = e.Message; }
            if (this == null) return;
            SetBusy(false);
            if (string.IsNullOrEmpty(error)) Close();
            else errorLabel.text = error;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            if (busyIndicator != null) busyIndicator.SetActive(value);
            confirmButton.interactable = cancelButton.interactable = !value;
        }
    }
}
