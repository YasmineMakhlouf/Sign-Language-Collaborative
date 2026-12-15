using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Games
{
    public class MissingLetterLevelCardView : MonoBehaviour
    {
        [SerializeField] private Button button;
        [SerializeField] private Image picture;
        [SerializeField] private GameObject lockedDim;
        [SerializeField] private GameObject lockBadge;
        [SerializeField] private GameObject stars;
        [SerializeField] private TMP_Text levelLabel;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private CanvasGroup textGroup;

        public event Action<MissingLetterLevelCardView> Clicked;
        public int Index { get; set; }

        private void Awake()
        {
            if (button != null) button.onClick.AddListener(() => Clicked?.Invoke(this));
        }

        public void Bind(int level, string title, Sprite image, bool unlocked, bool completed)
        {
            gameObject.SetActive(true);
            if (picture != null)
            {
                picture.sprite = image;
                picture.enabled = image != null;
                picture.preserveAspect = true;
            }
            if (levelLabel != null) levelLabel.text = "Level " + level;
            if (titleLabel != null) titleLabel.text = title;
            if (lockedDim != null) lockedDim.SetActive(!unlocked);
            if (lockBadge != null) lockBadge.SetActive(!unlocked);
            if (stars != null) stars.SetActive(unlocked && completed);
            if (statusLabel != null) statusLabel.text = !unlocked ? "Locked" : completed ? "Completed · Play again" : "Play";
            if (textGroup != null) textGroup.alpha = unlocked ? 1f : 0.75f;

            var label = GetComponent<UI.AccessibleLabel>();
            if (label != null)
                label.Text = $"Level {level}, {title}, " + (!unlocked ? "locked" : completed ? "completed" : "unlocked");
        }
    }
}
