using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Profile.UI
{
    public class Spinner : MonoBehaviour
    {
        [SerializeField] private float degreesPerSecond = -300f;

        private void Update() => transform.Rotate(0f, 0f, degreesPerSecond * Time.unscaledDeltaTime);
    }
}
