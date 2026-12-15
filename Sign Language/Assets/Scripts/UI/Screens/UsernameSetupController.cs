using System.Collections;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Core;
using SawtakBeidak.Profile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SawtakBeidak.Localization;

namespace SawtakBeidak.UI.Screens
{
    public class UsernameSetupController : MonoBehaviour, IBackHandler
    {
        [SerializeField] private FormField usernameField;
        [SerializeField] private TMP_Text statusLabel;
        [SerializeField] private Button continueButton;
        [SerializeField] private GameObject busyIndicator;
        [SerializeField] private Color okColor = new Color32(0x7E, 0xE2, 0xA8, 0xFF);
        [SerializeField] private Color errorColor = new Color32(0xFF, 0x7A, 0x8A, 0xFF);
        [SerializeField] private Color infoColor = new Color32(0xD7, 0xCC, 0xF0, 0xFF);

        private Coroutine checkRoutine;
        private int version;
        private string availableName;
        private bool saving;

        private void Awake()
        {
            usernameField.Input.onValidateInput = (text, index, c) => char.IsLetterOrDigit(c) || c == '_' ? c : '\0';
            usernameField.Input.onValueChanged.AddListener(_ => OnTyping());
            usernameField.Input.onSubmit.AddListener(submitted => { if (continueButton.interactable) _ = ContinueAsync(); });
            continueButton.onClick.AddListener(() => _ = ContinueAsync());
            SetStatus("3–20 letters, numbers or _, starting with a letter. You can change it later in Edit Profile.", infoColor);
            continueButton.interactable = false;
            if (busyIndicator != null) busyIndicator.SetActive(false);
        }

        private async void Start()
        {
            var auth = AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;
            if (Supabase.SupabaseClient.Shared?.Auth.CurrentSession == null)
            {
                SceneTransition.LoadScene(SceneNames.Welcome);
                return;
            }
            if (await UsernameSetupService.CheckAsync() == UsernameSetupService.Status.Done && this != null)
                _ = AppEntry.OpenHomeAsync();
        }

        public bool HandleBack() => true;

        private void OnTyping()
        {
            availableName = null;
            continueButton.interactable = false;
            usernameField.ClearError();
            if (checkRoutine != null) StopCoroutine(checkRoutine);
            checkRoutine = StartCoroutine(CheckSoon(++version));
        }

        private IEnumerator CheckSoon(int v)
        {
            yield return new WaitForSecondsRealtime(0.4f);
            string name = ProfileValidator.NormalizeUsername(usernameField.Value);
            string local = ProfileValidator.ValidateUsername(name);
            if (local != null)
            {
                SetStatus(name == null ? "Please choose a username." : local, errorColor);
                yield break;
            }
            SetStatus("Checking…", infoColor);
            var task = UsernameSetupService.CheckAvailabilityAsync(name);
            while (!task.IsCompleted) yield return null;
            if (v != version) yield break;
            string result = task.Result;
            if (result == "available")
            {
                availableName = name;
                SetStatus(Loc.T("@{0} is available", name), okColor);
                continueButton.interactable = !saving;
            }
            else SetStatus(result == null ? "Couldn't check right now. Check your connection." : UsernameSetupService.Message(result), errorColor);
        }

        private async Task ContinueAsync()
        {
            if (saving || string.IsNullOrEmpty(availableName)) return;
            saving = true;
            continueButton.interactable = false;
            usernameField.SetInteractable(false);
            if (busyIndicator != null) busyIndicator.SetActive(true);
            string error = await UsernameSetupService.ChooseAsync(availableName);
            if (this == null) return;
            saving = false;
            if (busyIndicator != null) busyIndicator.SetActive(false);
            usernameField.SetInteractable(true);
            if (error != null)
            {
                usernameField.SetError(error);
                SetStatus(error, errorColor);
                availableName = null;
                return;
            }
            SetStatus(Loc.T("Welcome, @{0}!", usernameField.TrimmedValue.TrimStart('@')), okColor);
            _ = AppEntry.OpenHomeAsync();
        }

        private void SetStatus(string text, Color color)
        {
            LocalizedText.Set(statusLabel, text ?? string.Empty);
            statusLabel.color = color;
        }
    }
}
