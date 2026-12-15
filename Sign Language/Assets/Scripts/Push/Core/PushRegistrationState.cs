using System;
using System.Security.Cryptography;
using System.Text;

namespace SawtakBeidak.Push
{
    public static class PushRegistrationState
    {
        public static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(24);

        public static string Fingerprint(string userId, string token, string locale, string appVersion)
        {
            string material = string.Join("\n", userId ?? "", token ?? "", locale ?? "", appVersion ?? "");
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(material));
                var hex = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) hex.Append(b.ToString("x2"));
                return hex.ToString();
            }
        }

        public static bool NeedsRegistration(string storedFingerprint, long storedAtUnixSeconds, string fingerprint, long nowUnixSeconds)
        {
            if (string.IsNullOrEmpty(fingerprint)) return false;
            if (!string.Equals(storedFingerprint, fingerprint, StringComparison.Ordinal)) return true;
            long age = nowUnixSeconds - storedAtUnixSeconds;
            return age < 0 || age >= (long)RefreshInterval.TotalSeconds;
        }

        public static string NewInstallationId() => Guid.NewGuid().ToString("D");

        public static bool IsValidInstallationId(string value) =>
            !string.IsNullOrEmpty(value) && value.Length >= 16 && value.Length <= 64 && Guid.TryParseExact(value, "D", out _);

        public static TimeSpan RetryDelay(int failures) =>
            TimeSpan.FromSeconds(Math.Min(600, 30 * Math.Pow(2, Math.Max(0, failures - 1))));
    }
}
