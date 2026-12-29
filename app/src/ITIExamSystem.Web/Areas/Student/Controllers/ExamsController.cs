using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Controllers;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Student.Controllers;

[Area(AppRoles.Student)]
[Authorize(Policy = AppRoles.Student)]
public sealed class ExamsController(
    AcademicRepository academicRepo,
    ExamRepository examRepo,
    ReportRepository reportRepo,
    SqlConnectionFactory db) : AppControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Start(int examId)
    {
        var profile = (await academicRepo.GetStudentsAsync(studentId: CurrentUserId)).FirstOrDefault();
        if (profile is null || !string.Equals(profile.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Error"] = "Only active students can start examinations.";
            return RedirectToAction("Index", "Dashboard");
        }

        var questions = await examRepo.GetExamQuestionsAdminAsync(examId: examId);
        if (questions.Count == 0)
        {
            TempData["Error"] = "This exam does not have published questions yet. Please contact your instructor.";
            return RedirectToAction("Index", "Dashboard");
        }

        bool ok = await ExecuteSafeAsync(async () =>
        {
            await examRepo.StartExamAsync(CurrentUserId, examId);
        });

        if (ok)
        {
            LogAudit("ExamStarted", $"ExamID={examId}");
            return RedirectToAction(nameof(Take), new { id = examId });
        }

        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet]
    public async Task<IActionResult> Take(int id)
    {
        try
        {
            var registration = (await examRepo.GetStudentExamsAsync(CurrentUserId, id)).FirstOrDefault();
            if (registration is null)
            {
                TempData["Error"] = "You are not registered for this exam.";
                return RedirectToAction("Index", "Dashboard");
            }

            if (registration.SubmitTime.HasValue)
            {
                TempData["Success"] = "You have already submitted this exam.";
                return RedirectToAction("Review", "Grades", new { id });
            }

            // EX-08 & SEC-11 fix: GET /Take must NEVER start an unstarted exam; require prior POST /Start
            if (!registration.StartTime.HasValue)
            {
                TempData["Error"] = "Please click Start Exam from your dashboard to confirm and start your timed attempt.";
                return RedirectToAction("Index", "Dashboard");
            }

            var preCheckNow = await db.GetServerTimeAsync();
            if (registration.IsExpiredUnsubmitted(preCheckNow))
            {
                TempData["Error"] = "Your allotted duration for this exam has already expired.";
                return RedirectToAction("Index", "Dashboard");
            }

            var exam = (await examRepo.GetExamsAsync(examId: id)).FirstOrDefault()
                ?? new ExamDto
                {
                    ExamID = id,
                    CourseID = registration.CourseID,
                    CourseName = registration.CourseName,
                    Type = registration.ExamType,
                    Duration = registration.ExamDurationMinutes,
                    Start_Date = registration.ExamWindowStart,
                    End_Date = registration.ExamWindowEnd
                };

            var rowsTask = reportRepo.GetExamQuestionsPaperAsync(id);
            var metaTask = examRepo.GetExamQuestionsAdminAsync(examId: id);
            await Task.WhenAll(rowsTask, metaTask);

            var questions = ExamPaperQuestionVm.FromRows(await rowsTask, await metaTask);

            if (questions.Count == 0)
            {
                TempData["Error"] = "This exam contains no questions and cannot be opened.";
                return RedirectToAction("Index", "Dashboard");
            }

            DateTime startTime = registration.StartTime.Value;
            DateTime deadline = ExamTimerCalculator.ComputeAutoSubmitDeadline(startTime, exam.Duration, exam.End_Date);

            // Compute remainingSeconds as the final step right before rendering to minimize render drift
            var serverNow = await db.GetServerTimeAsync();
            int remainingSeconds = ExamTimerCalculator.CalculateRemainingSeconds(serverNow, deadline);

            return View(new TakeExamViewModel
            {
                Exam = exam,
                StudentId = CurrentUserId,
                StartTime = startTime,
                Deadline = deadline,
                RemainingSeconds = remainingSeconds,
                Questions = questions
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Student.Exams.Take");
            return RedirectToAction("Index", "Dashboard");
        }
    }

    [HttpPost]
    public async Task<IActionResult> Submit(int examId, Dictionary<int, int>? answers)
    {
        try
        {
            var registration = (await examRepo.GetStudentExamsAsync(CurrentUserId, examId)).FirstOrDefault();
            if (registration is null)
            {
                TempData["Error"] = "You are not registered for this exam.";
                return RedirectToAction("Index", "Dashboard");
            }

            // EX-09 fix: Make double-submit idempotent
            if (registration.SubmitTime.HasValue)
            {
                TempData["Success"] = "Your exam answers were already submitted.";
                return RedirectToAction("Review", "Grades", new { id = examId });
            }

            if (!registration.StartTime.HasValue)
            {
                TempData["Error"] = "You must start the exam before submitting answers.";
                return RedirectToAction("Index", "Dashboard");
            }

            // EX-09 fix: Intersect submitted answers strictly against valid (QuestionID, ChoiceNo) pairs for this exam
            var validPaperRows = await reportRepo.GetExamQuestionsPaperAsync(examId);
            var validPairs = validPaperRows
                .Select(r => (r.QuestionID, r.ChoiceNo))
                .ToHashSet();

            var answerList = new List<AnswerInputDto>();
            foreach (var kv in answers ?? [])
            {
                if (kv.Key <= 0 || kv.Value <= 0)
                    continue;

                if (!validPairs.Contains((kv.Key, kv.Value)))
                {
                    TempData["Error"] = "One or more submitted answers did not match valid choices for this exam.";
                    return RedirectToAction(nameof(Take), new { id = examId });
                }

                answerList.Add(new AnswerInputDto(kv.Key, kv.Value));
            }

            bool ok = await ExecuteSafeAsync(
                () => examRepo.SubmitExamAnswersAsync(CurrentUserId, examId, answerList),
                "Your exam has been submitted successfully.");

            if (ok)
            {
                LogAudit("ExamSubmitted", $"ExamID={examId}, Answered={answerList.Count}");
                return RedirectToAction("Review", "Grades", new { id = examId });
            }

            // EX-06 fix: If submission failed while attempt is still open, return to Take so localStorage draft restores
            var serverNow = await db.GetServerTimeAsync();
            if (!registration.IsExpiredUnsubmitted(serverNow))
                return RedirectToAction(nameof(Take), new { id = examId });

            return RedirectToAction("Index", "Dashboard");
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Student.Exams.Submit");
            return RedirectToAction("Index", "Dashboard");
        }
    }
}
