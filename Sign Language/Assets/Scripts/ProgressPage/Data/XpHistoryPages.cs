using System;
using System.Collections.Generic;

namespace SawtakBeidak.ProgressPage
{
    public static class XpHistoryPages
    {
        public const int DaysPerPage = 7;

        public static DateTime DayAt(DateTime today, int page, int index) =>
            today.Date.AddDays(-DaysPerPage * page - (DaysPerPage - 1 - index));

        public static int OldestPage(DateTime today, DateTime? firstActivity)
        {
            if (!firstActivity.HasValue || firstActivity.Value.Date >= today.Date) return 0;
            double days = (today.Date - firstActivity.Value.Date).TotalDays;
            return Math.Max(0, (int)Math.Ceiling((days - (DaysPerPage - 1)) / DaysPerPage));
        }

        public static int Clamp(int page, DateTime today, DateTime? firstActivity) =>
            Math.Max(0, Math.Min(page, OldestPage(today, firstActivity)));

        public static long XpOn(IReadOnlyDictionary<DateTime, long> daily, DateTime day) =>
            daily != null && daily.TryGetValue(day.Date, out var xp) ? xp : 0;

        public static long Total(IReadOnlyDictionary<DateTime, long> daily, DateTime today, int page)
        {
            long total = 0;
            for (int i = 0; i < DaysPerPage; i++) total += XpOn(daily, DayAt(today, page, i));
            return total;
        }

        public static bool BeforeHistory(DateTime day, DateTime? firstActivity) =>
            !firstActivity.HasValue || day.Date < firstActivity.Value.Date;
    }
}
