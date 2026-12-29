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
public sealed class GradesController(
    AcademicRepository academicRepo,
    ExamRepository examRepo,
    SqlConnectionFactory db) : AppControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(string standing = "all", string? type = null)
    {
        try
        {
            var profile = (await academicRepo.GetStudentsAsync(studentId: CurrentUserId)).FirstOrDefault()
                ?? new StudentDto { StudentID = CurrentUserId, FullName = CurrentUserName };
            var history = await examRepo.GetStudentExamsAsync(studentId: CurrentUserId);
            var serverNow = await db.GetServerTimeAsync();

            bool hasUnreleased = history.Any(h => h.SubmitTime.HasValue && !h.IsGradeReleased(serverNow));

            var filteredHistory = history.Where(h =>
            {
                bool released = h.IsGradeReleased(serverNow);
                bool standingOk = standing switch
                {
                    "pass" => released && h.Grade.HasValue && h.IsPassed,
                    "fail" => released && h.Grade.HasValue && !h.IsPassed,
                    "ungraded" => !released || !h.Grade.HasValue,
                    _ => true
                };
                bool typeOk = string.IsNullOrWhiteSpace(type) ||
                    string.Equals(h.ExamType, type, StringComparison.OrdinalIgnoreCase);
                return standingOk && typeOk;
            }).OrderByDescending(e => e.ExamWindowStart).ToList();

            return View(new StudentTranscriptViewModel
            {
                Profile = profile,
                ExamHistory = filteredHistory,
                ServerNow = serverNow,
                FilterStanding = standing,
                FilterType = type,
                HasUnreleasedActiveExams = hasUnreleased
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Student.Grades");
            return View(new StudentTranscriptViewModel { ServerNow = DateTime.Now });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Review(int id)
    {
        try
        {
            var studentExam = (await examRepo.GetStudentExamsAsync(CurrentUserId, id)).FirstOrDefault();
            if (studentExam is null)
            {
                TempData["Error"] = "Exam record not found for your account.";
                return RedirectToAction(nameof(Index));
            }

            // EX-03 fix: Block access to Review before submission so upcoming/in-progress exam papers can NEVER leak
            if (!studentExam.SubmitTime.HasValue)
            {
                TempData["Error"] = "Answer review becomes available only after you submit your exam.";
                return RedirectToAction("Index", "Dashboard");
            }

            return View(new StudentExamReviewViewModel
            {
                StudentExam = studentExam,
                AnswerSheet = await examRepo.GetAnswerSheetAsync(CurrentUserId, id),
                ServerNow = await db.GetServerTimeAsync()
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Student.Grades.Review");
            return RedirectToAction(nameof(Index));
        }
    }
}
