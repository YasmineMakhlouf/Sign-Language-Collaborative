using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    public class AvatarSelectionPanel : MonoBehaviour, Theming.IThemeable
    {
        [SerializeField] private AvatarCatalog catalog;
        [SerializeField] private AvatarOptionView optionPrefab;
        [SerializeField] private RectTransform grid;
        [SerializeField] private AvatarView preview;
        [SerializeField] private Button saveButton;
        [SerializeField] private Button cancelButton;
        [SerializeField] private Button closeButton;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private TMP_Text emptyLabel;
        [SerializeField] private Color errorColor = new Color32(0xFF, 0x7A, 0x8A, 0xFF);
        [SerializeField] private Color infoColor = new Color32(0xC9, 0xB2, 0xFF, 0xFF);

        [Header("Grid")]
        [SerializeField, Tooltip("Avatar size in the grid (large enough to recognize each character).")]
        private float cellSize = 250f;
        [SerializeField, Min(1)] private int columns = 3;
        [SerializeField] private float spacing = 40f;

        private readonly List<AvatarOptionView> options = new List<AvatarOptionView>();
        private AvatarOptionView selected;

        public event Action<AvatarCatalog.AvatarOption> AvatarChosen;

        private void Awake()
        {
            saveButton.onClick.AddListener(() =>
            {
                if (selected != null) AvatarChosen?.Invoke(selected.Option);
            });
            cancelButton.onClick.AddListener(Close);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
        }

        public void Open(Sprite current)
        {
            gameObject.SetActive(true);
            BuildOptions();
            if (selected != null) selected.SetSelected(false);
            selected = null;
            preview.SetSprite(current);
            saveButton.interactable = false;
            SetStatus(null, infoColor);
        }

        public void Close() => gameObject.SetActive(false);

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            errorColor = palette.Get(Theming.ThemeRole.Error);
            infoColor = palette.Get(Theming.ThemeRole.Accent);
        }

        public void SetBusy(bool busy, string message = null)
        {
            saveButton.interactable = !busy && selected != null;
            cancelButton.interactable = !busy;
            if (closeButton != null) closeButton.interactable = !busy;
            foreach (var option in options) option.GetComponent<Button>().interactable = !busy;
            SetStatus(busy ? message : null, infoColor);
        }

        public void ShowError(string message) => SetStatus(message, errorColor);

        private void BuildOptions()
        {
            if (options.Count > 0) return;
            for (int i = grid.childCount - 1; i >= 0; i--) Destroy(grid.GetChild(i).gameObject);

            var layout = grid.GetComponent<GridLayoutGroup>();
            if (layout != null)
            {
                layout.cellSize = new Vector2(cellSize, cellSize);
                layout.spacing = new Vector2(spacing, spacing);
                layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                layout.constraintCount = columns;
                layout.childAlignment = TextAnchor.UpperCenter;
                layout.padding = new RectOffset(16, 16, 20, 20);
            }

            var source = ResolveCatalog();
            if (optionPrefab == null)
                Debug.LogError("[AvatarSelectionPanel] Option Prefab is not assigned; avatars can't be shown.");
            else if (source != null)
            {
                foreach (var option in source.Avatars)
                {
                    if (option?.sprite == null) continue;
                    var view = Instantiate(optionPrefab, grid);
                    view.name = "Avatar_" + (string.IsNullOrEmpty(option.id) ? option.sprite.name : option.id);
                    view.Bind(option);
                    view.Clicked += Select;
                    options.Add(view);
                    Theming.ThemeManager.ApplyTo(view.gameObject);
                }
            }
            if (emptyLabel != null) emptyLabel.gameObject.SetActive(options.Count == 0);
            if (options.Count == 0)
                Debug.LogWarning("[AvatarSelectionPanel] No avatars to show. Check Assets/Resources/AvatarCatalog.asset " +
                                 "(Idak Sawtak > Profile > Refresh Avatar Catalog).");
        }

        private AvatarCatalog ResolveCatalog()
        {
            if (catalog != null && catalog.Avatars.Count > 0) return catalog;
            var shared = AvatarCatalog.Load();
            if (shared != null && shared != catalog)
                Debug.Log("[AvatarSelectionPanel] Using Resources/AvatarCatalog (the panel's Catalog field was empty).");
            return shared != null ? shared : catalog;
        }

        private void Select(AvatarOptionView view)
        {
            if (selected != null) selected.SetSelected(false);
            selected = view;
            view.SetSelected(true);
            preview.SetSprite(view.Option.sprite);
            saveButton.interactable = true;
            SetStatus(null, infoColor);
        }

        private void SetStatus(string message, Color color)
        {
            if (statusLabel == null) return;
            statusLabel.text = message ?? string.Empty;
            statusLabel.color = color;
            statusLabel.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }
    }
}
