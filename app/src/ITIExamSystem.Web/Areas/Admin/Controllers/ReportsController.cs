using System.Globalization;
using System.Text;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Controllers;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Admin.Controllers;

[Area(AppRoles.Admin)]
[Authorize(Policy = AppRoles.Admin)]
public sealed class ReportsController(
    AcademicRepository academicRepo,
    ExamRepository examRepo,
    ReportRepository reportRepo) : AppControllerBase
{
    private static readonly HashSet<string> AllowedReportSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "dept-students",
        "student-grades",
        "instructor-courses",
        "course-topics",
        "exam-questions",
        "student-answers"
    };

    [HttpGet]
    public async Task<IActionResult> Index(
        string report = "dept-students",
        int? trackId = null,
        int? studentId = null,
        int? instructorId = null,
        int? courseId = null,
        int? examId = null)
    {
        string safeReport = AllowedReportSlugs.Contains(report) ? report.ToLowerInvariant() : "dept-students";

        try
        {
            var tracksTask = academicRepo.GetTracksAsync();
            var studentsTask = academicRepo.GetStudentsAsync();
            var instructorsTask = academicRepo.GetInstructorsAsync();
            var coursesTask = academicRepo.GetCoursesAsync();
            var examsTask = examRepo.GetExamsAsync();

            await Task.WhenAll(tracksTask, studentsTask, instructorsTask, coursesTask, examsTask);

            var tracks = await tracksTask;
            var students = await studentsTask;
            var instructors = await instructorsTask;
            var courses = await coursesTask;
            var exams = await examsTask;

            IReadOnlyList<ReportStudentByDeptDto> deptStudents = [];
            IReadOnlyList<ReportStudentCourseGradeDto> studentGrades = [];
            IReadOnlyList<ReportInstructorCourseDto> instructorCourses = [];
            IReadOnlyList<ReportTopicByCourseDto> courseTopics = [];
            IReadOnlyList<ExamPaperQuestionVm> examPaper = [];
            IReadOnlyList<AnswerSheetRowDto> studentAnswers = [];

            switch (safeReport)
            {
                case "dept-students":
                    trackId ??= tracks.FirstOrDefault()?.TrackID;
                    if (trackId.HasValue)
                        deptStudents = await reportRepo.GetStudentsByDepartmentAsync(trackId.Value);
                    break;

                case "student-grades":
                    studentId ??= students.FirstOrDefault()?.StudentID;
                    if (studentId.HasValue)
                        studentGrades = await reportRepo.GetStudentAllCoursesGradeAsync(studentId.Value);
                    break;

                case "instructor-courses":
                    instructorId ??= instructors.FirstOrDefault()?.InstructorID;
                    if (instructorId.HasValue)
                        instructorCourses = await reportRepo.GetInstructorCoursesReportAsync(instructorId.Value);
                    break;

                case "course-topics":
                    courseId ??= courses.FirstOrDefault()?.CourseID;
                    if (courseId.HasValue)
                        courseTopics = await reportRepo.GetTopicsByCourseIdAsync(courseId.Value);
                    break;

                case "exam-questions":
                    examId ??= exams.FirstOrDefault()?.ExamID;
                    if (examId.HasValue)
                        examPaper = ExamPaperQuestionVm.FromRows(await reportRepo.GetExamQuestionsPaperAsync(examId.Value));
                    break;

                case "student-answers":
                    studentId ??= students.FirstOrDefault()?.StudentID;
                    examId ??= exams.FirstOrDefault()?.ExamID;
                    if (studentId.HasValue && examId.HasValue)
                        studentAnswers = await examRepo.GetAnswerSheetAsync(studentId.Value, examId.Value);
                    break;
            }

            return View(new ReportsHubViewModel
            {
                ActiveReport = safeReport,
                TrackId = trackId,
                StudentId = studentId,
                InstructorId = instructorId,
                CourseId = courseId,
                ExamId = examId,
                Tracks = tracks,
                Students = students,
                Instructors = instructors,
                Courses = courses,
                Exams = exams,
                DeptStudents = deptStudents,
                StudentGrades = studentGrades,
                InstructorCourses = instructorCourses,
                CourseTopics = courseTopics,
                ExamPaperQuestions = examPaper,
                StudentExamAnswers = studentAnswers
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Reports");
            return View(new ReportsHubViewModel { ActiveReport = safeReport });
        }
    }

    [HttpGet]
    public async Task<IActionResult> ExportCsv(
        string report,
        int? trackId = null,
        int? studentId = null,
        int? instructorId = null,
        int? courseId = null,
        int? examId = null)
    {
        if (string.IsNullOrWhiteSpace(report) || !AllowedReportSlugs.Contains(report))
        {
            TempData["Error"] = "Invalid report type selected.";
            return RedirectToAction(nameof(Index));
        }

        string safeSlug = report.ToLowerInvariant();

        try
        {
            var sb = new StringBuilder();
            switch (safeSlug)
            {
                case "dept-students" when trackId.HasValue:
                    sb.AppendLine("StudentID,Name,Email,Phone,University,Faculty,GPA,Branch,Track");
                    foreach (var r in await reportRepo.GetStudentsByDepartmentAsync(trackId.Value))
                    {
                        sb.AppendLine(string.Join(",",
                            r.StudentID.ToString(CultureInfo.InvariantCulture),
                            CsvFormatter.Cell(r.Name),
                            CsvFormatter.Cell(r.Email),
                            CsvFormatter.Cell(r.Phone),
                            CsvFormatter.Cell(r.University),
                            CsvFormatter.Cell(r.Faculty),
                            r.GPA.ToString("0.00", CultureInfo.InvariantCulture),
                            CsvFormatter.Cell(r.Branch),
                            CsvFormatter.Cell(r.TrackName)));
                    }
                    break;

                case "student-grades" when studentId.HasValue:
                    sb.AppendLine("StudentName,CourseName,Grade");
                    foreach (var r in await reportRepo.GetStudentAllCoursesGradeAsync(studentId.Value))
                    {
                        sb.AppendLine(string.Join(",",
                            CsvFormatter.Cell(r.StudentName),
                            CsvFormatter.Cell(r.Name),
                            CsvFormatter.Cell(r.Grade)));
                    }
                    break;

                case "instructor-courses" when instructorId.HasValue:
                    sb.AppendLine("CourseID,CourseName,NumberOfStudents");
                    foreach (var r in await reportRepo.GetInstructorCoursesReportAsync(instructorId.Value))
                    {
                        sb.AppendLine(string.Join(",",
                            r.CourseID.ToString(CultureInfo.InvariantCulture),
                            CsvFormatter.Cell(r.Name),
                            r.NumberOfStudents.ToString(CultureInfo.InvariantCulture)));
                    }
                    break;

                case "course-topics" when courseId.HasValue:
                    sb.AppendLine("TopicID,TopicName,CourseName");
                    foreach (var r in await reportRepo.GetTopicsByCourseIdAsync(courseId.Value))
                    {
                        sb.AppendLine(string.Join(",",
                            r.TopicID.ToString(CultureInfo.InvariantCulture),
                            CsvFormatter.Cell(r.Name),
                            CsvFormatter.Cell(r.CourseName)));
                    }
                    break;

                case "exam-questions" when examId.HasValue:
                    sb.AppendLine("QuestionID,QuestionText,ChoiceNo,ChoiceText");
                    foreach (var r in await reportRepo.GetExamQuestionsPaperAsync(examId.Value))
                    {
                        sb.AppendLine(string.Join(",",
                            r.QuestionID.ToString(CultureInfo.InvariantCulture),
                            CsvFormatter.Cell(r.QuestionText),
                            r.ChoiceNo.ToString(CultureInfo.InvariantCulture),
                            CsvFormatter.Cell(r.ChoiceText)));
                    }
                    break;

                case "student-answers" when studentId.HasValue && examId.HasValue:
                    sb.Append(CsvFormatter.AnswerSheet(await examRepo.GetAnswerSheetAsync(studentId.Value, examId.Value)));
                    break;

                default:
                    TempData["Error"] = "Select valid report parameters before exporting CSV.";
                    return RedirectToAction(nameof(Index), new { report = safeSlug });
            }

            LogAudit("ExportReportCsv", $"Report={safeSlug}");
            return CsvFile(sb.ToString(), $"ITI_Report_{safeSlug}_{DateTime.Now:yyyyMMdd_HHmm}.csv");
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Reports.ExportCsv");
            return RedirectToAction(nameof(Index), new { report = safeSlug, trackId, studentId, instructorId, courseId, examId });
        }
    }
}
