using SawtakBeidak.Core;
using SawtakBeidak.Localization;
using SawtakBeidak.Profile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.Roadmap
{
    public class RoadmapHeaderView : MonoBehaviour, IScreenShownHandler, ILayoutDirectionAware
    {
        [Header("Placeholder values")]
        [SerializeField, Min(0)] private int streak = 12;
        [SerializeField, Min(0)] private int gems = 320;

        [Header("Parts")]
        [SerializeField] private TMP_Text streakLabel;
        [SerializeField, Tooltip("Shows the learner's gem balance (gems, not XP).")] private TMP_Text gemsLabel;
        [SerializeField, Tooltip("Tapping the streak opens the streak freeze when a day was missed (added by Apply App Update).")]
        private Button streakButton;
        [SerializeField] private Color frozenColor = new Color32(0x7F, 0xD3, 0xFF, 0xFF);
        [SerializeField] private Button avatarButton;
        [SerializeField, Tooltip("Image inside the avatar button that shows the user's avatar.")]
        private Image avatarImage;

        [Header("Layout")]
        [SerializeField, Tooltip("On: the header places its parts from the numbers below (Arabic mirrors them). " +
                                 "Off: your Scene view positions are kept and only mirrored for Arabic.")]
        private bool arrangeAutomatically = true;
        [SerializeField] private float sideMargin = 40f;
        [SerializeField] private float avatarMargin = 44f;
        [SerializeField] private float avatarSize = 132f;
        [SerializeField] private float avatarTop = 22f;
        [SerializeField] private float logoSize = 120f;
        [SerializeField] private float titleGap = 18f;
        [SerializeField] private float titleTop = 30f;
        [SerializeField] private float titleHeight = 82f;
        [SerializeField] private float taglineTop = 116f;
        [SerializeField] private float taglineHeight = 40f;
        [SerializeField, Range(0.3f, 1f)] private float titleMinScale = 0.55f;
        [SerializeField, Range(0.3f, 1f)] private float taglineMinScale = 0.7f;
        [SerializeField] private float rowTwoTop = 164f;
        [SerializeField] private float counterHeight = 84f;
        [SerializeField] private float counterGap = 16f;
        [SerializeField] private float iconSize = 88f;
        [SerializeField] private float iconGap = 20f;

        private void Awake()
        {
            ArrangeHeader();
            FindAvatarImage();
            if (avatarImage != null) Theming.ThemedGraphic.Exclude(avatarImage.gameObject);
            EnsureAvatarMask();

            if (avatarButton != null) avatarButton.onClick.AddListener(() => ProfileNavigation.OpenOwnProfile());
            if (Application.isPlaying)
            {
                if (streakButton == null)
                {
                    var counter = transform.Find("StreakCounter");
                    if (counter != null && counter.GetComponent<Graphic>() != null)
                        streakButton = counter.GetComponent<Button>() ?? counter.gameObject.AddComponent<Button>();
                }
                if (streakButton != null) streakButton.onClick.AddListener(OnStreakTapped);
                Gamification.AchievementCelebration.GemsChanged += OnGemsChanged;
            }
            ShowAvatar(null);
            Apply();

            if (Application.isPlaying)
            {
                if (streakLabel != null) streakLabel.text = "–";
                if (gemsLabel != null) gemsLabel.text = "–";
            }
        }

        private float arrangedWidth = -1f;
        private bool arrangedRtl, listening, previewRtl;

        public bool ArrangesAutomatically => arrangeAutomatically;

        public void ArrangeFromLayoutNumbers()
        {
            var header = transform as RectTransform;
            if (header == null || header.rect.width <= 0f) return;
            Arrange(header.rect.width, false);
            arrangedWidth = -1f;
        }

        public void ShowEditorPreview(bool rtl)
        {
            previewRtl = rtl;
            ShowDefaultAvatar();
            EnsureAvatarMask();
            ArrangeHeader(force: true);
        }

        public void ShowDefaultAvatar()
        {
            FindAvatarImage();
            ShowAvatar(null);
        }

        public Mask EnsureAvatarMask()
        {
            if (avatarButton == null || avatarButton.GetComponent<Image>() == null) return null;
            var mask = avatarButton.GetComponent<Mask>();
            if (mask != null) return mask;
            mask = avatarButton.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;
            return mask;
        }

        private void FindAvatarImage()
        {
            if (avatarImage != null || avatarButton == null) return;
            var child = avatarButton.transform.Find("AvatarPlaceholder");
            if (child != null) avatarImage = child.GetComponent<Image>();
        }

        private void OnEnable()
        {
            if (!listening) { Loc.Changed += OnLanguageChanged; listening = true; }
        }

        private void OnDisable()
        {
            if (listening) { Loc.Changed -= OnLanguageChanged; listening = false; }
        }

        private void OnDestroy()
        {
            if (Application.isPlaying) Gamification.AchievementCelebration.GemsChanged -= OnGemsChanged;
        }

        private void OnGemsChanged()
        {
            if (this != null && isActiveAndEnabled) _ = LoadStreakAsync();
        }

        private void OnLanguageChanged() => ArrangeHeader(force: true);

        private void OnRectTransformDimensionsChange()
        {
            if (isActiveAndEnabled) ArrangeHeader();
        }

        private void ArrangeHeader(bool force = false)
        {
            var header = transform as RectTransform;
            if (header == null) return;
            float width = header.rect.width;
            bool rtl = Application.isPlaying ? Loc.IsRtl : previewRtl;
            if (width <= 0f || (!force && Mathf.Approximately(width, arrangedWidth) && rtl == arrangedRtl)) return;
            arrangedWidth = width;
            arrangedRtl = rtl;

            if (arrangeAutomatically) Arrange(width, rtl);
            else MirrorChildren(rtl);

            MirrorInside("StreakCounter", rtl, "FlameIcon", "FlameInner", "Value");
            MirrorInside("GemsCounter", rtl, "GemIcon", "Value");
            var badge = transform.Find("NotificationsButton/Badge") as RectTransform;
            if (badge != null) Mirror(badge, rtl);
        }

        private void Arrange(float width, bool rtl)
        {
            Place("AvatarButton", rtl, false, avatarMargin, avatarTop, avatarSize, avatarSize);
            Place("Logo", rtl, true, sideMargin, avatarTop + (avatarSize - logoSize) / 2f, logoSize, logoSize);
            float textStart = sideMargin + logoSize + titleGap;
            float textEnd = Mathf.Min(avatarMargin + avatarSize + 24f, width - textStart - 120f);
            PlaceAcross("Title", rtl, textStart, textEnd, titleTop, titleHeight);
            PlaceAcross("Tagline", rtl, textStart, textEnd, taglineTop, taglineHeight);
            FitText("Title", titleMinScale);
            FitText("Tagline", taglineMinScale);

            float streakWidth = SizeOf("StreakCounter", 160f), gemsWidth = SizeOf("GemsCounter", 180f);
            Place("StreakCounter", rtl, true, sideMargin, rowTwoTop, streakWidth, counterHeight);
            Place("GemsCounter", rtl, true, sideMargin + streakWidth + counterGap, rowTwoTop, gemsWidth, counterHeight);
            float bellOffset = avatarMargin + (avatarSize - iconSize) / 2f;
            Place("NotificationsButton", rtl, false, bellOffset, rowTwoTop - 2f, iconSize, iconSize);
            Place("LeaderboardButton", rtl, false, bellOffset + iconSize + iconGap, rowTwoTop - 2f, iconSize, iconSize);
        }

        private void MirrorChildren(bool rtl)
        {
            foreach (Transform child in transform)
                if (child is RectTransform rect) Mirror(rect, rtl);
        }

        private float SizeOf(string child, float fallback)
        {
            var rect = transform.Find(child) as RectTransform;
            return rect != null && rect.sizeDelta.x > 1f ? rect.sizeDelta.x : fallback;
        }

        private void Place(string child, bool rtl, bool atStart, float fromSide, float top, float w, float h)
        {
            var rect = transform.Find(child) as RectTransform;
            if (rect == null) return;
            bool left = atStart != rtl;
            float x = left ? 0f : 1f;
            rect.anchorMin = rect.anchorMax = new Vector2(x, 1f);
            rect.pivot = new Vector2(x, 1f);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(left ? fromSide : -fromSide, -top);
        }

        private void PlaceAcross(string child, bool rtl, float fromStart, float fromEnd, float top, float h)
        {
            var rect = transform.Find(child) as RectTransform;
            if (rect == null) return;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(rtl ? 1f : 0f, 1f);
            rect.sizeDelta = new Vector2(-(fromStart + fromEnd), h);
            rect.anchoredPosition = new Vector2(rtl ? -fromStart : fromStart, -top);
        }

        private void FitText(string child, float minScale)
        {
            var label = transform.Find(child)?.GetComponent<TMP_Text>();
            if (label == null) return;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            if (!label.enableAutoSizing)
            {
                float size = label.fontSize;
                label.fontSizeMax = size;
                label.fontSizeMin = Mathf.Max(18f, size * minScale);
                label.enableAutoSizing = true;
            }
        }

        private readonly System.Collections.Generic.Dictionary<RectTransform, (Vector2 min, Vector2 max, Vector2 pivot, Vector2 pos)> inside =
            new System.Collections.Generic.Dictionary<RectTransform, (Vector2 min, Vector2 max, Vector2 pivot, Vector2 pos)>();

        private void MirrorInside(string counter, bool rtl, params string[] parts)
        {
            var root = transform.Find(counter);
            if (root == null) return;
            foreach (var part in parts)
            {
                var rect = root.Find(part) as RectTransform;
                if (rect == null) continue;
                Mirror(rect, rtl);
            }
        }

        private void Mirror(RectTransform rect, bool rtl)
        {
            if (!inside.TryGetValue(rect, out var design) || (!rtl && !Application.isPlaying))
            {
                design = (rect.anchorMin, rect.anchorMax, rect.pivot, rect.anchoredPosition);
                inside[rect] = design;
            }
            rect.anchorMin = new Vector2(rtl ? 1f - design.max.x : design.min.x, design.min.y);
            rect.anchorMax = new Vector2(rtl ? 1f - design.min.x : design.max.x, design.max.y);
            rect.pivot = new Vector2(rtl ? 1f - design.pivot.x : design.pivot.x, design.pivot.y);
            rect.anchoredPosition = new Vector2(rtl ? -design.pos.x : design.pos.x, design.pos.y);
        }

        private async void Start()
        {
            var auth = Auth.AuthServices.Current;
            if (auth != null && !auth.IsSignedIn) await auth.RestoreSessionAsync();
            if (this == null) return;
            var streakTask = LoadStreakAsync();
            var sprite = await AvatarService.LoadOwnAvatarAsync();
            if (this != null && sprite != null) ShowAvatar(sprite);
            await streakTask;
        }

        public void OnScreenShown(bool firstTime)
        {
            if (!firstTime) _ = LoadStreakAsync();
        }

        private async System.Threading.Tasks.Task LoadStreakAsync()
        {
            var client = Supabase.SupabaseClient.Shared;
            string userId = client?.Auth.CurrentSession?.userId;
            if (userId == null) return;

            var my = await MyStatsRepository.LoadAsync(client.Database);
            if (this == null) return;
            if (my.Success)
            {
                stats = my.Value;
                if (stats.streak_at_risk) ShowFrozen(stats.at_risk_streak);
                else SetStreak(stats.current_streak);
                SetGems(stats.HasGems ? stats.gems : (int?)null);
                if (stats.streak_at_risk) HintFrozenOnce();
                return;
            }
            int? current = await new ProfileStatsRepository(client.Database).LoadCurrentStreakAsync(userId);
            if (this == null) return;
            if (current.HasValue) SetStreak(current.Value);
            else if (streakLabel != null) streakLabel.text = "–";
        }

        private MyStatsDto stats;
        private readonly System.Collections.Generic.Dictionary<Graphic, Color> flameColors = new System.Collections.Generic.Dictionary<Graphic, Color>();
        private bool frozen;
        private float confirmUntil;

        public void SetStreak(int newStreak)
        {
            SetFrozenLook(false);
            streak = Mathf.Max(0, newStreak);
            if (streakLabel != null) streakLabel.text = streak.ToString();
        }

        public void SetGems(int? balance)
        {
            if (balance.HasValue) gems = Mathf.Max(0, balance.Value);
            if (gemsLabel != null) gemsLabel.text = balance.HasValue ? ProgressPage.StatCardView.Format(gems) : "–";
        }

        private void ShowFrozen(int frozenStreak)
        {
            streak = Mathf.Max(0, frozenStreak);
            if (streakLabel != null) streakLabel.text = streak.ToString();
            SetFrozenLook(true);
        }

        private void SetFrozenLook(bool on)
        {
            if (frozen == on) return;
            frozen = on;
            var counter = transform.Find("StreakCounter");
            if (counter == null) return;
            foreach (var part in new[] { "FlameIcon", "FlameInner", "Value" })
            {
                var graphic = counter.Find(part)?.GetComponent<Graphic>();
                if (graphic == null) continue;
                if (!flameColors.ContainsKey(graphic)) flameColors[graphic] = graphic.color;
                graphic.color = on ? (part == "FlameInner" ? Color.white : frozenColor) : flameColors[graphic];
            }
        }

        private void HintFrozenOnce()
        {
            string key = "sawtak.freeze_hint." + stats.learning_day;
            if (PlayerPrefs.GetInt(key, 0) == 1) return;
            PlayerPrefs.SetInt(key, 1);
            PlayerPrefs.Save();
            UI.AppToast.ShowAfterNavigation(stats.can_freeze
                ? Loc.T("Your streak is frozen. Tap the blue flame to keep it for {0} gems.", stats.freeze_cost)
                : Loc.T("Your streak is frozen. You need {0} gems to keep it.", stats.freeze_cost));
        }

        private void OnStreakTapped()
        {
            if (stats == null) return;
            if (!stats.streak_at_risk)
            {
                UI.AppToast.ShowAfterNavigation(stats.current_streak > 0
                    ? Loc.T("{0}-day streak! Learn every day to keep it.", stats.current_streak)
                    : Loc.T("Complete a lesson today to start a streak."));
                return;
            }
            var canvas = GetComponentInParent<Canvas>();
            var root = canvas != null ? canvas.rootCanvas.transform : transform.root;
            var dialog = StreakFreezeDialogView.Show(root, stats, OnProtected);
            if (dialog != null) return;
            if (stats.can_freeze) _ = ProtectWithoutDialogAsync();
            else UI.AppToast.ShowAfterNavigation(Loc.T("You need {0} gems. Earn gems by unlocking achievements.", stats.freeze_cost));
        }

        private async System.Threading.Tasks.Task ProtectWithoutDialogAsync()
        {
            if (Time.unscaledTime > confirmUntil)
            {
                confirmUntil = Time.unscaledTime + 4f;
                UI.AppToast.ShowAfterNavigation(Loc.T("Tap the flame again to spend {0} gems and keep your streak.", stats.freeze_cost));
                return;
            }
            confirmUntil = 0f;
            var result = await MyStatsRepository.UseStreakFreezeAsync(Supabase.SupabaseClient.Shared?.Database);
            if (this == null) return;
            if (result.Success && result.Value.ok) OnProtected(result.Value);
            else UI.AppToast.ShowAfterNavigation(Loc.T("Couldn't protect your streak. Check your connection and try again."));
        }

        private void OnProtected(StreakFreezeResult result)
        {
            if (stats != null) { stats.streak_at_risk = false; stats.current_streak = result.streak; stats.gems = result.gems; }
            SetStreak(result.streak);
            SetGems(result.gems);
            UI.AppToast.ShowAfterNavigation(Loc.T("Streak protected! {0} gems used.", result.cost));
            UI.ScreenReaderBridge.Announce(Loc.T("Streak protected! {0} gems used.", result.cost));
        }

        public void SetCounters(int newStreak, int newGems)
        {
            streak = Mathf.Max(0, newStreak);
            gems = Mathf.Max(0, newGems);
            Apply();
        }

        public void Apply()
        {
            if (streakLabel != null) streakLabel.text = streak.ToString();
            if (gemsLabel != null) gemsLabel.text = gems.ToString();
        }

        private void ShowAvatar(Sprite sprite)
        {
            if (avatarImage == null) return;
            var catalog = AvatarCatalog.Load();
            var shown = sprite != null ? sprite : catalog != null ? catalog.DefaultAvatar : null;
            if (shown == null) return;
            avatarImage.sprite = shown;
            avatarImage.color = Color.white;
            avatarImage.preserveAspect = true;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this == null) return;
                Apply();
                if (Application.isPlaying || !arrangeAutomatically) return;
                if ((hideFlags & HideFlags.DontSave) == 0) RecordLayoutUndo("Arrange Header");
                ArrangeHeader(force: true);
            };
        }

        [ContextMenu("Arrange From Layout Numbers")]
        private void ArrangeFromMenu()
        {
            RecordLayoutUndo("Arrange Header");
            ArrangeFromLayoutNumbers();
        }

        private void RecordLayoutUndo(string action)
        {
            var objects = new System.Collections.Generic.List<Object>();
            objects.AddRange(GetComponentsInChildren<RectTransform>(true));
            objects.AddRange(GetComponentsInChildren<TMP_Text>(true));
            UnityEditor.Undo.RecordObjects(objects.ToArray(), action);
        }
#endif
    }
}
