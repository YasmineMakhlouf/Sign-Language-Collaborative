using System;
using System.Collections;
using System.Collections.Generic;
using SawtakBeidak.Core;
using SawtakBeidak.Supabase;
using UnityEngine;

namespace SawtakBeidak.Gamification
{
    public sealed class AchievementCelebration : MonoBehaviour
    {
        public const string PopupResource = "UI/AchievementPopup";

        [Serializable] private class Unlocked { public string code; public string title; public string description; public string icon; public int xp_reward; public int gems = -1; }
        [Serializable] private class SyncResult { public bool ok; public Unlocked[] uncelebrated; }

        private static AchievementCelebration instance;

        public static event Action GemsChanged;

        private readonly Queue<Unlocked> queue = new Queue<Unlocked>();
        private readonly HashSet<string> queued = new HashSet<string>();
        private bool checkQueued;
        private bool showing;
        private Canvas canvas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            GemsChanged = null;
        }

        public static void CheckSoon(float delay = 0.6f)
        {
            if (SupabaseClient.Shared?.Auth.CurrentSession == null) return;
            var host = Ensure();
            if (host.checkQueued) return;
            host.checkQueued = true;
            host.StartCoroutine(host.CheckAfter(delay));
        }

        private static AchievementCelebration Ensure()
        {
            if (instance != null) return instance;
            var go = new GameObject("[AchievementCelebration]", typeof(RectTransform));
            DontDestroyOnLoad(go);
            instance = go.AddComponent<AchievementCelebration>();
            instance.canvas = go.AddComponent<Canvas>();
            instance.canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            instance.canvas.sortingOrder = short.MaxValue - 3;
            var scaler = go.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;
            go.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            return instance;
        }

        private IEnumerator CheckAfter(float delay)
        {
            yield return new WaitForSecondsRealtime(delay);
            checkQueued = false;
            var client = SupabaseClient.Shared;
            if (client?.Auth.CurrentSession == null) yield break;
            var task = client.Database.RpcAsync("sync_achievements", "{}");
            while (!task.IsCompleted) yield return null;
            if (!task.Result.Success) yield break;
            SyncResult result = null;
            try { result = JsonUtility.FromJson<SyncResult>(task.Result.Value); } catch (Exception) { }
            if (result?.uncelebrated == null) yield break;
            foreach (var item in result.uncelebrated)
                if (item != null && !string.IsNullOrEmpty(item.code) && queued.Add(item.code)) queue.Enqueue(item);
            if (!showing && queue.Count > 0) StartCoroutine(ShowQueue());
        }

        private IEnumerator ShowQueue()
        {
            showing = true;
            while (queue.Count > 0)
            {
                while (SceneTransition.IsLoading || SceneTransition.CurrentScene == SceneNames.Lesson || SceneTransition.CurrentScene == SceneNames.Quiz)
                    yield return null;
                var item = queue.Dequeue();
                bool closed = false;
                var prefab = Resources.Load<AchievementPopupView>(PopupResource);
                if (prefab != null)
                {
                    var popup = Instantiate(prefab, transform, false);
                    Theming.ThemeManager.ApplyTo(popup.gameObject);
                    UI.TextScaler.Apply(popup.gameObject);
                    popup.Show(item.title, item.description, item.icon, item.xp_reward, item.gems < 0 ? 0 : item.gems, () => closed = true);
                    while (!closed && popup != null) yield return null;
                }
                else
                {
                    SoundManager.Play(Sfx.Achievement);
                    UI.AppToast.ShowAfterNavigation(Localization.Loc.T("Achievement unlocked: {0}", Localization.Loc.T(item.title)) + (item.gems > 0 ? "  " + Localization.Loc.T("+{0} Gems", item.gems) : ""));
                    yield return new WaitForSecondsRealtime(4f);
                }
                UI.ScreenReaderBridge.Announce(Localization.Loc.T("Achievement unlocked: {0}", Localization.Loc.T(item.title)));
                _ = MarkCelebratedAsync(item.code);
                GemsChanged?.Invoke();
            }
            showing = false;
        }

        private static async System.Threading.Tasks.Task MarkCelebratedAsync(string code)
        {
            var client = SupabaseClient.Shared;
            if (client == null) return;
            var body = SupabaseDatabase.BuildJsonObject(new[] { new KeyValuePair<string, object>("p_codes", new[] { code }) });
            var result = await client.Database.RpcAsync("mark_achievements_celebrated", body);
            if (!result.Success) Debug.LogWarning("[Achievements] Couldn't save that the celebration was shown: " + result.Error);
        }
    }
}
