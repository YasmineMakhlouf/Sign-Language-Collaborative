using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using SawtakBeidak.Auth;
using SawtakBeidak.Profile;
using SawtakBeidak.Supabase;
using SawtakBeidak.Supabase.Storage;
using UnityEngine;

namespace SawtakBeidak.Learning.Diagnostics
{
    public static class SupabaseIntegrationCheck
    {
        private sealed class Report
        {
            private readonly StringBuilder text = new StringBuilder();
            public int Passed, Failed, Warnings;

            public void Pass(string step, string detail) { Passed++; Line("PASS", step, detail); }
            public void Fail(string step, string detail) { Failed++; Line("FAIL", step, detail); }
            public void Warn(string step, string detail) { Warnings++; Line("WARN", step, detail); }
            public void Info(string step, string detail) => Line("INFO", step, detail);
            public void Raw(string line) => text.AppendLine(line);

            private void Line(string status, string step, string detail) => text.AppendLine($"[{status}] {step}: {detail}");
            public override string ToString() => text.ToString();
        }

        public static async Task<string> RunAsync(bool includeWrite)
        {
            var r = new Report();
            r.Raw($"Idak Sawtak — Supabase integration check ({DateTime.Now:yyyy-MM-dd HH:mm}){(includeWrite ? " — INCLUDING WRITES" : " — read-only")}");

            var client = SupabaseClient.Shared;
            if (client == null)
            {
                r.Fail("Configuration", "Supabase isn't configured (Resources/SupabaseSettings.asset missing or invalid).");
                return Finish(r);
            }
            r.Pass("Configuration", $"{client.Settings.ProjectUrl} with a publishable key.");

            bool signedIn = AuthServices.Current != null && await AuthServices.Current.RestoreSessionAsync();
            var session = client.Auth.CurrentSession;
            if (!signedIn || session == null)
            {
                r.Fail("1 Session restore", "Not signed in. Log in on the Login screen (in Play mode), then run this again.");
                await CheckErrorHandling(r, client);
                return Finish(r);
            }
            r.Pass("1 Session restore", $"signed in as user {Short(session.userId)}; token valid until " +
                                        $"{DateTimeOffset.FromUnixTimeSeconds(session.expiresAt).LocalDateTime:HH:mm}.");
            string token = await client.Auth.GetAccessTokenAsync();
            if (string.IsNullOrEmpty(token)) r.Fail("1 Access token", "no token available after restore.");
            else r.Pass("1 Access token", "available for authenticated requests (refreshed automatically when needed).");

            string userId = session.userId;
            var learning = LearningService.Create();

            var units = await learning.Content.GetPublishedUnitsAsync();
            var lessons = await learning.Content.GetPublishedLessonsAsync();
            if (!units.Success) r.Fail("2 Published units", units.Error.ToString());
            else if (units.Value.Count == 0) r.Warn("2 Published units", "0 rows: none published, or RLS hides units from signed-in users.");
            else r.Pass("2 Published units", $"{units.Value.Count}: " + string.Join(", ", units.Value.ConvertAll(u => $"{u.SortOrder}. {u.Title}")));

            if (!lessons.Success) r.Fail("3 Published lessons", lessons.Error.ToString());
            else if (lessons.Value.Count == 0) r.Warn("3 Published lessons", "0 rows: none published, or RLS hides lessons.");
            else r.Pass("3 Published lessons", $"{lessons.Value.Count} published lesson(s).");

            var progress = await learning.Progress.GetProgressAsync(userId);
            if (!progress.Success) r.Fail("5 Read user progress", progress.Error.ToString());
            else r.Pass("5 Read user progress", $"{progress.Value.Count} row(s); {CountCompleted(progress.Value)} completed.");

            RoadmapData roadmap = null;
            if (units.Success && lessons.Success)
            {
                roadmap = RoadmapRules.Build(units.Value, lessons.Value, progress.Success ? progress.Value : null);
                foreach (var unit in roadmap.Units)
                {
                    r.Info("  Unit", $"'{unit.Unit.Title}' (sort {unit.Unit.SortOrder}) {(unit.Unlocked ? "unlocked" : "locked")}, {unit.Lessons.Count} lesson(s)");
                    foreach (var lesson in unit.Lessons)
                        r.Info("    Lesson", $"{lesson.Lesson.SortOrder}. '{lesson.Lesson.Title}' [{lesson.Availability}] " +
                                             $"xp_reward={lesson.Lesson.XpReward} type={lesson.Lesson.LessonType ?? "-"} id={lesson.Lesson.Id}");
                }
            }

            RoadmapUnit numbers = roadmap?.Units.Find(u => u.Unit.Title.IndexOf("number", StringComparison.OrdinalIgnoreCase) >= 0);
            var toInspect = new List<RoadmapLesson>();
            if (numbers != null) toInspect.AddRange(numbers.Lessons);
            else if (roadmap != null && roadmap.Units.Count > 0 && roadmap.Units[0].Lessons.Count > 0) toInspect.Add(roadmap.Units[0].Lessons[0]);
            if (numbers == null && roadmap != null) r.Warn("6 Numbers unit", "no published unit with 'Number' in its title is visible.");

            if (toInspect.Count == 0) r.Warn("4 Exercises", "no lesson to inspect.");
            foreach (var lesson in toInspect)
            {
                var content = await learning.Content.GetLessonContentAsync(lesson.Lesson.Id);
                if (!content.Success) { r.Fail("4 Exercises", $"'{lesson.Lesson.Title}': {content.Error}"); continue; }
                if (content.Value == null) { r.Fail("4 Exercises", $"'{lesson.Lesson.Title}' wasn't found as published."); continue; }
                var c = content.Value;
                string summary = $"'{c.Lesson.Title}': {c.Exercises.Count} valid ({c.GradedCount} graded), {c.SkippedExercises} skipped" +
                                 (c.AnswersVisible ? "" : "; correct answers are hidden from the app (server grading only)");
                if (c.SkippedExercises > 0 || c.Issues.Count > 0) r.Warn("4 Exercises", summary);
                else if (c.Exercises.Count == 0) r.Warn("4 Exercises", summary + " — the lesson is empty.");
                else r.Pass("4 Exercises", summary);
                foreach (var issue in c.Issues) r.Info("    Issue", issue);
                foreach (var e in c.Exercises)
                {
                    string options = e.Options.Count == 0 ? "-" : string.Join(" | ", e.Options.ConvertAll(o =>
                        (o.Text ?? o.MediaPath ?? "?") + (o.IsCorrect == true ? " (correct)" : "")));
                    r.Info("    Exercise", $"#{e.SortOrder} type={e.Type} kind={e.Kind} prompt=\"{Trim(e.Prompt)}\" " +
                                           $"sign={(e.Sign != null ? e.Sign.Label : "-")} media={e.MediaPath ?? "-"} options={options} " +
                                           $"content={Trim(e.ContentJson)}");
                }
            }

            var stats = await new ProfileStatsRepository(client.Database).LoadAsync(userId);
            if (stats.XpLoaded) r.Pass("7 XP", $"total {stats.TotalXp} (sum of xp_transactions).");
            else r.Fail("7 XP", "couldn't read xp_transactions (see the warning above in the Console).");
            if (stats.StreakLoaded) r.Pass("7 Streak", $"current {stats.CurrentStreak}, longest {stats.LongestStreak}.");
            else r.Fail("7 Streak", "couldn't read streaks.");

            var profiles = new UserProfileRepository(client.Database, client.Settings.ProfilesTable);
            var profile = await profiles.GetAsync(userId);
            if (!profile.Success) r.Fail("8 Profile", profile.Error.ToString());
            else if (profile.Value == null) r.Fail("8 Profile", "no profiles row for this user (the sign-up trigger should create it).");
            else
            {
                r.Pass("8 Profile", $"display_name='{profile.Value.display_name}', public={profile.Value.is_public}.");
                string path = profile.Value.avatar_path;
                if (string.IsNullOrEmpty(path)) r.Info("9 Avatar", "no avatar_path set (the default mascot is shown).");
                else
                {
                    var avatar = await new AvatarService(client.Storage, client.Settings.AvatarsBucket).LoadAsync(path);
                    if (avatar.Success && avatar.Value != null) r.Pass("9 Avatar", $"downloaded {path} ({avatar.Value.texture.width}×{avatar.Value.texture.height}).");
                    else r.Fail("9 Avatar", avatar.Success ? "file missing" : avatar.Error.ToString());
                }
            }

            var badges = await new AchievementRepository(client.Database).LoadAsync(userId);
            if (!badges.Success) r.Fail("8 Badges", badges.Error.ToString());
            else r.Pass("8 Badges", $"{badges.Value.Count} badge(s), {badges.Value.FindAll(b => b.Earned).Count} earned.");

            await CheckErrorHandling(r, client);
            var missing = await learning.Content.GetLessonContentAsync("00000000-0000-0000-0000-000000000000");
            if (missing.Success && missing.Value == null) r.Pass("12 Missing record", "a lesson that doesn't exist returns 'not found' (no crash).");
            else if (!missing.Success) r.Pass("12 Missing record", $"rejected cleanly as an error ({missing.Error.Kind}), no crash.");
            else r.Fail("12 Missing record", "an unknown lesson id returned content.");

            await CheckSubmitFunction(r, learning, roadmap, includeWrite, userId);
            return Finish(r);
        }

        private static async Task CheckErrorHandling(Report r, SupabaseClient client)
        {
            var expired = await client.SendAsync("GET", "/rest/v1/units?select=id&limit=1", null, "invalid.access.token");
            var kind = expired.IsSuccess ? (SupabaseErrorKind?)null : SupabaseError.FromRestResponse(expired).Kind;
            if (kind == SupabaseErrorKind.SessionExpired)
                r.Pass("11 Expired session", "a rejected token is reported as SessionExpired (screens show 'please log in again'); " +
                                             "normal requests refresh the token once and retry first.");
            else r.Fail("11 Expired session", $"invalid token gave HTTP {expired.Status} ({kind?.ToString() ?? "success"}).");

            var settings = ScriptableObject.CreateInstance<SupabaseSettings>();
            try
            {
                JsonUtility.FromJsonOverwrite("{\"projectUrl\":\"https://sawtak-offline-check.invalid\",\"publishableKey\":\"sb_publishable_offline_check\"}", settings);
                var offline = new SupabaseClient(settings, new InMemoryStorage());
                var result = await offline.Database.SelectAsync<IdRow>("units", "id", "limit=1");
                if (!result.Success && result.Error.Kind == SupabaseErrorKind.Network)
                    r.Pass("10 Network error", "an unreachable server is reported as a Network error (screens show the 'check your connection' message).");
                else r.Fail("10 Network error", result.Success ? "unexpected success" : $"classified as {result.Error.Kind}.");
            }
            finally
            {
                UnityEngine.Object.Destroy(settings);
            }
        }

        private static async Task CheckSubmitFunction(Report r, LearningService learning, RoadmapData roadmap, bool includeWrite, string userId)
        {
            if (!includeWrite)
            {
                var probe = await SupabaseClient.Shared.Database.RpcAsync(LessonProgressRepository.SubmitFunction, "{\"p_lesson_id\":null,\"p_answers\":[]}");
                if (!probe.Success && probe.Error.Kind == SupabaseErrorKind.NotConfigured)
                    r.Fail("6 Save completion", "public.submit_lesson isn't installed: lesson completion can't be saved yet. " +
                                                "Review and run Supabase/07_submit_lesson_function.sql.");
                else if (!probe.Success)
                    r.Pass("6 Save completion", $"submit_lesson is installed (it rejected an empty call: {probe.Error.Message}). " +
                                                "Run 'Test Lesson Save' to verify a real save.");
                else r.Warn("6 Save completion", "submit_lesson accepted an empty call; it should reject a missing lesson id.");
                return;
            }

            RoadmapLesson target = null;
            if (roadmap != null)
                foreach (var unit in roadmap.Units)
                {
                    target = unit.Lessons.Find(l => l.Availability != LessonAvailability.Locked);
                    if (target != null) break;
                }
            if (target == null) { r.Fail("6 Save completion", "no available lesson to submit."); return; }

            var content = await learning.Content.GetLessonContentAsync(target.Lesson.Id);
            if (!content.Success || content.Value == null) { r.Fail("6 Save completion", "couldn't load the lesson to submit."); return; }

            var answers = new List<ExerciseAnswer>();
            foreach (var e in content.Value.Exercises)
                if (e.Kind == ExerciseKind.Choice)
                    answers.Add(new ExerciseAnswer { ExerciseId = e.Id, SelectedOptionId = (e.Options.Find(o => o.IsCorrect == true) ?? e.Options[0]).Id });

            var first = await learning.Progress.SubmitLessonAsync(target.Lesson.Id, answers);
            if (!first.Success) { r.Fail("6 Save completion", $"'{target.Lesson.Title}': {first.Error}"); return; }
            var f = first.Value;
            r.Pass("6 Save completion", $"'{target.Lesson.Title}' saved: session {Short(f.SessionId)}, score {f.Score:0}%, " +
                                        $"{f.CorrectAnswers}/{f.GradedExercises} correct, +{f.XpAwarded} XP, first completion={f.FirstCompletion}, streak {f.CurrentStreak}.");

            var again = await learning.Progress.SubmitLessonAsync(target.Lesson.Id, answers);
            if (!again.Success) r.Fail("6 Duplicate protection", again.Error.ToString());
            else if (again.Value.XpAwarded == 0 && !again.Value.FirstCompletion)
                r.Pass("6 Duplicate protection", "submitting the same lesson again awarded no extra XP.");
            else r.Fail("6 Duplicate protection", $"second submit awarded {again.Value.XpAwarded} XP (first completion={again.Value.FirstCompletion}).");

            var progress = await learning.Progress.GetProgressAsync(userId);
            if (progress.Success && progress.Value.TryGetValue(target.Lesson.Id, out var row) && row.IsCompleted)
                r.Pass("6 Progress after save", $"user_progress shows '{target.Lesson.Title}' completed, best score {row.BestScore:0}.");
            else r.Fail("6 Progress after save", progress.Success ? "no completed row for the lesson" : progress.Error.ToString());
        }

        private static string Finish(Report r)
        {
            r.Raw($"Result: {r.Passed} passed, {r.Failed} failed, {r.Warnings} warning(s).");
            return r.ToString();
        }

        private static int CountCompleted(Dictionary<string, LessonProgress> map)
        {
            int n = 0;
            foreach (var p in map.Values) if (p.IsCompleted) n++;
            return n;
        }

        private static string Short(string id) => string.IsNullOrEmpty(id) ? "-" : id.Length > 8 ? id.Substring(0, 8) + "…" : id;

        private static string Trim(string value)
        {
            if (string.IsNullOrEmpty(value)) return "-";
            value = value.Replace('\n', ' ');
            return value.Length > 120 ? value.Substring(0, 120) + "…" : value;
        }

        [Serializable] private class IdRow { public string id; }

        private sealed class InMemoryStorage : ISecureStorage
        {
            private readonly Dictionary<string, string> values = new Dictionary<string, string>();
            public bool IsHardwareBacked => false;
            public void Set(string key, string value) => values[key] = value;
            public string Get(string key) => values.TryGetValue(key, out var v) ? v : null;
            public void Remove(string key) => values.Remove(key);
        }
    }
}
