using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;

namespace ITIExamSystem.Web.Models;

public sealed class AdminDashboardViewModel
{
    public int BranchesCount { get; init; }
    public int TracksCount { get; init; }
    public int CoursesCount { get; init; }
    public int InstructorsCount { get; init; }
    public int ActiveStudentsCount { get; init; }
    public int GraduatedStudentsCount { get; init; }
    public int SuspendedStudentsCount { get; init; }
    public int ExamsCount { get; init; }

    /// <summary>Active students per track, biggest first.</summary>
    public IReadOnlyList<(string Track, int Students)> StudentsByTrack { get; init; } = [];
}

public sealed class BranchesPageViewModel
{
    public bool ShowLinks { get; init; }
    public IReadOnlyList<BranchDto> Branches { get; init; } = [];
    public IReadOnlyList<TrackDto> Tracks { get; init; } = [];
    public IReadOnlyList<BranchTrackDto> BranchTracks { get; init; } = [];
    public int? FilterBranchId { get; init; }
    public int? FilterTrackId { get; init; }
    public string? SearchQuery { get; init; }
}

public sealed class TracksPageViewModel
{
    public bool ShowCurriculum { get; init; }
    public IReadOnlyList<TrackDto> Tracks { get; init; } = [];
    public IReadOnlyList<CourseDto> Courses { get; init; } = [];
    public IReadOnlyList<CourseTrackDto> CourseTracks { get; init; } = [];
    public int? FilterTrackId { get; init; }
    public int? FilterCourseId { get; init; }
    public string? SearchQuery { get; init; }
}

public sealed class CoursesPageViewModel
{
    public bool ShowTopics { get; init; }
    public IReadOnlyList<CourseDto> Courses { get; init; } = [];
    public IReadOnlyList<TopicDto> Topics { get; init; } = [];
    public int? SelectedCourseId { get; init; }
    public string? SearchQuery { get; init; }
    public int? MinHours { get; init; }
}

public sealed class InstructorsPageViewModel
{
    public bool ShowAssignments { get; init; }
    public IReadOnlyList<InstructorDto> Instructors { get; init; } = [];
    public IReadOnlyList<BranchDto> Branches { get; init; } = [];
    public IReadOnlyList<TrackDto> Tracks { get; init; } = [];
    public IReadOnlyList<BranchTrackDto> BranchTracks { get; init; } = [];
    public IReadOnlyList<CourseTrackDto> CourseTracks { get; init; } = [];
    public IReadOnlyList<CourseDto> Courses { get; init; } = [];
    public IReadOnlyList<InstructorCourseDto> Assignments { get; init; } = [];
    public PageInfo Page { get; init; } = new();
    public int? FilterBranchId { get; init; }
    public int? FilterTrackId { get; init; }
    public string? FilterGender { get; init; }
    public string? SearchQuery { get; init; }
    public int? FilterAssignmentInstructorId { get; init; }
}

public sealed class StudentsPageViewModel
{
    public IReadOnlyList<StudentDto> Students { get; init; } = [];
    public IReadOnlyList<BranchDto> Branches { get; init; } = [];
    public IReadOnlyList<TrackDto> Tracks { get; init; } = [];
    public IReadOnlyList<BranchTrackDto> BranchTracks { get; init; } = [];
    public int? FilterBranchId { get; init; }
    public int? FilterTrackId { get; init; }
    public string? FilterStatus { get; init; }
    public string? SearchQuery { get; init; }
    public decimal? MinGpa { get; init; }
    public decimal? MaxGpa { get; init; }
    public string SortBy { get; init; } = "id";
    public PageInfo Page { get; init; } = new();
}

public sealed class AdminExamsViewModel
{
    public IReadOnlyList<ExamDto> Exams { get; init; } = [];
    public IReadOnlyList<CourseDto> Courses { get; init; } = [];
    public int? FilterCourseId { get; init; }
    public string? FilterType { get; init; }
    public string? FilterState { get; init; }
    public string? SearchQuery { get; init; }
    public ExamDto? InspectedExam { get; init; }
    public ExamAnalyticsSummary? InspectedAnalytics { get; init; }
    public IReadOnlyList<StudentExamDto> InspectedRoster { get; init; } = [];
    public PageInfo RosterPage { get; init; } = new();
    public string? RosterSearch { get; init; }
    public bool HasPendingAttempts { get; init; }
    public DateTime ServerNow { get; init; }
}

public sealed class ReportsHubViewModel
{
    public string ActiveReport { get; init; } = "dept-students";
    public int? TrackId { get; init; }
    public int? StudentId { get; init; }
    public int? InstructorId { get; init; }
    public int? CourseId { get; init; }
    public int? ExamId { get; init; }

    public IReadOnlyList<TrackDto> Tracks { get; init; } = [];
    public IReadOnlyList<StudentDto> Students { get; init; } = [];
    public IReadOnlyList<InstructorDto> Instructors { get; init; } = [];
    public IReadOnlyList<CourseDto> Courses { get; init; } = [];
    public IReadOnlyList<ExamDto> Exams { get; init; } = [];

    public IReadOnlyList<ReportStudentByDeptDto> DeptStudents { get; init; } = [];
    public IReadOnlyList<ReportStudentCourseGradeDto> StudentGrades { get; init; } = [];
    public IReadOnlyList<ReportInstructorCourseDto> InstructorCourses { get; init; } = [];
    public IReadOnlyList<ReportTopicByCourseDto> CourseTopics { get; init; } = [];
    public IReadOnlyList<ExamPaperQuestionVm> ExamPaperQuestions { get; init; } = [];
    public IReadOnlyList<AnswerSheetRowDto> StudentExamAnswers { get; init; } = [];
}
