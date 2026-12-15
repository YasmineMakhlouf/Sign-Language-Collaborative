using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    [RequireComponent(typeof(Toggle))]
    public class ToggleSwitch : MonoBehaviour, Theming.IThemeable
    {
        [SerializeField] private Image track;
        [SerializeField] private RectTransform knob;
        [SerializeField] private Color onColor = new Color32(0xA9, 0x7D, 0xFF, 0xFF);
        [SerializeField] private Color offColor = new Color32(0x4B, 0x3F, 0x66, 0xFF);
        [SerializeField] private float knobTravel = 32f;
        [SerializeField] private float animationSpeed = 12f;

        private Toggle toggle;
        private float position;

        public Toggle Toggle => toggle != null ? toggle : toggle = GetComponent<Toggle>();
        public bool IsOn => Toggle.isOn;

        private void Awake()
        {
            position = Toggle.isOn ? 1f : 0f;
            Apply(position);
        }

        public void SetIsOnWithoutNotify(bool value)
        {
            Toggle.SetIsOnWithoutNotify(value);
            position = value ? 1f : 0f;
            Apply(position);
        }

        private void Update()
        {
            float target = Toggle.isOn ? 1f : 0f;
            if (Mathf.Approximately(position, target)) return;
            position = Mathf.MoveTowards(position, target, Time.unscaledDeltaTime * animationSpeed);
            Apply(position);
        }

        public void ApplyTheme(Theming.ThemePalette palette)
        {
            onColor = palette.Get(Theming.ThemeRole.Current);
            offColor = palette.Get(Theming.ThemeRole.ToggleOff);
            Apply(position);
        }

        private void Apply(float t)
        {
            if (track != null) track.color = Color.Lerp(offColor, onColor, t);
            if (knob != null) knob.anchoredPosition = new Vector2(Mathf.Lerp(-knobTravel, knobTravel, t), knob.anchoredPosition.y);
        }
    }
}
