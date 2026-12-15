using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SawtakBeidak.Games;
using SawtakBeidak.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.SignUniverse.UI
{
    public class AdminNamesPanel : MonoBehaviour
    {
        [SerializeField] private Button closeButton;
        [SerializeField, Tooltip("Explains guest names (set from code).")] private TMP_Text introLabel;
        [SerializeField] private TMP_Text countLabel;
        [SerializeField] private ArabicInputMirror nameInput;
        [SerializeField] private Button saveButton;
        [SerializeField] private TMP_Text saveLabel;
        [SerializeField] private Button cancelEditButton;
        [SerializeField] private TMP_Text issueLabel;
        [SerializeField] private Button suggestionButton;
        [SerializeField] private TMP_Text suggestionLabel;
        [SerializeField] private RectTransform listRoot;
        [SerializeField] private AdminNameRowView rowPrefab;
        [SerializeField] private TMP_Text emptyLabel;
        [SerializeField] private GameObject busy;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private GameObject confirm;
        [SerializeField] private TMP_Text confirmName;
        [SerializeField] private Button confirmYes;
        [SerializeField] private Button confirmNo;

        public event Action Changed;
        public event Action<string, string> SignGuestRequested;
        public event Action<UniverseItem> FocusRequested;
        public bool IsOpen => gameObject.activeSelf;

        private SignUniverseRepository repository;
        private readonly List<AdminNameRowView> rows = new List<AdminNameRowView>();
        private readonly List<AdminNameItem> items = new List<AdminNameItem>();
        private string editingId, suggestion, pendingRemoveId;
        private bool working;
        private float statusUntil;

        private void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (saveButton != null) saveButton.onClick.AddListener(() => _ = SaveAsync());
            if (cancelEditButton != null) cancelEditButton.onClick.AddListener(StopEditing);
            if (suggestionButton != null) suggestionButton.onClick.AddListener(() => { if (suggestion != null) nameInput.SetText(suggestion); Validate(); });
            if (confirmYes != null) confirmYes.onClick.AddListener(() => _ = RemoveAsync());
            if (confirmNo != null) confirmNo.onClick.AddListener(() => { pendingRemoveId = null; confirm.SetActive(false); });
            if (nameInput != null) nameInput.Input.onValueChanged.AddListener(_ => Validate());
        }

        private void OnEnable()
        {
            Loc.Changed += ApplyDirection;
            ApplyDirection();
        }

        private void OnDisable() => Loc.Changed -= ApplyDirection;

        private void ApplyDirection()
        {
            bool rtl = Loc.IsRtl;
            var text = rtl ? TextAlignmentOptions.Right : TextAlignmentOptions.Left;
            if (introLabel != null) introLabel.alignment = text;
            if (countLabel != null) countLabel.alignment = text;
            if (issueLabel != null) issueLabel.alignment = text;
            if (nameInput != null) nameInput.SetAlignment(rtl ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft);
            var buttons = transform.Find("Buttons");
            var layout = buttons != null ? buttons.GetComponent<HorizontalLayoutGroup>() : null;
            if (layout != null) layout.childAlignment = rtl ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        }

        public void Open(SignUniverseRepository repo)
        {
            repository = repo;
            gameObject.SetActive(true);
            if (introLabel != null)
            {
                var arabic = introLabel.GetComponent<ArabicLabel>();
                if (arabic != null) arabic.SetText(UniverseText.GuestIntro); else ArabicText.Apply(introLabel, UniverseText.GuestIntro);
            }
            if (confirm != null) confirm.SetActive(false);
            StopEditing();
            _ = ReloadAsync();
        }

        public void Close()
        {
            if (confirm != null) confirm.SetActive(false);
            gameObject.SetActive(false);
        }

        public bool HandleBack()
        {
            if (!IsOpen) return false;
            if (confirm != null && confirm.activeSelf) { pendingRemoveId = null; confirm.SetActive(false); }
            else if (editingId != null) StopEditing();
            else Close();
            return true;
        }

        private void Update()
        {
            if (statusLabel != null && statusLabel.gameObject.activeSelf && Time.unscaledTime > statusUntil) statusLabel.gameObject.SetActive(false);
        }

        private async Task ReloadAsync()
        {
            if (repository == null) return;
            SetWorking(true);
            items.Clear();
            long after = 0;
            int total = 0;
            for (int guard = 0; guard < 50; guard++)
            {
                var page = await repository.AdminNamesAsync(after, 200);
                if (this == null) return;
                if (!page.Success) { SetWorking(false); Status(UniverseText.Error(page.Error)); Render(0); return; }
                if (page.Value.items != null) items.AddRange(page.Value.items);
                total = page.Value.total;
                after = page.Value.next_after;
                if (!page.Value.has_more) break;
            }
            SetWorking(false);
            Render(total);
        }

        private void Render(int total)
        {
            if (countLabel != null) ArabicText.Apply(countLabel, UniverseText.ExtraNamesCount(total));
            if (emptyLabel != null)
            {
                emptyLabel.gameObject.SetActive(items.Count == 0);
                ArabicText.Apply(emptyLabel, UniverseText.NoExtraNames);
            }
            while (rows.Count < items.Count && rowPrefab != null && listRoot != null)
            {
                var row = Instantiate(rowPrefab, listRoot);
                row.EditRequested += r => StartEditing(r.Item);
                row.HideToggled += r => _ = SetHiddenAsync(r.Item);
                row.RemoveRequested += r => AskRemove(r.Item);
                row.FocusRequested += r => Focus(r.Item);
                rows.Add(row);
            }
            for (int i = 0; i < rows.Count; i++)
            {
                bool used = i < items.Count;
                rows[i].gameObject.SetActive(used);
                if (used) rows[i].Bind(items[i]);
            }
        }

        private NameSpelling Validate()
        {
            var spelling = ArabicNameSpeller.Spell(nameInput != null ? nameInput.Input.text : string.Empty);
            bool typed = nameInput != null && !string.IsNullOrWhiteSpace(nameInput.Input.text);
            suggestion = spelling.Issue == NameIssue.UnsupportedLetters ? spelling.Suggestion : null;
            ShowIssue(spelling.Ok || !typed ? string.Empty : UniverseText.NameIssueMessage(spelling.Issue, spelling.Unsupported, suggestion != null));
            if (saveButton != null) saveButton.interactable = spelling.Ok && !working;
            return spelling;
        }

        private void ShowIssue(string message)
        {
            if (issueLabel != null)
            {
                ArabicText.Apply(issueLabel, message ?? string.Empty);
                issueLabel.gameObject.SetActive(!string.IsNullOrEmpty(message));
            }
            if (suggestionButton != null)
            {
                suggestionButton.gameObject.SetActive(suggestion != null);
                if (suggestion != null && suggestionLabel != null) ArabicText.Apply(suggestionLabel, UniverseText.UseSuggestion(suggestion));
            }
        }

        private void StartEditing(AdminNameItem item)
        {
            if (item == null) return;
            editingId = item.id;
            nameInput.SetText(item.name);
            if (saveLabel != null) ArabicText.Apply(saveLabel, UniverseText.ResignGuestName);
            if (cancelEditButton != null) cancelEditButton.gameObject.SetActive(true);
            Validate();
        }

        private void StopEditing()
        {
            editingId = null;
            if (nameInput != null) nameInput.SetText(string.Empty);
            if (saveLabel != null) ArabicText.Apply(saveLabel, UniverseText.SignGuestName);
            if (cancelEditButton != null) cancelEditButton.gameObject.SetActive(false);
            suggestion = null;
            ShowIssue(string.Empty);
            Validate();
        }

        private Task SaveAsync()
        {
            if (working || repository == null) return Task.CompletedTask;
            var spelling = Validate();
            if (!spelling.Ok) return Task.CompletedTask;
            SignGuestRequested?.Invoke(editingId, spelling.Name);
            return Task.CompletedTask;
        }

        public void OnGuestSaved(bool renamed)
        {
            Status(renamed ? UniverseText.NameSaved : UniverseText.NameAdded);
            StopEditing();
            Changed?.Invoke();
            if (isActiveAndEnabled) _ = ReloadAsync();
        }

        public string EditingId => editingId;

        private async Task SetHiddenAsync(AdminNameItem item)
        {
            if (working || repository == null || item == null) return;
            SetWorking(true);
            var result = await repository.AdminSetHiddenAsync(item.id, !item.IsHidden);
            if (this == null) return;
            SetWorking(false);
            if (!result.Success) { Status(UniverseText.Error(result.Error)); return; }
            Changed?.Invoke();
            await ReloadAsync();
        }

        private void AskRemove(AdminNameItem item)
        {
            if (item == null || confirm == null) return;
            pendingRemoveId = item.id;
            if (confirmName != null) ArabicText.ApplyAuto(confirmName, item.name);
            confirm.SetActive(true);
        }

        private async Task RemoveAsync()
        {
            string id = pendingRemoveId;
            pendingRemoveId = null;
            if (confirm != null) confirm.SetActive(false);
            if (working || repository == null || id == null) return;
            SetWorking(true);
            var result = await repository.AdminRemoveAsync(id);
            if (this == null) return;
            SetWorking(false);
            if (!result.Success) { Status(UniverseText.Error(result.Error)); return; }
            if (editingId == id) StopEditing();
            Status(UniverseText.NameRemoved);
            Changed?.Invoke();
            await ReloadAsync();
        }

        private void Focus(AdminNameItem item)
        {
            if (item == null || item.IsHidden) return;
            Close();
            FocusRequested?.Invoke(new UniverseItem { id = item.id, kind = "curated", name = item.name, seq = item.seq });
        }

        private void SetWorking(bool on)
        {
            working = on;
            if (busy != null) busy.SetActive(on);
            foreach (var row in rows) row.SetInteractable(!on);
            if (saveButton != null) saveButton.interactable = !on && ArabicNameSpeller.Spell(nameInput != null ? nameInput.Input.text : "").Ok;
        }

        private void Status(string message)
        {
            if (statusLabel == null || string.IsNullOrEmpty(message)) return;
            statusLabel.gameObject.SetActive(true);
            ArabicText.Apply(statusLabel, message);
            statusUntil = Time.unscaledTime + 3f;
        }
    }
}
