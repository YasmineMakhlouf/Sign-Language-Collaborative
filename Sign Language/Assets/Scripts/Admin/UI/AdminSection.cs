using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Admin.UI
{
    public abstract class AdminSection : MonoBehaviour
    {
        [SerializeField] protected GameObject loadingIndicator;
        [SerializeField] protected TMP_Text stateLabel;

        protected AdminDashboardController Dashboard { get; private set; }
        protected AdminRepository Repo => Dashboard.Repository;
        protected bool Loaded { get; set; }

        public void Initialize(AdminDashboardController dashboard)
        {
            Dashboard = dashboard;
            OnInitialize();
        }

        protected virtual void OnInitialize() { }

        public abstract void Refresh();

        protected void ShowLoading(bool loading)
        {
            if (loadingIndicator != null) loadingIndicator.SetActive(loading);
        }

        protected void ShowState(string message)
        {
            if (stateLabel == null) return;
            stateLabel.text = message ?? string.Empty;
            stateLabel.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        protected static void Clear(RectTransform root)
        {
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; i--) Destroy(root.GetChild(i).gameObject);
        }

        protected T Spawn<T>(T prefab, RectTransform root) where T : Component
        {
            var item = Instantiate(prefab, root);
            Theming.ThemeManager.ApplyTo(item.gameObject);
            return item;
        }

        protected AdminListRowView Row(RectTransform root, string title, string subtitle, string meta, string badge, Color badgeColor,
            Action<AdminListRowView> onClick, string action = null, Action<AdminListRowView> onAction = null)
        {
            var row = Spawn(Dashboard.RowPrefab, root);
            row.Bind(title, subtitle, meta, badge, badgeColor, action, onClick != null);
            if (onClick != null) row.Clicked += onClick;
            if (onAction != null) row.ActionClicked += onAction;
            return row;
        }

        protected AdminTextCardView Card(RectTransform root, string header, string body, bool highlight = false)
        {
            var card = Spawn(Dashboard.TextCardPrefab, root);
            card.Set(header, body, highlight);
            return card;
        }

        protected void OnTyping(TMP_InputField input, Action changed)
        {
            if (input == null) return;
            Coroutine pending = null;
            input.onValueChanged.AddListener(_ =>
            {
                if (pending != null) StopCoroutine(pending);
                pending = StartCoroutine(After(0.4f, changed));
            });
        }

        private static System.Collections.IEnumerator After(float seconds, Action action)
        {
            yield return new WaitForSecondsRealtime(seconds);
            action();
        }
    }
}
