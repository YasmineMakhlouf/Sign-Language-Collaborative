using System.Globalization;
using System.Text;
using SawtakBeidak.Supabase;

namespace SawtakBeidak.SignUniverse
{
    public static class UniverseText
    {
        public const string Title = "عالم الإشارات";
        public const string AddName = "أضف اسمك";
        public const string MyName = "اسمي";
        public const string SubmitTitle = "خلّي اسمك جزء من عالم الإشارات";
        public const string SubmitIntro = "اكتب اسمك بالعربي، ثم أشِر بكل حرف أمام الكاميرا.";
        public const string NameLabel = "اسمك بالعربي";
        public const string NamePlaceholder = "مثلاً: نور";
        public const string ShowPublicly = "أظهر اسمي للجميع";
        public const string StartSigning = "ابدأ بلغة الإشارة";
        public const string LettersToSign = "الحروف التي ستُشير بها:";
        public const string ShowLetter = "أظهر الحرف";
        public const string Retry = "أعد المحاولة";
        public const string Next = "التالي";
        public const string Cancel = "إلغاء";
        public const string Verified = "تم التحقق";
        public const string SignThisLetter = "أشِر بهذا الحرف";
        public const string ShowHand = "أظهر يدك للكاميرا";
        public const string ShowWholeHand = "أبقِ يدك كاملة داخل الصورة وفي إضاءة جيدة";
        public const string SignClearly = "حاول مرة أخرى. أشِر ببطء ووضوح";
        public const string HoldSteady = "ثبّت الإشارة";
        public const string SameLetterAgain = "نفس الحرف مرة أخرى: أنزل يدك قليلاً ثم أشِر به من جديد";
        public const string DifferentSign = "هذه إشارة مختلفة. حاول مرة أخرى";
        public const string TryAgainNow = "لنحاول مرة أخرى. ثبّت إشارتك";
        public const string CameraStarting = "جارٍ تشغيل الكاميرا…";
        public const string CameraDenied = "اسمح للتطبيق باستخدام الكاميرا من إعدادات الهاتف.";
        public const string CameraBlocked = "الوصول إلى الكاميرا محظور. اضغط «افتح الإعدادات»، واسمح بالكاميرا، ثم عُد إلى التطبيق.";
        public const string OpenSettings = "افتح الإعدادات";
        public const string CameraMissing = "لا توجد كاميرا متاحة على هذا الجهاز.";
        public const string CameraFailed = "تعذّر تشغيل الكاميرا. حاول مرة أخرى.";
        public const string RecognitionUnavailable = "التعرّف على الإشارات غير متاح الآن على هذا الجهاز.";
        public const string Saving = "جارٍ حفظ اسمك…";
        public const string Success = "صار اسمك جزء من عالم الإشارات!";
        public const string SeeMyName = "شاهد اسمك في العالم";
        public const string WatchName = "شاهد الاسم بلغة الإشارة";
        public const string Replay = "إعادة العرض";
        public const string WatchAndCopy = "شاهد سيما وقلّد الإشارة";
        public const string Back = "العودة";
        public const string ThisIsYou = "هذا اسمك";
        public const string PlaybackNote = "سيما تعرض الاسم حرفاً حرفاً بأبجدية الإشارة. هذا ليس تسجيلاً للمستخدم.";
        public const string NoClip = "لا يوجد عرض لهذا الحرف بعد";
        public const string FindMyName = "اعثر على اسمي";
        public const string Loading = "جارٍ تحميل العالم…";
        public const string LoadFailed = "تعذّر تحميل العالم.";
        public const string Empty = "كن أول من يضيف اسمه!";
        public const string SignedOut = "سجّل الدخول لتدخل عالم الإشارات.";
        public const string MyEntryTitle = "اسمك في العالم";
        public const string ChangeName = "غيّر اسمي";
        public const string RemoveName = "احذف اسمي";
        public const string RemoveConfirm = "هل تريد حذف اسمك من عالم الإشارات؟ حسابك ونقاطك وتقدّمك لن يتأثروا.";
        public const string RemoveYes = "احذف";
        public const string Removed = "تم حذف اسمك من العالم.";
        public const string NowPublic = "اسمك ظاهر للجميع الآن.";
        public const string NowPrivate = "اسمك مخفي عن الآخرين الآن. أنت فقط تراه.";
        public const string Hidden = "تم إخفاء اسمك من قِبل فريق المراجعة.";
        public const string LoadingName = "جارٍ التحميل…";
        public const string NameGone = "لم يعد هذا الاسم موجوداً.";
        public const string Close = "إغلاق";
        public const string CuratedName = "اسم أضافه فريق عالم الإشارات";
        public const string GuestName = "اسم ضيف، تم التحقق منه بلغة الإشارة";
        public const string GuestSubmitTitle = "سجّل اسم ضيف بلغة الإشارة";
        public const string GuestSubmitIntro = "اكتب اسم الضيف بالعربي، ثم يُشير الضيف بكل حرف أمام الكاميرا.";
        public const string GuestSuccess = "صار اسم الضيف جزء من عالم الإشارات!";
        public const string SeeGuestName = "شاهد الاسم في العالم";
        public const string SignGuestName = "سجّل الضيف بلغة الإشارة";
        public const string ResignGuestName = "أعد التسجيل بلغة الإشارة";
        public const string GuestIntro = "أسماء ضيوف يسجّلها مالك التطبيق: يُشير الضيف بكل حرف أمام الكاميرا قبل أن يظهر الاسم. لا ترتبط هذه الأسماء بأي حساب.";
        public const string NotSignedTag = "غير موقَّع";
        public const string ManageNames = "إدارة الأسماء";
        public const string ManageIntro = "أسماء إضافية يضيفها مالك التطبيق للعرض. لا ترتبط بأي حساب ولا تُعرض كأسماء موثّقة.";
        public const string NewName = "اسم جديد";
        public const string AddNameAdmin = "أضف الاسم";
        public const string SaveEdit = "احفظ التعديل";
        public const string Edit = "تعديل";
        public const string Hide = "إخفاء";
        public const string Show = "إظهار";
        public const string Remove = "حذف";
        public const string HiddenTag = "مخفي";
        public const string NoExtraNames = "لا توجد أسماء إضافية بعد.";
        public const string NameAdded = "تمت إضافة الاسم.";
        public const string NameSaved = "تم حفظ التعديل.";
        public const string NameRemoved = "تم حذف الاسم.";
        public const string RemoveNameConfirm = "حذف هذا الاسم من عالم الإشارات؟";
        public const string AdminsOnly = "هذه الصفحة لمالك التطبيق فقط.";

        public static string ExtraNamesCount(int count) => "الأسماء الإضافية: " + Digits(count);

        public static string LetterProgress(int index, int count) => "الحرف " + Digits(index) + " من " + Digits(count);

        public static string Members(int count) => "الأسماء في العالم: " + Digits(count);

        public static string UseSuggestion(string suggestion) => "استخدم «" + suggestion + "»";

        public static string NameIssueMessage(NameIssue issue, string unsupported, bool hasSuggestion)
        {
            switch (issue)
            {
                case NameIssue.Empty: return "اكتب اسمك أولاً.";
                case NameIssue.TooLong: return "الاسم طويل جداً. استخدم اسماً أقصر (حتى " + Digits(ArabicNameSpeller.MaxLetters) + " حرفاً).";
                case NameIssue.TooShort: return "الاسم قصير جداً. اكتب حرفين على الأقل.";
                case NameIssue.InvalidCharacters: return "استخدم الحروف العربية فقط، بدون أرقام أو رموز أو حروف أجنبية.";
                case NameIssue.TooManyWords: return "استخدم ثلاث كلمات على الأكثر.";
                case NameIssue.UnsupportedLetters:
                    return "هذه الحروف ليس لها إشارة في أبجدية التطبيق بعد: " + Spaced(unsupported) + ". " +
                           (hasSuggestion ? "يمكنك اختيار الكتابة المقترحة أدناه." : "يرجى كتابة الاسم بحروف أخرى.");
                default: return string.Empty;
            }
        }

        public static string Error(SupabaseError error)
        {
            if (error == null) return "حدث خطأ. حاول مرة أخرى.";
            if (error.Kind == SupabaseErrorKind.Network) return "تعذّر الاتصال. تحقّق من الإنترنت وحاول مرة أخرى.";
            switch (error.Code)
            {
                case "rate_limited": return "حاولت مرات كثيرة. حاول بعد قليل.";
                case "account_restricted": return "حسابك مقيّد حالياً.";
                case "hidden_by_moderator": return Hidden;
                case "model_unavailable": return RecognitionUnavailable;
                case "attempt_expired":
                case "attempt_closed":
                case "attempt_not_found": return "انتهت مهلة المحاولة. ابدأ من جديد.";
                case "too_fast":
                case "wrong_letter":
                case "wrong_model":
                case "low_confidence":
                case "letters_incomplete": return "لم نتمكن من التحقق من كل الحروف. حاول مرة أخرى.";
                case "not_found": return NameGone;
                case "not_joined": return "لم تضف اسمك بعد.";
                case "not_authorized": return AdminsOnly;
                case "signing_required": return "يجب تسجيل الاسم بلغة الإشارة أولاً.";
            }
            var issue = ArabicNameSpeller.FromServerCode(error.Code);
            if (issue != NameIssue.None) return NameIssueMessage(issue, "", false);
            if (error.Kind == SupabaseErrorKind.NotSignedIn || error.Kind == SupabaseErrorKind.SessionExpired) return SignedOut;
            return "حدث خطأ. حاول مرة أخرى.";
        }

        public static string Digits(int value)
        {
            string s = value.ToString(CultureInfo.InvariantCulture);
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(c >= '0' && c <= '9' ? (char)('٠' + (c - '0')) : c);
            return sb.ToString();
        }

        private static string Spaced(string letters)
        {
            if (string.IsNullOrEmpty(letters)) return string.Empty;
            var sb = new StringBuilder();
            foreach (char c in letters) { if (sb.Length > 0) sb.Append(" ، "); sb.Append(c); }
            return sb.ToString();
        }
    }
}
