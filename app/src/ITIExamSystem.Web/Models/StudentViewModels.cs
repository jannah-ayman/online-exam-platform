using ITIExamSystem.Core.Entities;

namespace ITIExamSystem.Web.Models;

public sealed class ExamPaperChoiceVm
{
    public int ChoiceNo { get; init; }
    public string ChoiceText { get; init; } = "";
}

public sealed class ExamPaperQuestionVm
{
    public int QuestionID { get; init; }
    public string QuestionText { get; init; } = "";
    public string QuestionType { get; init; } = "MCQ";
    public int Points { get; init; } = 1;
    public IReadOnlyList<ExamPaperChoiceVm> Choices { get; init; } = [];

    public static List<ExamPaperQuestionVm> FromRows(
        IEnumerable<ReportExamQuestionRowDto> rows,
        IEnumerable<ExamQuestionDto>? details = null)
    {
        var detailsById = (details ?? []).ToDictionary(d => d.QuestionID);
        return rows
            .GroupBy(r => new { r.QuestionID, r.QuestionText })
            .OrderBy(g => g.Key.QuestionID)
            .Select(g =>
            {
                var detail = detailsById.GetValueOrDefault(g.Key.QuestionID);
                return new ExamPaperQuestionVm
                {
                    QuestionID = g.Key.QuestionID,
                    QuestionText = g.Key.QuestionText ?? "",
                    QuestionType = detail?.QuestionType ?? "MCQ",
                    Points = detail?.QuestionPoints ?? 1,
                    Choices = g.OrderBy(c => c.ChoiceNo)
                        .Select(c => new ExamPaperChoiceVm { ChoiceNo = c.ChoiceNo, ChoiceText = c.ChoiceText ?? "" })
                        .ToList()
                };
            })
            .ToList();
    }
}

public sealed class StudentDashboardViewModel
{
    public StudentDto Profile { get; init; } = new();
    public IReadOnlyList<StudentExamDto> Exams { get; init; } = [];
    public int TotalRegisteredCount { get; init; }
    public int OpenExamsCount { get; init; }
    public int CompletedExamsCount { get; init; }
    public DateTime ServerNow { get; init; }
    public string FilterState { get; init; } = "all";
    public string? SearchQuery { get; init; }
}

public sealed class TakeExamViewModel
{
    public ExamDto Exam { get; init; } = new();
    public int StudentId { get; init; }
    public DateTime StartTime { get; init; }
    public DateTime Deadline { get; init; }
    public int RemainingSeconds { get; init; }
    public IReadOnlyList<ExamPaperQuestionVm> Questions { get; init; } = [];
}

public sealed class StudentTranscriptViewModel
{
    public StudentDto Profile { get; init; } = new();
    public IReadOnlyList<StudentExamDto> ExamHistory { get; init; } = [];
    public DateTime ServerNow { get; init; }
    public string FilterStanding { get; init; } = "all";
    public string? FilterType { get; init; }
    public bool HasUnreleasedActiveExams { get; init; }
}

public sealed class StudentExamReviewViewModel
{
    public StudentExamDto StudentExam { get; init; } = new();
    public IReadOnlyList<AnswerSheetRowDto> AnswerSheet { get; init; } = [];
    public DateTime ServerNow { get; init; }
    public bool IsWindowClosed => StudentExam.IsGradeReleased(ServerNow);
}
