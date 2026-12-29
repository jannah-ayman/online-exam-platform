using System.Globalization;

namespace ITIExamSystem.Core.Entities;

public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Instructor = "Instructor";
    public const string Student = "Student";
}

public static class AcademicRules
{
    // Matches [dbo].[SP_ExamRegisterBranchTrack] where Grade < 60 is eligible for Corrective exam
    public const decimal PassingGrade = 60.00m;
}

public sealed record AuthenticatedUser(
    int UserId,
    string FullName,
    string Email,
    string Role,
    int? BranchId = null,
    int? TrackId = null,
    string? Status = null);

// 1. BRANCH
public sealed class BranchDto
{
    public int BranchID { get; set; }
    public string Name { get; set; } = "";
    public string Location { get; set; } = "";
    public int TracksCount { get; set; }
}

// 2. TRACK
public sealed class TrackDto
{
    public int TrackID { get; set; }
    public string TrackName { get; set; } = "";
    public string? TrackDescription { get; set; }
    public int BranchesCount { get; set; }
    public int CoursesCount { get; set; }
}

// 3. BRANCH_TRACK
public sealed class BranchTrackDto
{
    public int BranchID { get; set; }
    public string BranchName { get; set; } = "";
    public string BranchLocation { get; set; } = "";
    public int TrackID { get; set; }
    public string TrackName { get; set; } = "";
}

// 4. COURSE
public sealed class CourseDto
{
    public int CourseID { get; set; }
    public string Name { get; set; } = "";
    public int Points { get; set; }
    public int Hours { get; set; }
    public int TopicsCount { get; set; }
    public int QuestionsCount { get; set; }
    public int ExamsCount { get; set; }
}

// 5. TOPIC
public sealed class TopicDto
{
    public int TopicID { get; set; }
    public string TopicName { get; set; } = "";
    public int CourseID { get; set; }
    public string CourseName { get; set; } = "";
}

// 6. COURSE_TRACK
public sealed class CourseTrackDto
{
    public int CourseID { get; set; }
    public string CourseName { get; set; } = "";
    public int CoursePoints { get; set; }
    public int CourseHours { get; set; }
    public int TrackID { get; set; }
    public string TrackName { get; set; } = "";
}

// 7. INSTRUCTOR
public sealed class InstructorDto
{
    public int InstructorID { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Gender { get; set; }
    public int BranchID { get; set; }
    public string BranchName { get; set; } = "";
    public int TrackID { get; set; }
    public string TrackName { get; set; } = "";
}

// 8. INSTRUCTOR_COURSE
public sealed class InstructorCourseDto
{
    public int BranchID { get; set; }
    public string BranchName { get; set; } = "";
    public int TrackID { get; set; }
    public string TrackName { get; set; } = "";
    public int CourseID { get; set; }
    public string CourseName { get; set; } = "";
    public int InstructorID { get; set; }
    public string InstructorName { get; set; } = "";
    public string InstructorEmail { get; set; } = "";
}

// 9. STUDENT
public sealed class StudentDto
{
    public int StudentID { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string University { get; set; } = "";
    public string Faculty { get; set; } = "";
    public string? Address { get; set; }
    public decimal GPA { get; set; }
    public string? Gender { get; set; }
    public string Status { get; set; } = "Active";
    public int BranchID { get; set; }
    public string BranchName { get; set; } = "";
    public int TrackID { get; set; }
    public string TrackName { get; set; } = "";
}

// 10. QUESTION
public sealed class QuestionDto
{
    public int QuestionID { get; set; }
    public string QuestionText { get; set; } = "";
    public string Type { get; set; } = "MCQ";
    public int Points { get; set; }
    public int CourseID { get; set; }
    public string CourseName { get; set; } = "";
    public int ChoicesCount { get; set; }
    public int CorrectChoicesCount { get; set; }
    public bool IsReadyForExam { get; set; }
}

// 11. CHOICE
public sealed class ChoiceDto
{
    public int QuestionID { get; set; }
    public string QuestionText { get; set; } = "";
    public string QuestionType { get; set; } = "";
    public int ChoiceNo { get; set; }
    public string ChoiceText { get; set; } = "";
    public bool IsCorrect { get; set; }
}

public sealed record ChoiceInputDto(int ChoiceNo, string Text, bool IsCorrect);
public sealed record AnswerInputDto(int QuestionID, int ChoiceNo);

// 12. EXAM
public enum ExamState { Upcoming, Active, Completed }

public sealed class ExamDto
{
    public int ExamID { get; set; }
    public int CourseID { get; set; }
    public string CourseName { get; set; } = "";
    public string Type { get; set; } = "Normal";
    public DateTime Start_Date { get; set; }
    public DateTime End_Date { get; set; }
    public int Duration { get; set; }
    public int QuestionsCount { get; set; }
    public int TotalExamPoints { get; set; }
    public int RegisteredStudents { get; set; }
    public int SubmittedStudents { get; set; }

    public ExamState GetState(DateTime serverNow) =>
        serverNow < Start_Date ? ExamState.Upcoming
        : serverNow <= End_Date ? ExamState.Active
        : ExamState.Completed;

    public bool MatchesFilter(string? state, string? search, DateTime serverNow)
    {
        var current = GetState(serverNow);
        bool stateOk = state switch
        {
            "upcoming" => current == ExamState.Upcoming,
            "active" => current == ExamState.Active,
            "completed" => current == ExamState.Completed,
            _ => true
        };
        string term = (search ?? "").Trim();
        return stateOk &&
            (term.Length == 0 ||
                (CourseName ?? "").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                ExamID.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.OrdinalIgnoreCase));
    }
}

// 13. EXAM_QUESTION
public sealed class ExamQuestionDto
{
    public int ExamID { get; set; }
    public int CourseID { get; set; }
    public string CourseName { get; set; } = "";
    public string ExamType { get; set; } = "";
    public int QuestionID { get; set; }
    public string QuestionText { get; set; } = "";
    public string QuestionType { get; set; } = "";
    public int QuestionPoints { get; set; }
}

// 14. STUDENT_EXAM
public enum AttemptState { Submitted, Expired, Upcoming, Open }

public sealed class StudentExamDto
{
    public int StudentID { get; set; }
    public string StudentName { get; set; } = "";
    public string StudentStatus { get; set; } = "";
    public int ExamID { get; set; }
    public int CourseID { get; set; }
    public string CourseName { get; set; } = "";
    public string ExamType { get; set; } = "";
    public DateTime ExamWindowStart { get; set; }
    public DateTime ExamWindowEnd { get; set; }
    public int ExamDurationMinutes { get; set; }
    public DateTime? StartTime { get; set; }
    public DateTime? SubmitTime { get; set; }
    public decimal? Grade { get; set; }

    public bool IsPassed => Grade.HasValue && Grade.Value >= AcademicRules.PassingGrade;

    public bool IsGradeReleased(DateTime serverNow) =>
        SubmitTime.HasValue && serverNow > ExamWindowEnd;

    public bool IsExpiredUnsubmitted(DateTime serverNow) =>
        Helpers.ExamTimerCalculator.IsAttemptExpired(serverNow, StartTime, SubmitTime, ExamDurationMinutes, ExamWindowEnd);

    public AttemptState GetState(DateTime serverNow) =>
        SubmitTime.HasValue ? AttemptState.Submitted
        : IsExpiredUnsubmitted(serverNow) ? AttemptState.Expired
        : serverNow < ExamWindowStart ? AttemptState.Upcoming
        : AttemptState.Open;

    /// <summary>Roster search by student name or number.</summary>
    public bool MatchesSearch(string term) =>
        term.Length == 0 ||
        (StudentName ?? "").Contains(term, StringComparison.OrdinalIgnoreCase) ||
        StudentID.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.OrdinalIgnoreCase);

    /// <summary>What the student has to act on first: open exams (closing soonest), then upcoming (starting soonest), then past ones (latest first).</summary>
    public static List<StudentExamDto> InStudentOrder(IEnumerable<StudentExamDto> exams, DateTime serverNow) =>
        exams
            .Select(e => (Exam: e, State: e.GetState(serverNow)))
            .OrderBy(x => x.State switch { AttemptState.Open => 0, AttemptState.Upcoming => 1, _ => 2 })
            .ThenBy(x => x.State switch
            {
                AttemptState.Open => x.Exam.ExamWindowEnd.Ticks,
                AttemptState.Upcoming => x.Exam.ExamWindowStart.Ticks,
                _ => -x.Exam.ExamWindowEnd.Ticks
            })
            .Select(x => x.Exam)
            .ToList();
}

// 15. STUDENT_ANSWERS
public sealed class StudentAnswerDetailDto
{
    public int StudentID { get; set; }
    public string StudentName { get; set; } = "";
    public int ExamID { get; set; }
    public int QuestionID { get; set; }
    public string QuestionText { get; set; } = "";
    public string QuestionType { get; set; } = "";
    public int QuestionPoints { get; set; }
    public int ChoiceNo { get; set; }
    public string SelectedChoiceText { get; set; } = "";
    public bool? IsCorrect { get; set; }
    public int? EarnedPoints { get; set; }
}

// One row per exam question. CorrectChoice*, IsCorrect and EarnedPoints stay null until the exam window closes.
public sealed class AnswerSheetRowDto
{
    public int QuestionID { get; set; }
    public string QuestionText { get; set; } = "";
    public int QuestionPoints { get; set; }
    public int? ChoiceNo { get; set; }
    public string? SelectedChoiceText { get; set; }
    public int? CorrectChoiceNo { get; set; }
    public string? CorrectChoiceText { get; set; }
    public bool? IsCorrect { get; set; }
    public int? EarnedPoints { get; set; }

    public string Result =>
        !ChoiceNo.HasValue ? "Not answered"
        : !IsCorrect.HasValue ? "After the exam closes"
        : IsCorrect.Value ? "Correct" : "Incorrect";
}

// [Report] DTOs
public sealed class ReportStudentByDeptDto
{
    public int StudentID { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string University { get; set; } = "";
    public string Faculty { get; set; } = "";
    public decimal GPA { get; set; }
    public string? Address { get; set; }
    public string Branch { get; set; } = "";
    public string TrackName { get; set; } = "";
}

public sealed class ReportStudentCourseGradeDto
{
    public string Grade { get; set; } = "Not Graded";
    public string Name { get; set; } = "";
    public string StudentName { get; set; } = "";
}

public sealed class ReportInstructorCourseDto
{
    public int CourseID { get; set; }
    public string Name { get; set; } = "";
    public int NumberOfStudents { get; set; }
}

public sealed class ReportTopicByCourseDto
{
    public int TopicID { get; set; }
    public string Name { get; set; } = "";
    public string CourseName { get; set; } = "";
}

public sealed class ReportExamQuestionRowDto
{
    public int QuestionID { get; set; }
    public string QuestionText { get; set; } = "";
    public int ChoiceNo { get; set; }
    public string ChoiceText { get; set; } = "";
}

