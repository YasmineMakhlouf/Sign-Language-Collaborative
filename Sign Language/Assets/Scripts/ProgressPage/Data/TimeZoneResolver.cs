using System;
using System.Collections.Generic;

namespace SawtakBeidak.ProgressPage
{
    public static class TimeZoneResolver
    {
        public const string DatabaseDefault = "Asia/Beirut";

        private static readonly Dictionary<string, string> IanaToWindows = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Asia/Beirut"] = "Middle East Standard Time",
            ["Asia/Damascus"] = "Syria Standard Time",
            ["Asia/Amman"] = "Jordan Standard Time",
            ["Asia/Dubai"] = "Arabian Standard Time",
            ["Asia/Riyadh"] = "Arab Standard Time",
            ["Africa/Cairo"] = "Egypt Standard Time",
            ["Europe/Istanbul"] = "Turkey Standard Time",
            ["Europe/Paris"] = "Romance Standard Time",
            ["Europe/Berlin"] = "W. Europe Standard Time",
            ["Europe/London"] = "GMT Standard Time",
            ["America/New_York"] = "Eastern Standard Time",
            ["America/Chicago"] = "Central Standard Time",
            ["America/Los_Angeles"] = "Pacific Standard Time",
            ["America/Montreal"] = "Eastern Standard Time",
            ["America/Toronto"] = "Eastern Standard Time",
            ["Australia/Sydney"] = "AUS Eastern Standard Time",
            ["UTC"] = "UTC",
            ["Etc/UTC"] = "UTC",
        };

        public static bool TryResolve(string name, out TimeZoneInfo zone)
        {
            zone = null;
            if (string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            if (TryFind(name, out zone)) return true;
            return IanaToWindows.TryGetValue(name, out var windowsId) && TryFind(windowsId, out zone);
        }

        private static bool TryFind(string id, out TimeZoneInfo zone)
        {
            try
            {
                zone = TimeZoneInfo.FindSystemTimeZoneById(id);
                return true;
            }
            catch (Exception)
            {
                zone = null;
                return false;
            }
        }
    }
}
