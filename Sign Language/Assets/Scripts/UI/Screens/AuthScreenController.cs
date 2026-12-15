using System;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.UI.Screens
{
    public abstract class AuthScreenController : ScreenController
    {
        protected const string NotConnectedMessage =
            "Accounts aren't connected yet. This will work once Supabase is set up.";

        [SerializeField] private Button backButton;
        [SerializeField] private TMP_Text statusLabel;

        private bool isBusy;

        protected bool IsBusy => isBusy;

        protected override string BackScene => SceneNames.Welcome;

        protected virtual void Awake()
        {
            backButton.onClick.AddListener(GoBack);
            ClearStatus();
        }

        protected override void Update()
        {
            if (!isBusy) base.Update();
        }

        protected void ShowStatus(string message, Color color)
        {
            LocalizedText.Set(statusLabel, message ?? string.Empty);
            statusLabel.color = color;
            statusLabel.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        protected void ClearStatus() => ShowStatus(null, UITheme.Info);

        protected abstract void SetFormInteractable(bool interactable);

        protected async void RunAuthRequest(Func<IAuthService, Task<AuthResult>> request, Action<AuthResult> onSuccess,
            Action<AuthResult> onFailure = null, string busyMessage = "Please wait…")
        {
            if (isBusy) return;

            if (!AuthServices.IsConfigured)
            {
                ShowStatus(NotConnectedMessage, UITheme.Info);
                return;
            }

            isBusy = true;
            SetFormInteractable(false);
            ShowStatus(busyMessage, UITheme.Info);

            AuthResult result;
            try
            {
                result = await request(AuthServices.Current);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                result = AuthResult.Fail("Something went wrong. Please check your connection and try again.");
            }

            if (this == null) return;

            isBusy = false;
            SetFormInteractable(true);

            if (result.Success)
            {
                ClearStatus();
                onSuccess?.Invoke(result);
            }
            else if (onFailure != null)
            {
                ClearStatus();
                onFailure(result);
            }
            else
            {
                ShowStatus(result.Message ?? "Something went wrong. Please try again.", UITheme.Error);
            }
        }

        protected void OnAuthenticated(string messageWhileNoRoadmap)
        {
            var session = Supabase.SupabaseClient.Shared?.Auth.CurrentSession;
            if (AppFlow.AuthOpensRoadmap && session != null && Application.CanStreamedLevelBeLoaded(SceneNames.Roadmap))
            {
                SetFormInteractable(false);
                _ = AppEntry.OpenHomeAsync();
            }
            else
                ShowStatus(messageWhileNoRoadmap, UITheme.Success);
        }
    }
}
