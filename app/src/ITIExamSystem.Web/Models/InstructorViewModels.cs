using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;

namespace ITIExamSystem.Web.Models;

public sealed class InstructorDashboardViewModel
{
    public string InstructorName { get; init; } = "";
    public IReadOnlyList<ReportInstructorCourseDto> CourseStats { get; init; } = [];
    public IReadOnlyList<InstructorCourseDto> Assignments { get; init; } = [];
    public IReadOnlyList<ExamDto> Exams { get; init; } = [];
}

public sealed class InstructorTopicsViewModel
{
    public IReadOnlyList<CourseDto> AssignedCourses { get; init; } = [];
    public int? SelectedCourseId { get; init; }
    public IReadOnlyList<TopicDto> Topics { get; init; } = [];
}

public sealed class QuestionBankViewModel
{
    public IReadOnlyList<CourseDto> AssignedCourses { get; init; } = [];
    public int? SelectedCourseId { get; init; }
    public string? SelectedType { get; init; }
    public string? SearchQuery { get; init; }
    public IReadOnlyList<QuestionDto> Questions { get; init; } = [];
    public PageInfo Page { get; init; } = new();
    public IReadOnlyDictionary<int, IReadOnlyList<ChoiceDto>> ChoicesByQuestion { get; init; } =
        new Dictionary<int, IReadOnlyList<ChoiceDto>>();
    public QuestionDto? CloneSource { get; init; }
    public IReadOnlyList<ChoiceDto> CloneChoices { get; init; } = [];
}

public sealed class QuestionEditViewModel
{
    public QuestionDto Question { get; init; } = new();
    public IReadOnlyList<ChoiceDto> Choices { get; init; } = [];
    public IReadOnlyList<CourseDto> AssignedCourses { get; init; } = [];
}

public sealed record CourseQuestionBalanceVm(int CourseID, string CourseName, int ReadyMcqCount, int ReadyTfCount);

public sealed class InstructorExamsViewModel
{
    public IReadOnlyList<CourseDto> AssignedCourses { get; init; } = [];
    public IReadOnlyList<CourseQuestionBalanceVm> CourseBalances { get; init; } = [];
    public int? SelectedCourseId { get; init; }
    public string? SelectedType { get; init; }
    public string? FilterState { get; init; }
    public string? SearchQuery { get; init; }
    public IReadOnlyList<ExamDto> Exams { get; init; } = [];
    public DateTime ServerNow { get; init; }
}

public sealed class ExamManageViewModel
{
    public ExamDto Exam { get; init; } = new();
    public IReadOnlyList<ExamQuestionDto> ExamQuestions { get; init; } = [];
    public IReadOnlyList<QuestionDto> AvailableCourseQuestions { get; init; } = [];
    public IReadOnlyList<InstructorCourseDto> EligibleCohorts { get; init; } = [];
    public IReadOnlyList<StudentExamDto> Roster { get; init; } = [];
    public PageInfo RosterPage { get; init; } = new();
    public ExamAnalyticsSummary Analytics { get; init; } = new();
    public string? RosterFilter { get; init; }
    public string? RosterSearch { get; init; }
    public DateTime ServerNow { get; init; }
    public bool HasStartedOrSubmittedAttempts { get; init; }
    public bool HasPendingUnsubmittedAttempts { get; init; }

    // Computed from unfiltered roster attempts + exam start timestamp so filtering the roster table never unlocks controls
    public bool IsLocked => ServerNow >= Exam.Start_Date || HasStartedOrSubmittedAttempts;
}

public sealed class StudentPaperReviewViewModel
{
    public ExamDto Exam { get; init; } = new();
    public StudentExamDto StudentExam { get; init; } = new();
    public IReadOnlyList<AnswerSheetRowDto> AnswerSheet { get; init; } = [];
    public DateTime ServerNow { get; init; }
}
