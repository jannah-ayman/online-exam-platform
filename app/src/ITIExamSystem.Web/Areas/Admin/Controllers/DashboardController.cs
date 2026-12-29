using ITIExamSystem.Core.Entities;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Controllers;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Admin.Controllers;

[Area(AppRoles.Admin)]
[Authorize(Policy = AppRoles.Admin)]
public sealed class DashboardController(AcademicRepository academicRepo, ExamRepository examRepo) : AppControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        try
        {
            var branchesTask = academicRepo.GetBranchesAsync();
            var tracksTask = academicRepo.GetTracksAsync();
            var coursesTask = academicRepo.GetCoursesAsync();
            var instructorsTask = academicRepo.GetInstructorsAsync();
            var studentsTask = academicRepo.GetStudentsAsync();
            var examsTask = examRepo.GetExamsAsync();

            await Task.WhenAll(branchesTask, tracksTask, coursesTask, instructorsTask, studentsTask, examsTask);

            var students = await studentsTask;
            var active = students.Where(s => string.Equals(s.Status, "Active", StringComparison.OrdinalIgnoreCase)).ToList();

            return View(new AdminDashboardViewModel
            {
                BranchesCount = (await branchesTask).Count,
                TracksCount = (await tracksTask).Count,
                CoursesCount = (await coursesTask).Count,
                InstructorsCount = (await instructorsTask).Count,
                ActiveStudentsCount = active.Count,
                GraduatedStudentsCount = students.Count(s => string.Equals(s.Status, "Graduated", StringComparison.OrdinalIgnoreCase)),
                SuspendedStudentsCount = students.Count(s => string.Equals(s.Status, "Suspended", StringComparison.OrdinalIgnoreCase)),
                ExamsCount = (await examsTask).Count,
                StudentsByTrack = active.GroupBy(s => s.TrackName)
                    .Select(g => (g.Key, g.Count()))
                    .OrderByDescending(g => g.Item2).ThenBy(g => g.Item1)
                    .Take(8).ToList()
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Dashboard");
            return View(new AdminDashboardViewModel());
        }
    }
}
