using System;
using System.Collections.Generic;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AdminStatCardView : MonoBehaviour
    {
        [SerializeField] private string key;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text valueLabel;
        [SerializeField] private TMP_Text captionLabel;

        public string Key => key;

        public void Set(string value, string caption = null)
        {
            valueLabel.text = value;
            if (captionLabel != null)
            {
                captionLabel.text = caption ?? string.Empty;
                captionLabel.gameObject.SetActive(!string.IsNullOrEmpty(caption));
            }
        }
    }
}
