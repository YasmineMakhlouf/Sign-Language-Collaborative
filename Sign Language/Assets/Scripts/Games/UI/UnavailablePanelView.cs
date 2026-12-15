using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class UnavailablePanelView : MonoBehaviour
    {
        [SerializeField] private TMP_Text reasonLabel;
        [SerializeField] private Button backButton;

        public event Action BackClicked;

        private void Awake() => backButton.onClick.AddListener(() => BackClicked?.Invoke());

        public void Show(string reason)
        {
            gameObject.SetActive(true);
            reasonLabel.text = reason;
        }

        public void Hide() => gameObject.SetActive(false);
    }
}
