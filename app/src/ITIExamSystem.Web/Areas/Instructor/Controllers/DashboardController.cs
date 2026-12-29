using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Instructor.Controllers;

public sealed class DashboardController(
    AcademicRepository academicRepo,
    ExamRepository examRepo,
    ReportRepository reportRepo) : InstructorAreaControllerBase(academicRepo)
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        try
        {
            var assignments = await GetMyAssignmentsAsync();
            var assignedCourseIds = assignments.Select(a => a.CourseID).Distinct().ToList();
            var statsTask = reportRepo.GetInstructorCoursesReportAsync(CurrentUserId);

            var examTasks = assignedCourseIds.Select(cid => examRepo.GetExamsAsync(courseId: cid)).ToArray();
            await Task.WhenAll(examTasks);

            var myExams = examTasks
                .SelectMany(t => t.Result)
                .OrderByDescending(e => e.Start_Date)
                .ToList();

            return View(new InstructorDashboardViewModel
            {
                InstructorName = CurrentUserName,
                CourseStats = await statsTask,
                Assignments = assignments,
                Exams = myExams
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Instructor.Dashboard");
            return View(new InstructorDashboardViewModel { InstructorName = CurrentUserName });
        }
    }
}
