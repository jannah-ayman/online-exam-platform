using System.Globalization;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Instructor.Controllers;

public sealed class ExamsController(
    AcademicRepository academicRepo,
    ExamRepository examRepo,
    SqlConnectionFactory db) : InstructorAreaControllerBase(academicRepo)
{
    private async Task<ExamDto?> GetOwnedExamOrFailAsync(int examId)
    {
        var exam = (await examRepo.GetExamsAsync(examId: examId)).FirstOrDefault();
        if (exam is null)
        {
            TempData["Error"] = "Exam not found.";
            return null;
        }

        return await IsAssignedToCourseAsync(exam.CourseID) ? exam : null;
    }

    private async Task<bool> EnsureExamEditableAsync(ExamDto exam)
    {
        var serverNow = await db.GetServerTimeAsync();
        if (serverNow >= exam.Start_Date)
        {
            TempData["Error"] = "This exam is locked because its scheduled start time has already been reached.";
            return false;
        }

        var roster = await examRepo.GetStudentExamsAsync(examId: exam.ExamID);
        if (roster.Any(r => r.StartTime.HasValue || r.SubmitTime.HasValue))
        {
            TempData["Error"] = "This exam is locked because student attempts have already started.";
            return false;
        }

        return true;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? courseId = null, string? type = null, string? state = null, string? q = null)
    {
        try
        {
            var courses = await GetMyAssignedCoursesAsync();
            var assignedIds = courses.Select(c => c.CourseID).ToHashSet();
            var serverNowTask = db.GetServerTimeAsync();

            // Fetch questions and exams scoped ONLY to this instructor's assigned courses
            var questionTasks = courses.Select(c => examRepo.GetQuestionsAsync(courseId: c.CourseID)).ToArray();
            var scopedCourseIds = courseId.HasValue && assignedIds.Contains(courseId.Value)
                ? [courseId.Value]
                : courses.Select(c => c.CourseID).ToArray();
            var examTasks = scopedCourseIds.Select(cid => examRepo.GetExamsAsync(null, cid, type)).ToArray();

            await Task.WhenAll(questionTasks);
            await Task.WhenAll(examTasks);
            var serverNow = await serverNowTask;

            var scopedQuestions = questionTasks.SelectMany(t => t.Result).ToList();
            var balances = courses.Select(c =>
            {
                var ready = scopedQuestions.Where(item => item.CourseID == c.CourseID && item.IsReadyForExam).ToList();
                return new CourseQuestionBalanceVm(
                    c.CourseID,
                    c.Name,
                    ready.Count(x => x.Type == "MCQ"),
                    ready.Count(x => x.Type == "TF"));
            }).ToList();

            var filteredExams = examTasks
                .SelectMany(t => t.Result)
                .Where(e => e.MatchesFilter(state, q, serverNow))
                .OrderByDescending(e => e.Start_Date)
                .ToList();

            return View(new InstructorExamsViewModel
            {
                AssignedCourses = courses,
                CourseBalances = balances,
                SelectedCourseId = courseId,
                SelectedType = type,
                FilterState = state,
                SearchQuery = q,
                Exams = filteredExams,
                ServerNow = serverNow
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Instructor.Exams");
            return View(new InstructorExamsViewModel { ServerNow = DateTime.Now });
        }
    }

    [HttpPost]
    public async Task<IActionResult> GenerateRandom(
        int courseId,
        int mcqCount,
        int tfCount,
        DateTime startDate,
        DateTime endDate,
        int duration,
        string type)
    {
        if (!await IsAssignedToCourseAsync(courseId))
            return RedirectToAction(nameof(Index));

        if (mcqCount < 0 || tfCount < 0 || (mcqCount + tfCount) <= 0 || (mcqCount + tfCount) > 200)
        {
            TempData["Error"] = "Total question count must be between 1 and 200 without negative counts.";
            return RedirectToAction(nameof(Index), new { courseId });
        }

        if (!InputValidators.ValidateExamSchedule(startDate, endDate, duration, type, out string cleanType, out string err))
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Index), new { courseId });
        }

        // Manual exams get this check from SQL; the random generator procedure does not have it
        if (endDate <= await db.GetServerTimeAsync())
        {
            TempData["Error"] = "Cannot schedule a new exam in the past.";
            return RedirectToAction(nameof(Index), new { courseId });
        }

        int newId = 0;
        bool ok = await ExecuteSafeAsync(
            async () => newId = await examRepo.GenerateRandomExamAsync(courseId, mcqCount, tfCount, startDate, endDate, duration, cleanType),
            "Random exam generated successfully.");

        if (ok && newId > 0)
        {
            LogAudit("RandomExamGenerated", $"ExamID={newId}, CourseID={courseId}, MCQ={mcqCount}, TF={tfCount}");
            return RedirectToAction(nameof(Manage), new { id = newId });
        }

        return RedirectToAction(nameof(Index), new { courseId });
    }

    [HttpPost]
    public async Task<IActionResult> CreateManual(
        int courseId,
        DateTime startDate,
        DateTime endDate,
        int duration,
        string type)
    {
        if (!await IsAssignedToCourseAsync(courseId))
            return RedirectToAction(nameof(Index));

        if (!InputValidators.ValidateExamSchedule(startDate, endDate, duration, type, out string cleanType, out string err))
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Index), new { courseId });
        }

        int newId = 0;
        bool ok = await ExecuteSafeAsync(
            async () => newId = await examRepo.CreateManualExamAsync(startDate, endDate, duration, cleanType, courseId),
            "Manual exam shell created. Add questions below before registering cohorts.");

        return ok && newId > 0
            ? RedirectToAction(nameof(Manage), new { id = newId })
            : RedirectToAction(nameof(Index), new { courseId });
    }

    [HttpGet]
    public async Task<IActionResult> Manage(int id, string? rosterFilter = null, string? rosterSearch = null, int pageNo = 1)
    {
        try
        {
            var exam = await GetOwnedExamOrFailAsync(id);
            if (exam is null)
                return RedirectToAction(nameof(Index));

            var examQuestions = await examRepo.GetExamQuestionsAdminAsync(examId: id);
            var existingQIds = examQuestions.Select(q => q.QuestionID).ToHashSet();
            var allCourseQuestions = await examRepo.GetQuestionsAsync(courseId: exam.CourseID);
            var availableQuestions = allCourseQuestions
                .Where(q => q.IsReadyForExam && !existingQIds.Contains(q.QuestionID))
                .ToList();

            var assignments = await GetMyAssignmentsAsync();
            var eligibleCohorts = assignments.Where(a => a.CourseID == exam.CourseID).ToList();
            var fullRoster = await examRepo.GetStudentExamsAsync(examId: id);
            var serverNow = await db.GetServerTimeAsync();

            bool hasStartedOrSubmitted = fullRoster.Any(r => r.StartTime.HasValue || r.SubmitTime.HasValue);
            bool hasPendingUnsubmitted = fullRoster.Any(r => !r.SubmitTime.HasValue);

            // Locking above considers every cohort; grades below are limited to the instructor's own cohorts
            var myStudentIds = await GetMyStudentIdsAsync(exam.CourseID);
            var myRoster = fullRoster.Where(r => myStudentIds.Contains(r.StudentID)).ToList();

            IReadOnlyList<StudentAnswerDetailDto>? answerDetails = serverNow > exam.End_Date
                ? (await examRepo.GetStudentAnswerDetailsAsync(examId: id)).Where(a => myStudentIds.Contains(a.StudentID)).ToList()
                : null;
            var analytics = ExamAnalyticsCalculator.Calculate(myRoster, answerDetails, examQuestions);

            string term = (rosterSearch ?? "").Trim();
            var filteredRoster = myRoster.Where(r =>
            {
                bool filterOk = rosterFilter switch
                {
                    "submitted" => r.SubmitTime.HasValue,
                    "inprogress" => r.StartTime.HasValue && !r.SubmitTime.HasValue,
                    "notstarted" => !r.StartTime.HasValue && !r.SubmitTime.HasValue,
                    "passed" => r.Grade.HasValue && r.IsPassed,
                    "failed" => r.Grade.HasValue && !r.IsPassed,
                    _ => true
                };
                return filterOk && r.MatchesSearch(term);
            }).ToList();
            var (rosterRows, rosterPage) = Paging.Slice(filteredRoster, pageNo, "roster");

            return View(new ExamManageViewModel
            {
                Exam = exam,
                ExamQuestions = examQuestions,
                AvailableCourseQuestions = availableQuestions,
                EligibleCohorts = eligibleCohorts,
                Roster = rosterRows,
                RosterPage = rosterPage,
                Analytics = analytics,
                RosterFilter = rosterFilter,
                RosterSearch = rosterSearch,
                ServerNow = serverNow,
                HasStartedOrSubmittedAttempts = hasStartedOrSubmitted,
                HasPendingUnsubmittedAttempts = hasPendingUnsubmitted
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Instructor.Exams.Manage");
            return RedirectToAction(nameof(Index));
        }
    }

    private async Task<StudentExamDto?> GetMyStudentExamAsync(ExamDto exam, int studentId) =>
        (await GetMyStudentIdsAsync(exam.CourseID)).Contains(studentId)
            ? (await examRepo.GetStudentExamsAsync(studentId, exam.ExamID)).FirstOrDefault()
            : null;

    [HttpGet]
    public async Task<IActionResult> ExportRosterCsv(int examId)
    {
        var exam = await GetOwnedExamOrFailAsync(examId);
        if (exam is null)
            return RedirectToAction(nameof(Index));

        try
        {
            var myStudentIds = await GetMyStudentIdsAsync(exam.CourseID);
            var roster = (await examRepo.GetStudentExamsAsync(examId: examId))
                .Where(r => myStudentIds.Contains(r.StudentID))
                .ToList();
            LogAudit("ExportInstructorRosterCsv", $"ExamID={examId}, Rows={roster.Count}");
            return CsvFile(CsvFormatter.ExamRoster(roster), $"Exam_{examId}_Roster_{DateTime.Now:yyyyMMdd}.csv");
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Instructor.Exams.ExportRosterCsv");
            return RedirectToAction(nameof(Manage), new { id = examId });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int examId, int courseId, DateTime startDate, DateTime endDate, int duration, string type)
    {
        var exam = await GetOwnedExamOrFailAsync(examId);
        if (exam is null || !await IsAssignedToCourseAsync(courseId))
            return RedirectToAction(nameof(Index));

        if (!await EnsureExamEditableAsync(exam))
            return RedirectToAction(nameof(Manage), new { id = examId });

        if (!InputValidators.ValidateExamSchedule(startDate, endDate, duration, type, out string cleanType, out string err))
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        await ExecuteSafeAsync(
            () => examRepo.UpdateExamAsync(examId, startDate, endDate, duration, cleanType, courseId),
            "Exam settings updated.");
        return RedirectToAction(nameof(Manage), new { id = examId });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int examId)
    {
        var exam = await GetOwnedExamOrFailAsync(examId);
        if (exam is null)
            return RedirectToAction(nameof(Index));

        if (!await EnsureExamEditableAsync(exam))
            return RedirectToAction(nameof(Manage), new { id = examId });

        bool ok = await ExecuteSafeAsync(() => examRepo.DeleteExamAsync(examId), "Exam deleted successfully.");
        if (ok) LogAudit("ExamDeleted", $"ExamID={examId}");
        return ok ? RedirectToAction(nameof(Index)) : RedirectToAction(nameof(Manage), new { id = examId });
    }

    [HttpPost]
    public async Task<IActionResult> AddQuestion(int examId, int questionId)
    {
        var exam = await GetOwnedExamOrFailAsync(examId);
        if (exam is null)
            return RedirectToAction(nameof(Index));

        if (!await EnsureExamEditableAsync(exam))
            return RedirectToAction(nameof(Manage), new { id = examId });

        var question = (await examRepo.GetQuestionsAsync(questionId: questionId)).FirstOrDefault();
        if (question is null || question.CourseID != exam.CourseID || !question.IsReadyForExam)
        {
            TempData["Error"] = "Question must belong to this course and have all its choices.";
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        await ExecuteSafeAsync(() => examRepo.AddQuestionToExamAsync(examId, questionId), "Question added to exam.");
        return RedirectToAction(nameof(Manage), new { id = examId });
    }

    [HttpPost]
    public async Task<IActionResult> ReplaceQuestion(int examId, int oldQuestionId, int newQuestionId)
    {
        var exam = await GetOwnedExamOrFailAsync(examId);
        if (exam is null)
            return RedirectToAction(nameof(Index));

        if (!await EnsureExamEditableAsync(exam))
            return RedirectToAction(nameof(Manage), new { id = examId });

        var replacement = (await examRepo.GetQuestionsAsync(questionId: newQuestionId)).FirstOrDefault();
        if (replacement is null || replacement.CourseID != exam.CourseID || !replacement.IsReadyForExam)
        {
            TempData["Error"] = "Replacement question must belong to this course and have all its choices.";
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        await ExecuteSafeAsync(() => examRepo.ReplaceQuestionInExamAsync(examId, oldQuestionId, newQuestionId), "Exam question replaced.");
        return RedirectToAction(nameof(Manage), new { id = examId });
    }

    [HttpPost]
    public async Task<IActionResult> RemoveQuestion(int examId, int questionId)
    {
        var exam = await GetOwnedExamOrFailAsync(examId);
        if (exam is null)
            return RedirectToAction(nameof(Index));

        if (!await EnsureExamEditableAsync(exam))
            return RedirectToAction(nameof(Manage), new { id = examId });

        await ExecuteSafeAsync(() => examRepo.RemoveQuestionFromExamAsync(examId, questionId), "Question removed from exam.");
        return RedirectToAction(nameof(Manage), new { id = examId });
    }

    [HttpPost]
    public async Task<IActionResult> RegisterCohort(int examId, int branchId, int trackId)
    {
        var exam = await GetOwnedExamOrFailAsync(examId);
        if (exam is null)
            return RedirectToAction(nameof(Index));

        // SEC-02 fix: Verify instructor is assigned to the exact (CourseID, BranchID, TrackID) cohort
        if (!await IsAssignedToCohortAsync(exam.CourseID, branchId, trackId))
            return RedirectToAction(nameof(Manage), new { id = examId });

        // Late registration would only leave students marked absent with grade 0
        if (await db.GetServerTimeAsync() >= exam.End_Date)
        {
            TempData["Error"] = "Cohort enrollment is closed because this examination window has ended.";
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        // EX-14 fix: Prevent cohort registration on an empty 0-question manual exam shell
        var examQuestions = await examRepo.GetExamQuestionsAdminAsync(examId: examId);
        if (examQuestions.Count == 0)
        {
            TempData["Error"] = "Add at least one question to the exam before registering a student cohort.";
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        int count = 0;
        bool ok = await ExecuteSafeAsync(async () =>
            count = await examRepo.RegisterBranchTrackForExamAsync(examId, branchId, trackId));
        if (ok)
        {
            LogAudit("CohortRegistered", $"ExamID={examId}, BranchID={branchId}, TrackID={trackId}, Registered={count}");
            TempData["Success"] = $"Registered {count} eligible student(s) for Exam #{examId}.";
        }

        return RedirectToAction(nameof(Manage), new { id = examId });
    }

    [HttpPost]
    public async Task<IActionResult> CloseExpired(int examId, int graceMinutes = 5)
    {
        if (await GetOwnedExamOrFailAsync(examId) is null)
            return RedirectToAction(nameof(Index));

        int clampedGrace = InputValidators.ClampGraceMinutes(graceMinutes);
        int closed = 0;
        bool ok = await ExecuteSafeAsync(async () =>
            closed = await examRepo.CloseUnsubmittedExamsAsync(examId, clampedGrace));
        if (ok)
        {
            LogAudit("InstructorCloseExpired", $"ExamID={examId}, Grace={clampedGrace}, Closed={closed}");
            TempData["Success"] = $"Closed {closed} expired unsubmitted attempt(s).";
        }

        return RedirectToAction(nameof(Manage), new { id = examId });
    }

    [HttpPost]
    public async Task<IActionResult> RecalculateGrade(int examId, int studentId)
    {
        var exam = await GetOwnedExamOrFailAsync(examId);
        if (exam is null)
            return RedirectToAction(nameof(Index));

        var studentExam = await GetMyStudentExamAsync(exam, studentId);
        if (studentExam is null)
        {
            TempData["Error"] = "Student is not registered for this exam in your cohorts.";
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        if (!studentExam.SubmitTime.HasValue)
        {
            TempData["Error"] = "Cannot recalculate grade for a student who has not submitted yet.";
            return RedirectToAction(nameof(Manage), new { id = examId });
        }

        decimal grade = 0;
        bool ok = await ExecuteSafeAsync(async () =>
            grade = await examRepo.RecalculateCorrectionAsync(studentId, examId));
        if (ok)
        {
            LogAudit("GradeRecalculated", $"ExamID={examId}, StudentID={studentId}, Grade={grade:0.00}");
            TempData["Success"] = $"Recalculated grade: {grade.ToString("0.00", CultureInfo.InvariantCulture)}%.";
        }

        return RedirectToAction(nameof(Manage), new { id = examId });
    }

    [HttpGet]
    public async Task<IActionResult> StudentPaper(int examId, int studentId)
    {
        try
        {
            var exam = await GetOwnedExamOrFailAsync(examId);
            if (exam is null)
                return RedirectToAction(nameof(Index));

            var studentExam = await GetMyStudentExamAsync(exam, studentId);
            if (studentExam is null)
            {
                TempData["Error"] = "Student exam attempt not found.";
                return RedirectToAction(nameof(Manage), new { id = examId });
            }

            if (!studentExam.SubmitTime.HasValue)
            {
                TempData["Error"] = "Student answers become available after the student submits the exam.";
                return RedirectToAction(nameof(Manage), new { id = examId });
            }

            return View(new StudentPaperReviewViewModel
            {
                Exam = exam,
                StudentExam = studentExam,
                AnswerSheet = await examRepo.GetAnswerSheetAsync(studentId, examId),
                ServerNow = await db.GetServerTimeAsync()
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Instructor.Exams.StudentPaper");
            return RedirectToAction(nameof(Manage), new { id = examId });
        }
    }
}
