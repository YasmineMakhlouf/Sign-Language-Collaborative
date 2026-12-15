using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    public class StatItemView : MonoBehaviour
    {
        [SerializeField] private TMP_Text valueLabel;
        [SerializeField] private TMP_Text captionLabel;

        public void Set(string value, string caption = null)
        {
            if (valueLabel != null) valueLabel.text = value;
            if (captionLabel != null && caption != null) captionLabel.text = caption;
        }
    }
}
