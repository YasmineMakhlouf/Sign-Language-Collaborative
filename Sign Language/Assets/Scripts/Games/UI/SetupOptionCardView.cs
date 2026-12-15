using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    [RequireComponent(typeof(Button))]
    public class SetupOptionCardView : MonoBehaviour
    {
        [Tooltip("easy / medium / hard for difficulty cards, watch_and_guess / see_and_sign for Speed Challenge modes.")]
        [SerializeField] private string option = "easy";
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text detailLabel;
        [SerializeField] private TMP_Text bestLabel;
        [SerializeField] private Image icon;

        private Button button;

        public string Option => option;
        public event Action<SetupOptionCardView> Clicked;

        private void Awake()
        {
            button = GetComponent<Button>();
            button.onClick.AddListener(() => Clicked?.Invoke(this));
        }

        public bool Interactable
        {
            set { if (button == null) button = GetComponent<Button>(); button.interactable = value; }
        }

        public void SetDetail(string text)
        {
            if (detailLabel != null) detailLabel.text = text ?? string.Empty;
        }

        public void SetBest(string text)
        {
            if (bestLabel == null) return;
            bestLabel.gameObject.SetActive(!string.IsNullOrEmpty(text));
            bestLabel.text = text ?? string.Empty;
        }
    }
}
