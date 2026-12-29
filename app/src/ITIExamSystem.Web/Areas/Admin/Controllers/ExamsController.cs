using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Controllers;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Admin.Controllers;

[Area(AppRoles.Admin)]
[Authorize(Policy = AppRoles.Admin)]
public sealed class ExamsController(
    AcademicRepository academicRepo,
    ExamRepository examRepo,
    SqlConnectionFactory db) : AppControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(
        int? courseId = null,
        string? type = null,
        string? state = null,
        string? q = null,
        int? inspectExamId = null,
        string? rosterSearch = null,
        int pageNo = 1)
    {
        try
        {
            var courses = await academicRepo.GetCoursesAsync();
            var exams = await examRepo.GetExamsAsync(null, courseId, type);
            var serverNow = await db.GetServerTimeAsync();

            var filtered = exams
                .Where(e => e.MatchesFilter(state, q, serverNow))
                .OrderByDescending(e => e.Start_Date)
                .ToList();

            ExamDto? inspected = null;
            ExamAnalyticsSummary? analytics = null;
            IReadOnlyList<StudentExamDto> roster = [];
            PageInfo rosterPage = new();
            bool hasPendingAttempts = false;

            if (inspectExamId.HasValue)
            {
                inspected = exams.FirstOrDefault(e => e.ExamID == inspectExamId.Value)
                    ?? (await examRepo.GetExamsAsync(examId: inspectExamId.Value)).FirstOrDefault();
                if (inspected is not null)
                {
                    roster = await examRepo.GetStudentExamsAsync(examId: inspected.ExamID);
                    var examQuestions = await examRepo.GetExamQuestionsAdminAsync(examId: inspected.ExamID);
                    IReadOnlyList<StudentAnswerDetailDto>? details = serverNow > inspected.End_Date
                        ? await examRepo.GetStudentAnswerDetailsAsync(examId: inspected.ExamID)
                        : null;
                    analytics = ExamAnalyticsCalculator.Calculate(roster, details, examQuestions);
                    hasPendingAttempts = roster.Any(r => !r.SubmitTime.HasValue);

                    string term = (rosterSearch ?? "").Trim();
                    (roster, rosterPage) = Paging.Slice(roster.Where(r => r.MatchesSearch(term)).ToList(), pageNo, "roster");
                }
            }

            return View(new AdminExamsViewModel
            {
                Exams = filtered,
                Courses = courses,
                FilterCourseId = courseId,
                FilterType = type,
                FilterState = state,
                SearchQuery = q,
                InspectedExam = inspected,
                InspectedAnalytics = analytics,
                InspectedRoster = roster,
                RosterPage = rosterPage,
                RosterSearch = rosterSearch,
                HasPendingAttempts = hasPendingAttempts,
                ServerNow = serverNow
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Exams");
            return View(new AdminExamsViewModel { ServerNow = DateTime.Now });
        }
    }

    [HttpPost]
    public async Task<IActionResult> CloseExpired(int examId, int graceMinutes = 5)
    {
        int clampedGrace = InputValidators.ClampGraceMinutes(graceMinutes);
        int closed = 0;
        bool ok = await ExecuteSafeAsync(async () =>
            closed = await examRepo.CloseUnsubmittedExamsAsync(examId, clampedGrace));
        if (ok)
        {
            LogAudit("CloseExpiredAttempts", $"ExamID={examId}, Grace={clampedGrace}, Closed={closed}");
            TempData["Success"] = $"Closed {closed} expired unsubmitted attempt(s) for Exam #{examId}.";
        }

        return RedirectToAction(nameof(Index), new { inspectExamId = examId });
    }

    [HttpGet]
    public async Task<IActionResult> ExportExamCsv(int examId)
    {
        try
        {
            var roster = await examRepo.GetStudentExamsAsync(examId: examId);
            LogAudit("ExportExamGradesCsv", $"ExamID={examId}, Rows={roster.Count}");
            return CsvFile(CsvFormatter.ExamRoster(roster), $"ITI_Exam_{examId}_Grades_{DateTime.Now:yyyyMMdd}.csv");
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.ExportExamCsv");
            return RedirectToAction(nameof(Index), new { inspectExamId = examId });
        }
    }
}
