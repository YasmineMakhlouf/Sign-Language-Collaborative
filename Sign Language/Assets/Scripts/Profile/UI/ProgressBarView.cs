using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    public class ProgressBarView : MonoBehaviour
    {
        [SerializeField] private RectTransform fill;
        [SerializeField] private float minimumVisible = 0.04f;

        public void SetProgress(float value)
        {
            if (fill == null) return;
            value = Mathf.Clamp01(value);
            fill.gameObject.SetActive(value > 0f);
            fill.anchorMin = new Vector2(0f, 0f);
            fill.anchorMax = new Vector2(value > 0f ? Mathf.Max(value, minimumVisible) : 0f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
        }
    }
}
