using ITIExamSystem.Core.Entities;

namespace ITIExamSystem.Core.Helpers;

public sealed record QuestionAccuracyStat(
    int QuestionID,
    string QuestionText,
    string QuestionType,
    int Points,
    int TotalResponses,
    int CorrectResponses,
    decimal AccuracyPercent,
    int UnansweredResponses = 0);

public sealed class ExamAnalyticsSummary
{
    public int TotalRegistered { get; init; }
    public int StartedCount { get; init; }
    public int AbsentClosedCount { get; init; }
    public int SubmittedCount { get; init; }
    public int GradedCount { get; init; }
    public int PassedCount { get; init; }
    public int FailedCount { get; init; }

    public decimal AttendanceRate { get; init; }
    public decimal PassRate { get; init; }
    public decimal RegisteredPassRate { get; init; }
    public decimal AverageGrade { get; init; }
    public decimal HighestGrade { get; init; }
    public decimal LowestGrade { get; init; }

    public int ExcellentCount { get; init; }  // >= 85
    public int VeryGoodCount { get; init; }   // 75 - 84.99
    public int GoodCount { get; init; }       // 65 - 74.99
    public int PassCount { get; init; }       // 60 - 64.99
    public int FailCount { get; init; }       // < 60

    public IReadOnlyList<QuestionAccuracyStat> QuestionStats { get; init; } = [];
}

public static class ExamAnalyticsCalculator
{
    public static ExamAnalyticsSummary Calculate(
        IReadOnlyList<StudentExamDto> roster,
        IReadOnlyList<StudentAnswerDetailDto>? answerDetails = null,
        IReadOnlyList<ExamQuestionDto>? examQuestions = null)
    {
        int total = roster.Count;
        // Students who actually opened the exam (excludes absent students auto-closed at 0 without StartTime)
        int started = roster.Count(r => r.StartTime.HasValue);
        int absentClosed = roster.Count(r => !r.StartTime.HasValue && r.SubmitTime.HasValue);
        int submitted = roster.Count(r => r.SubmitTime.HasValue);
        var graded = roster.Where(r => r.Grade.HasValue).Select(r => r.Grade!.Value).ToList();

        int passed = graded.Count(g => g >= AcademicRules.PassingGrade);
        int failed = graded.Count - passed;

        var evaluatedDetails = (answerDetails ?? [])
            .Where(d => d.IsCorrect.HasValue)
            .ToList();

        var qStats = new List<QuestionAccuracyStat>();

        if (examQuestions is { Count: > 0 } && answerDetails is not null)
        {
            var byQId = evaluatedDetails
                .GroupBy(d => d.QuestionID)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var eq in examQuestions)
            {
                byQId.TryGetValue(eq.QuestionID, out var qRows);
                int answeredCount = qRows?.Count ?? 0;
                int correctCount = qRows?.Count(x => x.IsCorrect == true) ?? 0;
                int unanswered = Math.Max(0, submitted - answeredCount);
                int denom = Math.Max(submitted, answeredCount);
                decimal pct = denom == 0
                    ? 0m
                    : Math.Round(correctCount * 100m / denom, 1, MidpointRounding.AwayFromZero);

                qStats.Add(new QuestionAccuracyStat(
                    eq.QuestionID,
                    eq.QuestionText ?? "",
                    eq.QuestionType ?? "",
                    eq.QuestionPoints,
                    answeredCount,
                    correctCount,
                    pct,
                    unanswered));
            }
        }

        qStats = qStats
            .OrderBy(x => x.AccuracyPercent)
            .ThenBy(x => x.QuestionID)
            .ToList();

        return new ExamAnalyticsSummary
        {
            TotalRegistered = total,
            StartedCount = started,
            AbsentClosedCount = absentClosed,
            SubmittedCount = submitted,
            GradedCount = graded.Count,
            PassedCount = passed,
            FailedCount = failed,
            AttendanceRate = total == 0 ? 0m : Math.Round(started * 100m / total, 1, MidpointRounding.AwayFromZero),
            PassRate = graded.Count == 0 ? 0m : Math.Round(passed * 100m / graded.Count, 1, MidpointRounding.AwayFromZero),
            RegisteredPassRate = total == 0 ? 0m : Math.Round(passed * 100m / total, 1, MidpointRounding.AwayFromZero),
            AverageGrade = graded.Count == 0 ? 0m : Math.Round(graded.Average(), 2, MidpointRounding.AwayFromZero),
            HighestGrade = graded.Count == 0 ? 0m : graded.Max(),
            LowestGrade = graded.Count == 0 ? 0m : graded.Min(),
            ExcellentCount = graded.Count(g => g >= 85m),
            VeryGoodCount = graded.Count(g => g >= 75m && g < 85m),
            GoodCount = graded.Count(g => g >= 65m && g < 75m),
            PassCount = graded.Count(g => g >= AcademicRules.PassingGrade && g < 65m),
            FailCount = failed,
            QuestionStats = qStats
        };
    }
}
