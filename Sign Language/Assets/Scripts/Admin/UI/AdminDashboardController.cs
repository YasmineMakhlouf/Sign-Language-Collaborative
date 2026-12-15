using System;
using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public class AdminDashboardController : MonoBehaviour, IScreenShownHandler, IBackHandler
    {
        public static readonly Color ActiveColor = new Color32(0x4E, 0xB8, 0x7C, 0xFF);
        public static readonly Color WarnColor = new Color32(0xE0, 0xA1, 0x3A, 0xFF);
        public static readonly Color DangerColor = new Color32(0xE0, 0x56, 0x6A, 0xFF);
        public static readonly Color NeutralColor = new Color32(0x6C, 0x55, 0xA6, 0xFF);
        public static readonly Color InfoColor = new Color32(0x9B, 0x6B, 0xF2, 0xFF);

        [Header("Header")]
        [SerializeField] private Button backButton;
        [SerializeField] private TMP_Text roleLabel;
        [SerializeField] private Button refreshButton;

        [Header("Navigation")]
        [SerializeField] private AdminChipGroup navigation;
        [SerializeField] private AdminSection[] sections;
        [SerializeField] private string[] sectionKeys;

        [Header("Shared")]
        [SerializeField] private AdminListRowView rowPrefab;
        [SerializeField] private AdminTextCardView textCardPrefab;
        [SerializeField] private AdminMeterRowView meterPrefab;
        [SerializeField] private UserDetailPanel userPanel;
        [SerializeField] private ReportDetailPanel reportPanel;
        [SerializeField] private AdminDialog dialog;
        [SerializeField] private ToastView toast;
        [SerializeField] private GameObject accessDenied;
        [SerializeField] private TMP_Text accessDeniedLabel;
        [SerializeField] private GameObject startupLoading;

        public AdminRepository Repository { get; private set; }
        public string Role { get; private set; }
        public bool IsOwner => Role == "owner";
        public string MyUserId { get; private set; }
        public AdminListRowView RowPrefab => rowPrefab;
        public AdminUserCache Users { get; } = new AdminUserCache();
        public AdminTextCardView TextCardPrefab => textCardPrefab;
        public AdminMeterRowView MeterPrefab => meterPrefab;
        public AdminDialog Dialog => dialog;

        private string currentKey;
        private float[] refreshedAt;
        private const float StaleSeconds = 45f;
        private bool swipeTracking;
        private Vector2 swipeStart;
        private float swipeStartTime;
        private readonly System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult> swipeHits =
            new System.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>();

        private void Awake()
        {
            backButton.onClick.AddListener(GoBack);
            if (refreshButton != null) refreshButton.onClick.AddListener(() => RefreshCurrent());
            navigation.Changed += Show;
            foreach (var s in sections) s.gameObject.SetActive(false);
            userPanel.gameObject.SetActive(false);
            reportPanel.gameObject.SetActive(false);
            dialog.gameObject.SetActive(false);
            accessDenied.SetActive(false);
        }

        private async void Start()
        {
            if (startupLoading != null) startupLoading.SetActive(true);
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;

            Repository = AdminRepository.CreateDefault();
            MyUserId = SupabaseClient.Shared?.Auth.CurrentSession?.userId;
            if (Repository == null || MyUserId == null)
            {
                Deny("Please log in with the owner account.");
                return;
            }

            var me = await Repository.WhoAmIAsync();
            if (this == null) return;
            if (startupLoading != null) startupLoading.SetActive(false);
            if (!me.Success)
            {
                Deny(AdminText.Error(me.Error));
                return;
            }
            if (me.Value.role != "owner" && me.Value.role != "admin")
            {
                Deny("This area is only for the app owner.");
                return;
            }

            Role = me.Value.role;
            roleLabel.text = (IsOwner ? "Owner" : "Admin") + " · @" + (me.Value.username ?? "you");
            userPanel.Initialize(this);
            reportPanel.Initialize(this);
            foreach (var s in sections) s.Initialize(this);
            Show(navigation.Value ?? sectionKeys[0]);
        }

        private void Deny(string message)
        {
            if (startupLoading != null) startupLoading.SetActive(false);
            accessDenied.SetActive(true);
            accessDenied.transform.SetAsLastSibling();
            if (accessDeniedLabel != null) accessDeniedLabel.text = message;
            foreach (var s in sections) s.gameObject.SetActive(false);
            navigation.gameObject.SetActive(false);
        }

        public void Show(string key)
        {
            if (Repository == null || Role == null) return;
            int index = Array.IndexOf(sectionKeys, key);
            if (index < 0) return;
            if (refreshedAt == null || refreshedAt.Length != sections.Length) refreshedAt = new float[sections.Length];
            bool same = currentKey == key;
            currentKey = key;
            navigation.Select(key);
            for (int i = 0; i < sections.Length; i++)
                if (sections[i].gameObject.activeSelf != (i == index)) sections[i].gameObject.SetActive(i == index);
            bool stale = refreshedAt[index] <= 0f || Time.unscaledTime - refreshedAt[index] > StaleSeconds;
            if (same || stale) RefreshAt(index);
        }

        private void RefreshAt(int index)
        {
            if (index < 0 || index >= sections.Length) return;
            if (refreshedAt == null || refreshedAt.Length != sections.Length) refreshedAt = new float[sections.Length];
            refreshedAt[index] = Time.unscaledTime;
            sections[index].Refresh();
        }

        private void RefreshCurrent() => RefreshAt(Array.IndexOf(sectionKeys, currentKey));

        private void ShowRelative(int step)
        {
            int index = Array.IndexOf(sectionKeys, currentKey);
            int next = Mathf.Clamp(index + step, 0, sectionKeys.Length - 1);
            if (next != index) Show(sectionKeys[next]);
        }

        private void Update()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !SceneTransition.BackHandledThisFrame && !SceneTransition.IsLoading)
            {
                SceneTransition.MarkBackHandled();
                GoBack();
            }
            if (Repository == null || Role == null || sections == null || sections.Length == 0) return;
            var pointer = UnityEngine.InputSystem.Pointer.current;
            if (pointer == null) return;
            Vector2 position = pointer.position.ReadValue();
            if (pointer.press.wasPressedThisFrame)
            {
                swipeTracking = !dialog.IsOpen && !userPanel.IsOpen && !reportPanel.IsOpen && StartsOnSections(position);
                swipeStart = position;
                swipeStartTime = Time.unscaledTime;
            }
            else if (swipeTracking && pointer.press.wasReleasedThisFrame)
            {
                swipeTracking = false;
                Vector2 delta = position - swipeStart;
                float needed = Mathf.Max(120f, Screen.width * 0.22f);
                if (Time.unscaledTime - swipeStartTime > 0.7f || Mathf.Abs(delta.x) < needed || Mathf.Abs(delta.x) < Mathf.Abs(delta.y) * 2f) return;
                int step = delta.x < 0f ? 1 : -1;
                if (Localization.Loc.IsRtl) step = -step;
                ShowRelative(step);
            }
        }

        private bool StartsOnSections(Vector2 position)
        {
            var area = sections[0].transform.parent as RectTransform;
            if (area == null) return false;
            var canvas = area.GetComponentInParent<Canvas>();
            var cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.RectangleContainsScreenPoint(area, position, cam)) return false;
            var events = UnityEngine.EventSystems.EventSystem.current;
            if (events == null) return true;
            swipeHits.Clear();
            events.RaycastAll(new UnityEngine.EventSystems.PointerEventData(events) { position = position }, swipeHits);
            if (swipeHits.Count == 0 || swipeHits[0].gameObject == null) return true;
            var hit = swipeHits[0].gameObject;
            if (hit.GetComponentInParent<TMP_InputField>() != null) return false;
            for (var t = hit.transform; t != null && t != area; t = t.parent)
            {
                var scroller = t.GetComponent<ScrollRect>();
                if (scroller != null && scroller.horizontal && scroller.content != null && scroller.viewport != null
                    && scroller.content.rect.width > scroller.viewport.rect.width + 1f) return false;
            }
            return true;
        }

        private AdminSection CurrentSection()
        {
            int index = Array.IndexOf(sectionKeys, currentKey);
            return index >= 0 ? sections[index] : null;
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime) RefreshCurrent();
        }

        public bool HandleBack()
        {
            if (dialog.IsOpen) dialog.Close();
            else if (reportPanel.IsOpen) reportPanel.Close();
            else if (userPanel.IsOpen) userPanel.Close();
            else return false;
            return true;
        }

        private void GoBack()
        {
            if (HandleBack()) return;
            if (SceneTransition.CanPop) SceneTransition.Pop();
            else SceneTransition.LoadScene(SceneNames.Roadmap);
        }

        public void OpenUser(string userId)
        {
            if (string.IsNullOrEmpty(userId)) return;
            Users.TryGet(userId, out var cached);
            userPanel.Show(userId, cached);
        }

        public void OpenReport(string reportId)
        {
            if (string.IsNullOrEmpty(reportId)) return;
            reportPanel.Show(reportId);
        }

        public void DataChanged()
        {
            if (refreshedAt != null) for (int i = 0; i < refreshedAt.Length; i++) refreshedAt[i] = 0f;
            RefreshCurrent();
        }

        public void Toast(string message, bool error = false)
        {
            if (toast == null) return;
            toast.transform.SetAsLastSibling();
            toast.Show(message, error ? ToastView.Kind.Error : ToastView.Kind.Success);
        }

        public static Color StatusColor(string status)
        {
            switch (status)
            {
                case "active": return ActiveColor;
                case "suspended": return WarnColor;
                case "banned": case "deleted": return DangerColor;
                default: return NeutralColor;
            }
        }

        public static Color ReportColor(string status)
        {
            switch (status)
            {
                case "open": return DangerColor;
                case "under_review": return WarnColor;
                case "actioned": return InfoColor;
                case "dismissed": return NeutralColor;
                default: return ActiveColor;
            }
        }

        public async Task<string> Run<T>(Task<SupabaseResult<T>> call, string success)
        {
            var result = await call;
            if (!result.Success) return AdminText.Error(result.Error);
            Toast(success);
            DataChanged();
            return null;
        }
    }
}
