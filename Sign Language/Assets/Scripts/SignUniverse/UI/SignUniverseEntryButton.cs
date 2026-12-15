using SawtakBeidak.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.SignUniverse.UI
{
    [RequireComponent(typeof(Button))]
    public class SignUniverseEntryButton : MonoBehaviour
    {
        private void Awake() => GetComponent<Button>().onClick.AddListener(Open);

        private static void Open()
        {
            if (SceneTransition.IsLoading) return;
            SceneTransition.Push(SceneNames.SignUniverse);
        }
    }
}
