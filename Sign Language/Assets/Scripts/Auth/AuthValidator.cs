using System.Text.RegularExpressions;

namespace SawtakBeidak.Auth
{
    public static class AuthValidator
    {
        public const int MinNameLength = 2;
        public const int MaxNameLength = 50;
        public const int MinPasswordLength = 8;

        private static readonly Regex EmailPattern =
            new Regex(@"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$", RegexOptions.Compiled);

        public static string ValidateName(string name)
        {
            name = name?.Trim() ?? string.Empty;
            if (name.Length == 0) return "Please enter your name.";
            if (name.Length < MinNameLength) return $"Name must be at least {MinNameLength} characters.";
            if (name.Length > MaxNameLength) return $"Name must be at most {MaxNameLength} characters.";
            return null;
        }

        public static string ValidateEmail(string email)
        {
            email = email?.Trim() ?? string.Empty;
            if (email.Length == 0) return "Please enter your email.";
            if (!EmailPattern.IsMatch(email)) return "That doesn't look like a valid email.";
            return null;
        }

        public static string ValidateLoginPassword(string password)
        {
            return string.IsNullOrEmpty(password) ? "Please enter your password." : null;
        }

        public static string ValidateNewPassword(string password)
        {
            if (string.IsNullOrEmpty(password)) return "Please create a password.";
            if (password.Length < MinPasswordLength) return $"Use at least {MinPasswordLength} characters.";

            bool hasLetter = false, hasDigit = false;
            foreach (char c in password)
            {
                if (char.IsLetter(c)) hasLetter = true;
                else if (char.IsDigit(c)) hasDigit = true;
            }
            if (!hasLetter || !hasDigit) return "Include at least one letter and one number.";
            return null;
        }

        public static string ValidatePasswordConfirmation(string password, string confirmation)
        {
            if (string.IsNullOrEmpty(confirmation)) return "Please confirm your password.";
            if (password != confirmation) return "Passwords don't match.";
            return null;
        }
    }
}
