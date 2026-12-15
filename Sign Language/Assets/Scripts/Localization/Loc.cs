using System;
using System.Text.RegularExpressions;
using System.Globalization;
using SawtakBeidak.Games;
using UnityEngine;

namespace SawtakBeidak.Localization
{
    public enum AppLanguage
    {
        English = 0,
        Arabic = 1,
    }

    public static class Loc
    {
        private const string PrefKey = "sawtak.language";
        private const string ArabicTable = "Localization/ar";
        private const string EnglishTable = "Localization/en";

        private static AppLanguage? current;
        private static LocTable toArabic, toEnglish;

        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Changed = null;
            current = null;
            toArabic = null;
            toEnglish = null;
            cache.Clear();
        }

#if UNITY_EDITOR
        private static AppLanguage? editorPreview;

        public static AppLanguage? EditorPreview
        {
            get => editorPreview;
            set
            {
                if (editorPreview == value) return;
                editorPreview = value;
                toArabic = toEnglish = null;
                cache.Clear();
            }
        }
#endif

        public static AppLanguage Current
        {
            get
            {
#if UNITY_EDITOR
                if (editorPreview.HasValue && !Application.isPlaying) return editorPreview.Value;
#endif
                if (current == null) current = Load();
                return current.Value;
            }
        }

        public static bool IsArabic => Current == AppLanguage.Arabic;

        public static bool IsRtl => IsArabic;

        public static AppLanguage DeviceDefault =>
            Application.systemLanguage == SystemLanguage.Arabic ? AppLanguage.Arabic : AppLanguage.English;

        public static string NativeName(AppLanguage language) => language == AppLanguage.Arabic ? "العربية" : "English";

        private static readonly string[] MonthNames = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };
        private static readonly string[] DayNames = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };
        private static readonly string[] ArabicDayInitials = { "ح", "ن", "ث", "ر", "خ", "ج", "س" };

        public static string Weekday(DateTime date) =>
            IsArabic ? T(DayNames[(int)date.DayOfWeek]) : date.ToString("ddd", CultureInfo.InvariantCulture);

        public static string WeekdayInitial(DateTime date) =>
            IsArabic ? ArabicDayInitials[(int)date.DayOfWeek] : date.ToString("ddd", CultureInfo.InvariantCulture).Substring(0, 2);

        public static string ShortDate(DateTime date) =>
            IsArabic ? date.Day.ToString(CultureInfo.InvariantCulture) + " " + T(MonthNames[date.Month - 1])
                     : date.ToString("d MMM", CultureInfo.InvariantCulture);

        public static string LongDate(DateTime date, string englishFormat = "d MMM yyyy") =>
            IsArabic ? ShortDate(date) + " " + date.Year.ToString(CultureInfo.InvariantCulture)
                     : date.ToString(englishFormat, CultureInfo.InvariantCulture);

        public static void Set(AppLanguage language)
        {
            PlayerPrefs.SetInt(PrefKey, (int)language);
            PlayerPrefs.Save();
            if (current == language) return;
            current = language;
            cache.Clear();
            Changed?.Invoke();
        }

        public const string EnglishAppName = "Idak Sawtak";
        public const string ArabicAppName = "إيدك صوتك";

        public static string AppName => IsArabic ? ArabicAppName : EnglishAppName;

        public static string AppNameFor(AppLanguage language) => language == AppLanguage.Arabic ? ArabicAppName : EnglishAppName;

        public static bool IsAppName(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string compact = WhitespaceRun.Replace(text.Trim(), " ");
            return compact == EnglishAppName || compact == ArabicAppName || compact == ArabicShaper.Shape(ArabicAppName);
        }

        private static readonly Regex WhitespaceRun = new Regex(@"\s+", RegexOptions.CultureInvariant);
        private static readonly Regex WholeTitle =
            new Regex(@"^(Sawtak|Sign Language)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex AnyEnglishName =
            new Regex(@"Sawtak\s+(?:Bi\s+Idak|Beidak)|Sawt\s+Al-Aydeen|Idak\s+Sawtak|\bIshara\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex AnyArabicName =
            new Regex("صوت الإيدين|صوتك بإيدك|إيدك صوتك", RegexOptions.CultureInvariant);

        private static readonly System.Collections.Generic.Dictionary<string, string> cache =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);

        public static string T(string source)
        {
            if (string.IsNullOrEmpty(source)) return source ?? string.Empty;
            if (cache.TryGetValue(source, out var cached)) return cached;
            string named = WholeTitle.IsMatch(WhitespaceRun.Replace(source.Trim(), " "))
                ? AppName : AnyEnglishName.Replace(source, EnglishAppName);
            string result = Brand(Translate(named, 0));
            if (cache.Count > 4000) cache.Clear();
            cache[source] = result;
            return result;
        }

        private static string Translate(string source, int depth)
        {
            LocTable table = IsArabic ? (HasLatinLetter(source) ? Arabic : null)
                                      : (ArabicShaper.ContainsArabic(source) ? English : null);
            if (table == null) return source;
            if (table.TryGet(source, out var exact)) return exact;
            if (depth < 2 && table.TryMatchPattern(source, v => Translate(v, depth + 1), out var matched))
                return IsArabic ? matched : WesternDigits(matched);
            return source;
        }

        private static string WesternDigits(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            char[] chars = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < '٠' || c > '٩') continue;
                if (chars == null) chars = text.ToCharArray();
                chars[i] = (char)('0' + (c - '٠'));
            }
            return chars == null ? text : new string(chars);
        }

        private static bool HasLatinLetter(string text)
        {
            foreach (char c in text) if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) return true;
            return false;
        }

        public static string Brand(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            string compact = WhitespaceRun.Replace(text.Trim(), " ");
            if (WholeTitle.IsMatch(compact)) return AppName;
            string name = AppName;
            return AnyEnglishName.Replace(AnyArabicName.Replace(text, name), name);
        }

        public static string T(string pattern, params object[] args)
        {
            string text = T(pattern);
            if (args == null || args.Length == 0) return text;
            try { return string.Format(CultureInfo.InvariantCulture, text, args); }
            catch (FormatException)
            {
                Debug.LogWarning("[Localization] Bad placeholders in: " + text);
                try { return string.Format(CultureInfo.InvariantCulture, pattern, args); }
                catch (FormatException) { return pattern; }
            }
        }

        public static void ReloadTables()
        {
            toArabic = toEnglish = null;
            cache.Clear();
            Changed?.Invoke();
        }

        public static LocTable Arabic => toArabic ?? (toArabic = LoadTable(ArabicTable));

        public static LocTable English => toEnglish ?? (toEnglish = LoadTable(EnglishTable));

        private static AppLanguage Load()
        {
            int saved = PlayerPrefs.GetInt(PrefKey, -1);
            return saved == (int)AppLanguage.Arabic ? AppLanguage.Arabic
                 : saved == (int)AppLanguage.English ? AppLanguage.English
                 : DeviceDefault;
        }

        private static LocTable LoadTable(string resource)
        {
            var asset = Resources.Load<TextAsset>(resource);
            if (asset == null)
            {
                Debug.LogWarning($"[Localization] Assets/Resources/{resource}.json is missing; text stays as written.");
                return LocTable.Empty;
            }
            try { return LocTable.Parse(asset.text); }
            catch (FormatException e)
            {
                Debug.LogError($"[Localization] {resource}.json is not valid: {e.Message}");
                return LocTable.Empty;
            }
        }
    }
}
