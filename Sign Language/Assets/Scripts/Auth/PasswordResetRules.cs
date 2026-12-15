using System;
using System.Collections.Generic;
using System.Text;

namespace SawtakBeidak.Auth
{
    public static class PasswordResetRules
    {
        public const int CodeLength = 6;
        public const int ResendCooldownSeconds = 60;

        private static readonly Dictionary<string, DateTime> cooldowns = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        public static string NormalizeCode(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var digits = new StringBuilder(CodeLength);
            foreach (char c in raw)
            {
                int d = DigitValue(c);
                if (d < 0) continue;
                digits.Append((char)('0' + d));
                if (digits.Length == CodeLength) break;
            }
            return digits.ToString();
        }

        public static bool IsCompleteCode(string code)
        {
            if (code == null || code.Length != CodeLength) return false;
            foreach (char c in code) if (c < '0' || c > '9') return false;
            return true;
        }

        public static int DigitValue(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= '٠' && c <= '٩') return c - '٠';
            if (c >= '۰' && c <= '۹') return c - '۰';
            if (c >= '０' && c <= '９') return c - '０';
            return -1;
        }

        public static void StartCooldown(string email, int seconds, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(email)) return;
            cooldowns[email.Trim()] = nowUtc.AddSeconds(Math.Max(0, seconds));
        }

        public static void StartCooldown(string email, int seconds) => StartCooldown(email, seconds, DateTime.UtcNow);

        public static int CooldownRemaining(string email, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(email) || !cooldowns.TryGetValue(email.Trim(), out var ends)) return 0;
            double left = (ends - nowUtc).TotalSeconds;
            return left > 0 ? (int)Math.Ceiling(left) : 0;
        }

        public static int CooldownRemaining(string email) => CooldownRemaining(email, DateTime.UtcNow);

        public static void ResetCooldowns() => cooldowns.Clear();

        public static string Clock(int seconds)
        {
            seconds = Math.Max(0, seconds);
            return $"{seconds / 60:00}:{seconds % 60:00}";
        }
    }
}
