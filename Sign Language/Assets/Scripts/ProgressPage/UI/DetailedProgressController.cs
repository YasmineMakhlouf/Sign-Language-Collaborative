using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using SawtakBeidak.Core;
using SawtakBeidak.Learning;
using SawtakBeidak.Localization;
using SawtakBeidak.Profile.UI;
using SawtakBeidak.Supabase;
using SawtakBeidak.Theming;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SawtakBeidak.ProgressPage
{
    public static class DetailedProgressNavigation
    {
        public static string UnitId { get; private set; }
        public static bool StartWithMistakes { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            UnitId = null;
            StartWithMistakes = false;
        }

        public static void Open(string unitId = null, bool mistakes = false)
        {
            UnitId = unitId;
            StartWithMistakes = mistakes;
            SceneTransition.Push(SceneNames.DetailedProgress);
        }

        internal static void Clear()
        {
            UnitId = null;
            StartWithMistakes = false;
        }

        internal static void ReturnToMistakes()
        {
            UnitId = null;
            StartWithMistakes = true;
        }
    }

    public class DetailedProgressController : MonoBehaviour
    {
        private enum Page { Overview, Unit, Quiz, Mistakes }

        [Header("Header")]
        [SerializeField] private Button backButton;
        [SerializeField] private TMP_Text titleLabel;
        [SerializeField] private TMP_Text subtitleLabel;

        [Header("Pages")]
        [SerializeField] private ScrollRect overviewPage;
        [SerializeField] private ScrollRect unitPage;
        [SerializeField] private ScrollRect quizPage;
        [SerializeField] private ScrollRect mistakesPage;

        [Header("Overview")]
        [SerializeField] private StatCardView overallCard;
        [SerializeField] private StatCardView unitsCard;
        [SerializeField] private StatCardView lessonsCard;
        [SerializeField] private StatCardView quizzesCard;
        [SerializeField] private StatCardView starsCard;
        [SerializeField] private StatCardView xpCard;
        [SerializeField] private ProgressBarView overallBar;
        [SerializeField] private DetailRowView mistakesEntry;
        [SerializeField] private RectTransform unitsList;
        [SerializeField] private RectTransform quizzesList;

        [Header("Unit")]
        [SerializeField] private DetailRowView unitSummary;
        [SerializeField] private RectTransform lessonsList;

        [Header("Quiz")]
        [SerializeField] private StatCardView latestCard;
        [SerializeField] private StatCardView bestCard;
        [SerializeField] private StatCardView attemptsCard;
        [SerializeField] private StatCardView bestStarsCard;
        [SerializeField] private StatCardView passedCard;
        [SerializeField] private StatCardView quizMistakesCard;
        [SerializeField] private TMP_Text quizNote;
        [SerializeField] private RectTransform attemptsList;
        [SerializeField] private TMP_Text answersTitle;
        [SerializeField] private RectTransform answersList;
        [SerializeField] private TMP_Text answersMessage;

        [Header("Mistakes")]
        [SerializeField] private RectTransform mistakesList;
        [SerializeField] private Button showFixedButton;
        [SerializeField] private TMP_Text showFixedLabel;
        [SerializeField] private TMP_Text mistakesMessage;

        [Header("Review")]
        [SerializeField] private MistakeReviewPanel reviewPanel;

        [Header("Prefabs and icons")]
        [SerializeField] private DetailRowView rowPrefab;
        [SerializeField] private Sprite unitIcon;
        [SerializeField] private Sprite unitDoneIcon;
        [SerializeField] private Sprite lessonIcon;
        [SerializeField] private Sprite quizIcon;
        [SerializeField] private Sprite attemptIcon;
        [SerializeField] private Sprite mistakeIcon;
        [SerializeField] private Sprite answerIcon;

        [Header("States")]
        [SerializeField] private GameObject loadingState;
        [SerializeField] private GameObject errorState;
        [SerializeField] private TMP_Text errorLabel;
        [SerializeField] private Button retryButton;
        [SerializeField] private ToastView toast;

        private readonly List<Page> pages = new List<Page>();
        private LearningDetailsRepository repository;
        private LearningDetailsDto details;
        private DetailUnitDto currentUnit;
        private DetailLessonDto currentQuiz;
        private bool includeFixed;
        private int loadVersion;
        private int answersVersion;
        private int mistakesVersion;

        private void Awake()
        {
            if (backButton != null) backButton.onClick.AddListener(() => HandleBack());
            if (retryButton != null) retryButton.onClick.AddListener(() => _ = LoadAsync());
            if (showFixedButton != null) showFixedButton.onClick.AddListener(() => { includeFixed = !includeFixed; _ = LoadMistakesAsync(); });
            if (reviewPanel != null)
            {
                reviewPanel.gameObject.SetActive(false);
                reviewPanel.RetryRequested += StartRetry;
            }
        }

        private void StartRetry(ReviewMistakeDto mistake)
        {
            if (mistake == null) return;
            DetailedProgressNavigation.ReturnToMistakes();
            if (!Learning.Quiz.MistakeRetry.Open(mistake.lesson_id, mistake.exercise_id)) DetailedProgressNavigation.Clear();
        }

        private void Start()
        {
            repository = LearningDetailsRepository.Create();
            _ = LoadAsync();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame || SceneTransition.BackHandledThisFrame) return;
            SceneTransition.MarkBackHandled();
            HandleBack();
        }

        private bool HandleBack()
        {
            if (reviewPanel != null && reviewPanel.HandleBack()) return true;
            if (pages.Count > 1)
            {
                pages.RemoveAt(pages.Count - 1);
                if (pages[pages.Count - 1] == Page.Mistakes) _ = LoadMistakesAsync();
                ShowPage(pages[pages.Count - 1], false);
                return true;
            }
            if (SceneTransition.IsLoading) return true;
            if (SceneTransition.CanPop) SceneTransition.Pop();
            else SceneTransition.LoadScene(SceneNames.Profile);
            return true;
        }

        private async Task LoadAsync()
        {
            int version = ++loadVersion;
            SetState(loading: true);
            if (repository == null)
            {
                SetState(error: Loc.T("Accounts aren't connected."));
                return;
            }
            var result = await repository.LoadAsync();
            if (this == null || version != loadVersion) return;
            if (!result.Success)
            {
                SetState(error: result.Error.Kind == SupabaseErrorKind.NotConfigured
                    ? Loc.T("Detailed progress isn't set up on the server yet.")
                    : result.Error.Kind == SupabaseErrorKind.NotSignedIn ? Loc.T("Log in to see your progress.")
                    : Loc.T("Couldn't load your progress. Check your connection and try again."));
                return;
            }
            details = result.Value;
            SetState();
            RenderOverview();

            pages.Clear();
            pages.Add(Page.Overview);
            string unitId = DetailedProgressNavigation.UnitId;
            bool mistakes = DetailedProgressNavigation.StartWithMistakes;
            DetailedProgressNavigation.Clear();
            var unit = unitId != null ? Array.Find(details.units ?? new DetailUnitDto[0], u => u != null && u.id == unitId) : null;
            if (unit != null) OpenUnit(unit);
            else if (mistakes) OpenMistakes();
            else ShowPage(Page.Overview, true);
        }

        private void SetState(bool loading = false, string error = null)
        {
            if (loadingState != null) loadingState.SetActive(loading);
            if (errorState != null) errorState.SetActive(error != null);
            if (errorLabel != null && error != null) errorLabel.text = error;
            bool ready = !loading && error == null;
            foreach (var page in new[] { overviewPage, unitPage, quizPage, mistakesPage })
                if (page != null && !ready) page.gameObject.SetActive(false);
        }

        private void ShowPage(Page page, bool resetScroll)
        {
            SetPage(overviewPage, page == Page.Overview, resetScroll);
            SetPage(unitPage, page == Page.Unit, resetScroll);
            SetPage(quizPage, page == Page.Quiz, resetScroll);
            SetPage(mistakesPage, page == Page.Mistakes, resetScroll);
            switch (page)
            {
                case Page.Overview: SetTitle(Loc.T("Detailed Progress"), Loc.T("Everything you've learned so far")); break;
                case Page.Unit: SetTitle(Loc.T(currentUnit?.title ?? ""), Loc.T("Lessons and quizzes")); break;
                case Page.Quiz: SetTitle(Loc.T(currentQuiz?.title ?? ""), Loc.T(currentUnit?.title ?? "")); break;
                case Page.Mistakes: SetTitle(Loc.T("Mistakes to Review"), Loc.T("Watch Sima, then tap Try Again to fix a mistake")); break;
            }
        }

        private static void SetPage(ScrollRect page, bool active, bool resetScroll)
        {
            if (page == null) return;
            page.gameObject.SetActive(active);
            if (active && resetScroll) page.verticalNormalizedPosition = 1f;
        }

        private void Push(Page page)
        {
            pages.Add(page);
            ShowPage(page, true);
        }

        private void SetTitle(string title, string subtitle)
        {
            if (titleLabel != null) titleLabel.text = title;
            if (subtitleLabel != null)
            {
                subtitleLabel.text = subtitle;
                subtitleLabel.gameObject.SetActive(!string.IsNullOrEmpty(subtitle));
            }
        }

        private void RenderOverview()
        {
            var o = LearningDetailsMath.Overview(details);
            Stat(overallCard, LearningDetailsMath.Percent(o.OverallPercent), Loc.T("Overall progress"));
            if (overallBar != null) overallBar.SetProgress(o.OverallPercent / 100f);
            Stat(unitsCard, o.UnitsCompleted + " / " + o.UnitsTotal,
                o.UnitsInProgress > 0 ? Loc.T("Units completed ({0} in progress)", o.UnitsInProgress) : Loc.T("Units completed"));
            Stat(lessonsCard, o.LessonsCompleted + " / " + o.LessonsTotal, Loc.T("Lessons completed"));
            Stat(quizzesCard, o.QuizzesPassed + " / " + o.QuizzesTotal, Loc.T("Quizzes passed ({0} attempted)", o.QuizzesAttempted));
            Stat(starsCard, o.StarsEarned + " / " + o.StarsPossible, Loc.T("Stars earned"));
            if (xpCard != null)
            {
                xpCard.SetCaption(Loc.T("Total XP"));
                xpCard.SetNumber(o.XpTotal);
            }
            if (mistakesEntry != null)
                mistakesEntry.Bind(new DetailRowData
                {
                    Title = Loc.T("Mistakes to Review"),
                    Subtitle = o.ActiveMistakes > 0
                        ? Loc.T("{0} to review · {1} fixed", o.ActiveMistakes, o.ResolvedMistakes)
                        : o.ResolvedMistakes > 0 ? Loc.T("Nothing to review. You fixed {0} mistakes.", o.ResolvedMistakes)
                        : Loc.T("Nothing to review right now."),
                    Value = o.ActiveMistakes.ToString(CultureInfo.InvariantCulture),
                    Icon = mistakeIcon,
                    IconRole = o.ActiveMistakes > 0 ? ThemeRole.Error : ThemeRole.Success,
                    Chevron = true,
                    Clicked = OpenMistakes,
                });

            Clear(unitsList);
            Clear(quizzesList);
            foreach (var unit in details.units ?? new DetailUnitDto[0])
            {
                if (unit?.lessons == null || unit.lessons.Length == 0) continue;
                var captured = unit;
                AddRow(unitsList, UnitRow(unit, () => OpenUnit(captured)));
                foreach (var lesson in unit.lessons)
                {
                    if (lesson == null || !lesson.IsQuiz) continue;
                    var quiz = lesson;
                    AddRow(quizzesList, QuizRow(quiz, () => { currentUnit = captured; OpenQuiz(quiz); }));
                }
            }
        }

        private DetailRowData UnitRow(DetailUnitDto unit, Action clicked)
        {
            var state = LearningDetailsMath.StateOf(unit);
            int done = LearningDetailsMath.CompletedLessons(unit);
            int mistakes = LearningDetailsMath.ActiveMistakes(unit);
            string subtitle = Loc.T("{0} of {1} lessons completed", done, unit.lessons.Length);
            if (mistakes > 0) subtitle += "\n" + Loc.T("{0} mistakes to review", mistakes);
            return new DetailRowData
            {
                Title = Loc.T(unit.title),
                Subtitle = subtitle,
                Value = LearningDetailsMath.Percent(LearningDetailsMath.UnitPercent(unit)),
                Icon = state == UnitState.Completed ? unitDoneIcon : unitIcon,
                IconRole = state == UnitState.Completed ? ThemeRole.Success : state == UnitState.InProgress ? ThemeRole.Current : ThemeRole.Locked,
                Pill = Loc.T(state == UnitState.Completed ? "Completed" : state == UnitState.InProgress ? "In progress" : "Not started"),
                PillRole = state == UnitState.Completed ? ThemeRole.Success : state == UnitState.InProgress ? ThemeRole.Current : ThemeRole.Locked,
                Progress = LearningDetailsMath.UnitPercent(unit) / 100f,
                Chevron = clicked != null,
                Clicked = clicked,
            };
        }

        private DetailRowData QuizRow(DetailLessonDto quiz, Action clicked)
        {
            var latest = quiz.Latest;
            var best = LearningDetailsMath.BestScore(quiz);
            string subtitle;
            if (quiz.attempts_total == 0) subtitle = Loc.T("Not attempted yet");
            else
            {
                subtitle = Loc.T("Latest {0} · Best {1}", latest != null ? LearningDetailsMath.Percent(latest.score) : "–",
                                 best.HasValue ? LearningDetailsMath.Percent(best.Value) : "–") + "\n" +
                           Loc.T("{0} attempts · last on {1}", quiz.attempts_total, FormatDate(latest?.completed_at ?? quiz.last_played_at));
                if (quiz.active_mistakes > 0) subtitle += " · " + Loc.T("{0} mistakes to review", quiz.active_mistakes);
            }
            return new DetailRowData
            {
                Title = Loc.T(quiz.title),
                Subtitle = subtitle,
                Value = best.HasValue ? LearningDetailsMath.Percent(best.Value) : null,
                Icon = quizIcon,
                IconRole = quiz.IsCompleted ? ThemeRole.Success : quiz.attempts_total > 0 ? ThemeRole.Current : ThemeRole.Locked,
                Pill = Loc.T(quiz.IsCompleted ? "Passed" : quiz.attempts_total > 0 ? "Not passed yet" : "Not attempted"),
                PillRole = quiz.IsCompleted ? ThemeRole.Success : quiz.attempts_total > 0 ? ThemeRole.Error : ThemeRole.Locked,
                Stars = quiz.attempts_total > 0 ? LearningDetailsMath.BestStars(quiz) : -1,
                Chevron = clicked != null,
                Clicked = clicked,
            };
        }

        private DetailRowData LessonRow(DetailLessonDto lesson)
        {
            string subtitle;
            if (lesson.IsCompleted)
                subtitle = Loc.T("Completed on {0}", FormatDate(lesson.first_completed_at));
            else if (lesson.IsStarted)
                subtitle = Loc.T("Started · last practiced {0}", FormatDate(lesson.last_played_at));
            else subtitle = Loc.T("Not started");
            if (lesson.progress_attempts > 0) subtitle += "\n" + Loc.T("Practiced {0} times", lesson.progress_attempts);
            return new DetailRowData
            {
                Title = Loc.T(lesson.title),
                Subtitle = subtitle,
                Icon = lessonIcon,
                IconRole = lesson.IsCompleted ? ThemeRole.Success : lesson.IsStarted ? ThemeRole.Current : ThemeRole.Locked,
                Pill = Loc.T(lesson.IsCompleted ? "Completed" : lesson.IsStarted ? "In progress" : "Not started"),
                PillRole = lesson.IsCompleted ? ThemeRole.Success : lesson.IsStarted ? ThemeRole.Current : ThemeRole.Locked,
            };
        }

        private void OpenUnit(DetailUnitDto unit)
        {
            currentUnit = unit;
            if (unitSummary != null)
            {
                var row = UnitRow(unit, null);
                if (!string.IsNullOrEmpty(unit.description)) row.Subtitle = Loc.T(unit.description) + "\n" + row.Subtitle;
                unitSummary.Bind(row);
            }
            Clear(lessonsList);
            foreach (var lesson in unit.lessons ?? new DetailLessonDto[0])
            {
                if (lesson == null) continue;
                var captured = lesson;
                AddRow(lessonsList, lesson.IsQuiz ? QuizRow(lesson, () => OpenQuiz(captured)) : LessonRow(lesson));
            }
            Push(Page.Unit);
        }

        private void OpenQuiz(DetailLessonDto quiz)
        {
            currentQuiz = quiz;
            var latest = quiz.Latest;
            var best = LearningDetailsMath.BestScore(quiz);
            Stat(latestCard, latest != null ? LearningDetailsMath.Percent(latest.score) : "–", Loc.T("Latest score"));
            Stat(bestCard, best.HasValue ? LearningDetailsMath.Percent(best.Value) : "–", Loc.T("Best score"));
            Stat(attemptsCard, quiz.attempts_total.ToString(CultureInfo.InvariantCulture), Loc.T("Attempts"));
            Stat(bestStarsCard, LearningDetailsMath.BestStars(quiz) + " / 3", Loc.T("Best stars"));
            Stat(passedCard, Loc.T(quiz.IsCompleted ? "Yes" : "Not yet"), Loc.T("Passed"));
            Stat(quizMistakesCard, quiz.active_mistakes.ToString(CultureInfo.InvariantCulture), Loc.T("Mistakes remaining"));
            if (quizNote != null)
                quizNote.text = Loc.T("Pass mark: {0} · {1} hearts per attempt", LearningDetailsMath.Percent(quiz.passing_score), quiz.max_mistakes) + "\n" +
                                Loc.T("Your best result is kept for stars and XP. Your latest result is shown separately.");

            Clear(attemptsList);
            var attempts = quiz.attempts ?? new DetailAttemptDto[0];
            for (int i = 0; i < attempts.Length; i++)
            {
                var attempt = attempts[i];
                if (attempt == null) continue;
                int number = quiz.attempts_total - i;
                AddRow(attemptsList, new DetailRowData
                {
                    Title = Loc.T("Attempt {0}", number),
                    Subtitle = FormatDate(attempt.completed_at) + "\n" +
                               Loc.T("{0} of {1} correct · {2} mistakes", attempt.correct, Math.Max(quiz.graded, attempt.answered), attempt.mistakes),
                    Value = LearningDetailsMath.Percent(attempt.score),
                    Icon = attemptIcon,
                    IconRole = attempt.Passed ? ThemeRole.Success : ThemeRole.Error,
                    Pill = Loc.T(attempt.Passed ? "Passed" : "Not passed"),
                    PillRole = attempt.Passed ? ThemeRole.Success : ThemeRole.Error,
                    Stars = attempt.Passed ? LearningDetailsMath.AttemptStars(attempt, quiz) : -1,
                    Chevron = true,
                    Clicked = () => _ = LoadAnswersAsync(attempt, number),
                });
            }
            if (quiz.attempts_total > attempts.Length && attemptsList != null)
                AddRow(attemptsList, new DetailRowData { Title = Loc.T("Older attempts"), Subtitle = Loc.T("Only your latest {0} attempts are listed.", attempts.Length) });

            Clear(answersList);
            if (attempts.Length > 0 && attempts[0] != null) _ = LoadAnswersAsync(attempts[0], quiz.attempts_total);
            else
            {
                if (answersTitle != null) answersTitle.text = Loc.T("Answers");
                SetMessage(answersMessage, Loc.T("Take the quiz to see your answers here."));
            }
            Push(Page.Quiz);
        }

        private async Task LoadAnswersAsync(DetailAttemptDto attempt, int number)
        {
            int version = ++answersVersion;
            if (answersTitle != null) answersTitle.text = Loc.T("Answers in attempt {0}", number);
            Clear(answersList);
            SetMessage(answersMessage, Loc.T("Loading answers…"));
            var result = await repository.LoadAttemptAsync(attempt.session_id);
            if (this == null || version != answersVersion) return;
            if (!result.Success)
            {
                SetMessage(answersMessage, Loc.T("Couldn't load the answers. Check your connection and try again."));
                return;
            }
            var answers = result.Value;
            if (answers.Length == 0)
            {
                SetMessage(answersMessage, Loc.T("No answer details were saved for this attempt."));
                return;
            }
            SetMessage(answersMessage, null);
            for (int i = 0; i < answers.Length; i++)
            {
                var answer = answers[i];
                if (answer == null) continue;
                var summary = answer.summary ?? new AnswerSummaryDto();
                bool open = !answer.is_correct && answer.review_status == "active";
                bool fixedLater = !answer.is_correct && answer.review_status == "resolved";
                var mistake = answer.is_correct ? null : new ReviewMistakeDto
                {
                    exercise_id = answer.exercise_id, lesson_id = currentQuiz?.id, lesson_title = currentQuiz?.title,
                    unit_title = currentUnit?.title, status = open ? "active" : "resolved", wrong_count = 1, summary = summary,
                };
                AddRow(answersList, new DetailRowData
                {
                    Title = Loc.T("Question {0}", i + 1) + ": " + Loc.T(summary.prompt ?? ""),
                    Subtitle = answer.is_correct ? Loc.T("Correct answer: {0}", MistakeReviewPanel.SignName(summary.correct_text))
                                                 : MistakeReviewPanel.Explain(summary, 0),
                    Icon = answerIcon,
                    IconRole = answer.is_correct ? ThemeRole.Success : ThemeRole.Error,
                    Pill = Loc.T(answer.is_correct ? "Correct" : open ? "To review" : fixedLater ? "Fixed later" : "Wrong"),
                    PillRole = answer.is_correct || fixedLater ? ThemeRole.Success : ThemeRole.Error,
                    Chevron = mistake != null,
                    Clicked = mistake != null ? () => OpenReview(mistake) : (Action)null,
                });
            }
        }

        private void OpenMistakes()
        {
            if (pages.Count == 0 || pages[pages.Count - 1] != Page.Mistakes) Push(Page.Mistakes);
            _ = LoadMistakesAsync();
        }

        private async Task LoadMistakesAsync()
        {
            int version = ++mistakesVersion;
            if (showFixedLabel != null) showFixedLabel.text = Loc.T(includeFixed ? "Hide fixed mistakes" : "Show fixed mistakes");
            Clear(mistakesList);
            SetMessage(mistakesMessage, Loc.T("Loading your mistakes…"));
            if (repository == null) return;
            var result = await repository.LoadMistakesAsync(includeFixed);
            if (this == null || version != mistakesVersion) return;
            if (!result.Success)
            {
                SetMessage(mistakesMessage, Loc.T("Couldn't load your mistakes. Check your connection and try again."));
                return;
            }
            var items = result.Value;
            int active = 0;
            foreach (var item in items) if (item != null && item.IsActive) active++;
            SetMessage(mistakesMessage, items.Length == 0
                ? Loc.T(includeFixed ? "You haven't made any quiz mistakes yet." : "No mistakes to review. Great job!")
                : active == 0 ? Loc.T("Everything here is fixed. Great job!") : null);
            foreach (var item in items)
            {
                if (item == null) continue;
                var captured = item;
                var summary = item.summary ?? new AnswerSummaryDto();
                string demo = LearningDetailsMath.DemoSign(summary, 0);
                string subtitle = Loc.T(item.lesson_title ?? "") + " · " + Loc.T("Last missed {0}", FormatDate(item.last_wrong_at));
                if (item.wrong_count > 1) subtitle += " · " + Loc.T("Missed {0} times", item.wrong_count);
                if (!item.IsActive) subtitle += "\n" + Loc.T("Fixed on {0}", FormatDate(item.resolved_at));
                AddRow(mistakesList, new DetailRowData
                {
                    Title = Loc.T(string.IsNullOrEmpty(summary.prompt) ? "Mistake to review" : summary.prompt),
                    Subtitle = subtitle,
                    Value = summary.IsMatching
                        ? (summary.wrong_pairs != null && summary.wrong_pairs.Length > 1 ? Loc.T("{0} pairs", summary.wrong_pairs.Length) : MistakeReviewPanel.SignName(demo))
                        : MistakeReviewPanel.SignName(demo),
                    Icon = mistakeIcon,
                    IconRole = item.IsActive ? ThemeRole.Error : ThemeRole.Success,
                    Pill = Loc.T(item.IsActive ? "To review" : "Fixed"),
                    PillRole = item.IsActive ? ThemeRole.Error : ThemeRole.Success,
                    Chevron = true,
                    Clicked = () => OpenReview(captured),
                });
            }
        }

        private void OpenReview(ReviewMistakeDto mistake)
        {
            if (reviewPanel == null || mistake == null) return;
            reviewPanel.Open(mistake);
        }

        private void AddRow(RectTransform list, DetailRowData data)
        {
            if (list == null || rowPrefab == null) return;
            var row = Instantiate(rowPrefab, list);
            row.gameObject.name = "Row";
            ThemeManager.ApplyTo(row.gameObject);
            row.Bind(data);
        }

        private static void Clear(RectTransform list)
        {
            if (list == null) return;
            for (int i = list.childCount - 1; i >= 0; i--) Destroy(list.GetChild(i).gameObject);
        }

        private static void Stat(StatCardView card, string value, string caption)
        {
            if (card == null) return;
            card.SetCaption(caption);
            card.SetText(value);
        }

        private static void SetMessage(TMP_Text label, string message)
        {
            if (label == null) return;
            label.gameObject.SetActive(!string.IsNullOrEmpty(message));
            label.text = message ?? string.Empty;
        }

        private static string FormatDate(string value)
        {
            var date = LearningDetailsMath.ParseDate(value);
            if (!date.HasValue) return "–";
            var local = date.Value.ToLocalTime();
            return Loc.IsArabic ? local.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)
                                : local.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        }
    }
}
