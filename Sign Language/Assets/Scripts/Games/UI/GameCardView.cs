using System;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class GameCardView : MonoBehaviour, IThemeable
    {
        [SerializeField] private GameId game;
        [SerializeField] private Button playButton;
        [SerializeField] private Button cardButton;
        [SerializeField] private TMP_Text playLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Image statusPill;
        [SerializeField] private GameObject lockBadge;
        [SerializeField] private CanvasGroup artGroup;

        private Color readyColor = new Color32(0x2E, 0x9B, 0x6A, 0xFF);
        private Color lockedColor = new Color32(0x4B, 0x43, 0x63, 0xFF);
        private Color onAccent = Color.white;
        private bool available;

        public GameId Game => game;
        public event Action<GameId> Clicked;

        private void Awake()
        {
            playButton.onClick.AddListener(() => Clicked?.Invoke(game));
            if (cardButton != null) cardButton.onClick.AddListener(() => Clicked?.Invoke(game));
        }

        public void Bind(GameAvailability availability, string readyText)
        {
            available = availability.Available;
            if (playLabel != null) playLabel.text = available ? "Play" : "View";
            if (statusLabel != null)
                statusLabel.text = available ? readyText
                    : game == GameId.CameraChallenge ? "Needs model"
                    : game == GameId.MissingLetter ? "Needs words" : "Needs signs";
            if (lockBadge != null) lockBadge.SetActive(!available);
            if (artGroup != null) artGroup.alpha = available ? 1f : 0.55f;
            Paint();
        }

        public void ApplyTheme(ThemePalette palette)
        {
            readyColor = palette.Get(ThemeRole.Success);
            lockedColor = palette.Get(ThemeRole.LockedShadow);
            onAccent = palette.Get(ThemeRole.OnAccent);
            Paint();
        }

        private void Paint()
        {
            if (statusPill != null) statusPill.color = available ? readyColor : lockedColor;
            if (statusLabel != null) statusLabel.color = onAccent;
        }
    }
}
