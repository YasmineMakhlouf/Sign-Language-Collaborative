using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.Roadmap
{
    [DisallowMultipleComponent]
    public class UnitCardView : MonoBehaviour
    {
        [Header("Content")]
        [SerializeField] private int unitNumber = 1;
        [SerializeField] private string title = "Unit 1";
        [SerializeField] private string subtitle = "Numbers";
        [SerializeField] private bool unlocked;
        [SerializeField] private Sprite iconSprite;
        [SerializeField] private string iconText = "";

        [Header("Parts")]
        [SerializeField] private Button button;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text subtitleLabel;
        [SerializeField] private Image iconImage;
        [SerializeField] private TMP_Text iconLabel;
        [SerializeField] private GameObject lockIcon;
        [SerializeField] private GameObject chevron;

        public event Action<UnitCardView> Clicked;

        public int UnitNumber => unitNumber;
        public bool Unlocked => unlocked;

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
            Apply();
        }

        public void SetData(int unit, string newTitle, string newSubtitle, bool isUnlocked, Sprite icon, string text)
        {
            unitNumber = unit;
            title = newTitle;
            subtitle = newSubtitle;
            unlocked = isUnlocked;
            iconSprite = icon;
            iconText = text;
            Apply();
        }

        public void SetContent(string newTitle, string newSubtitle, bool isUnlocked)
        {
            title = newTitle;
            subtitle = newSubtitle;
            unlocked = isUnlocked;
            Apply();
        }

        public void Apply()
        {
            if (titleLabel != null) LocalizedText.Set(titleLabel, title);
            if (subtitleLabel != null) LocalizedText.Set(subtitleLabel, subtitle);

            bool useText = !string.IsNullOrEmpty(iconText);
            if (iconLabel != null)
            {
                iconLabel.text = iconText;
                iconLabel.gameObject.SetActive(useText);
            }
            if (iconImage != null)
            {
                iconImage.sprite = iconSprite;
                iconImage.gameObject.SetActive(!useText && iconSprite != null);
            }

            if (lockIcon != null) lockIcon.SetActive(!unlocked);
            if (chevron != null) chevron.SetActive(unlocked);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) Apply(); };
        }
#endif
    }
}
