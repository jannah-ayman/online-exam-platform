using System.Globalization;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Infrastructure.Data;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Controllers;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Student.Controllers;

[Area(AppRoles.Student)]
[Authorize(Policy = AppRoles.Student)]
public sealed class DashboardController(
    AcademicRepository academicRepo,
    ExamRepository examRepo,
    SqlConnectionFactory db) : AppControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(string state = "all", string? q = null)
    {
        try
        {
            var profile = (await academicRepo.GetStudentsAsync(studentId: CurrentUserId)).FirstOrDefault();
            if (profile is null)
            {
                TempData["Error"] = "Your student profile could not be loaded.";
                return View(new StudentDashboardViewModel { ServerNow = DateTime.Now });
            }

            var allExams = await examRepo.GetStudentExamsAsync(studentId: CurrentUserId);
            var serverNow = await db.GetServerTimeAsync();

            int openTotal = allExams.Count(e => e.GetState(serverNow) == AttemptState.Open);
            int completedTotal = allExams.Count(e => e.SubmitTime.HasValue);

            string term = (q ?? "").Trim();
            var filtered = StudentExamDto.InStudentOrder(allExams.Where(e =>
            {
                var current = e.GetState(serverNow);
                bool stateOk = state switch
                {
                    "open" => current == AttemptState.Open,
                    "upcoming" => current == AttemptState.Upcoming,
                    "completed" => current == AttemptState.Submitted,
                    "closed" => current == AttemptState.Expired,
                    _ => true
                };

                bool searchOk = string.IsNullOrEmpty(term) ||
                    (e.CourseName ?? "").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.ExamID.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.OrdinalIgnoreCase);

                return stateOk && searchOk;
            }), serverNow);

            return View(new StudentDashboardViewModel
            {
                Profile = profile,
                Exams = filtered,
                TotalRegisteredCount = allExams.Count,
                OpenExamsCount = openTotal,
                CompletedExamsCount = completedTotal,
                ServerNow = serverNow,
                FilterState = state,
                SearchQuery = q
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Student.Dashboard");
            return View(new StudentDashboardViewModel { ServerNow = DateTime.Now });
        }
    }
}
