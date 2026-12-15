using System;
using System.Collections.Generic;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AdminMeterRowView : MonoBehaviour
    {
        [SerializeField] private TMP_Text label;
        [SerializeField] private TMP_Text valueLabel;
        [SerializeField] private Image fill;

        public void Set(string text, string value, float fraction)
        {
            label.text = text;
            valueLabel.text = value;
            fill.fillAmount = Mathf.Clamp01(fraction);
        }
    }
}
