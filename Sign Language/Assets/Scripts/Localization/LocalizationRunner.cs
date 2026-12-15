using UnityEngine;

namespace SawtakBeidak.Localization
{
    [DefaultExecutionOrder(10000)]
    [AddComponentMenu("")]
    public class LocalizationRunner : MonoBehaviour
    {
        private void LateUpdate() => LocalizationRuntime.Tick();
    }
}
