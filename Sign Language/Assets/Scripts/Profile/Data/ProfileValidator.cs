using System.Text.RegularExpressions;

namespace SawtakBeidak.Profile
{
    public static class ProfileValidator
    {
        public const int MaxDisplayNameLength = 50;
        public const int MaxBioLength = 160;
        public const string AgeGroupTeen = "13-17";
        public const string AgeGroupAdult = "18+";

        private static readonly Regex UsernamePattern = new Regex("^[A-Za-z][A-Za-z0-9_]{2,19}$", RegexOptions.Compiled);

        public static string NormalizeUsername(string username)
        {
            username = (username ?? string.Empty).Trim().TrimStart('@');
            return username.Length == 0 ? null : username;
        }

        public static string NormalizeOptionalText(string text)
        {
            text = text?.Trim();
            return string.IsNullOrEmpty(text) ? null : text;
        }

        public static string ValidateDisplayName(string displayName)
        {
            displayName = displayName?.Trim() ?? string.Empty;
            if (displayName.Length == 0) return "Please enter a display name.";
            if (CodePointLength(displayName) > MaxDisplayNameLength)
                return $"Display name can be at most {MaxDisplayNameLength} characters.";
            return null;
        }

        public static string ValidateUsername(string normalizedUsername)
        {
            if (normalizedUsername == null) return "Please choose a username (it's required).";
            if (!UsernamePattern.IsMatch(normalizedUsername))
                return "Use 3–20 letters, numbers or underscores, starting with a letter.";
            return null;
        }

        public static string ValidateBio(string bio)
        {
            if (bio != null && CodePointLength(bio) > MaxBioLength)
                return $"Bio can be at most {MaxBioLength} characters.";
            return null;
        }

        public static string ValidateAgeGroup(string ageGroup)
        {
            if (ageGroup == null || ageGroup == AgeGroupTeen || ageGroup == AgeGroupAdult) return null;
            return "Please choose an age group.";
        }

        public static int CodePointLength(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int count = 0;
            for (int i = 0; i < text.Length; i++)
                if (!char.IsLowSurrogate(text[i])) count++;
            return count;
        }
    }
}
