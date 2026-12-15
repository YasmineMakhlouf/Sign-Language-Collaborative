using SawtakBeidak.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AdminEntryView : MonoBehaviour, IScreenShownHandler
    {
        [SerializeField] private Button button;
        [SerializeField, Tooltip("What to show / hide (defaults to this GameObject's children so Start still runs).")]
        private GameObject content;

        private async void Start()
        {
            if (button == null) button = GetComponent<Button>();
            if (button != null) button.onClick.AddListener(() => SceneTransition.Push(SceneNames.AdminDashboard));
            SetVisible(false);
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this != null) Check();
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime) Check();
        }

        private async void Check()
        {
            var repository = AdminRepository.CreateDefault();
            if (repository == null || Supabase.SupabaseClient.Shared?.Auth.CurrentSession == null) { SetVisible(false); return; }
            var result = await repository.WhoAmIAsync();
            if (this == null) return;
            SetVisible(result.Success && (result.Value.role == "owner" || result.Value.role == "admin"));
        }

        private void SetVisible(bool visible)
        {
            var layout = GetComponent<LayoutElement>();
            if (layout != null) layout.ignoreLayout = !visible;
            if (content != null) content.SetActive(visible);
            var group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = visible ? 1f : 0f;
            group.blocksRaycasts = group.interactable = visible;
        }
    }
}
