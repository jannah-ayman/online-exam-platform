using System.Globalization;
using System.Text;
using ITIExamSystem.Core.Entities;

namespace ITIExamSystem.Core.Helpers;

public static class CsvFormatter
{
    private static readonly char[] FormulaTriggerChars = ['=', '+', '-', '@', '\t', '\r'];

    /// <summary>
    /// Formats a CSV cell safely with RFC-4180 quote escaping and Excel/Sheets formula-injection neutralization.
    /// </summary>
    public static string Cell(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
            return "\"\"";

        string sanitized = raw;
        string trimmedStart = sanitized.TrimStart(' ');
        if (sanitized.IndexOfAny(FormulaTriggerChars) == 0 ||
            (trimmedStart.Length > 0 && FormulaTriggerChars.Contains(trimmedStart[0])))
        {
            sanitized = "'" + sanitized;
        }

        return $"\"{sanitized.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    public static string ExamRoster(IEnumerable<StudentExamDto> roster)
    {
        var sb = new StringBuilder();
        sb.AppendLine("StudentID,StudentName,Status,StartTime,SubmitTime,Grade,Standing");
        foreach (var r in roster)
        {
            string standing = !r.Grade.HasValue ? "Not Graded" : (r.IsPassed ? "Pass" : "Fail");
            sb.AppendLine(string.Join(",",
                r.StudentID.ToString(CultureInfo.InvariantCulture),
                Cell(r.StudentName),
                Cell(r.StudentStatus),
                Cell(r.StartTime?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                Cell(r.SubmitTime?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                r.Grade?.ToString("0.00", CultureInfo.InvariantCulture) ?? "",
                Cell(standing)));
        }

        return sb.ToString();
    }

    /// <summary>Same columns as the answer sheet on screen; the correct answer and score stay empty until the exam closes.</summary>
    public static string AnswerSheet(IEnumerable<AnswerSheetRowDto> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("QuestionID,Question,ChosenAnswer,CorrectAnswer,Score,Points,Result");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(",",
                r.QuestionID.ToString(CultureInfo.InvariantCulture),
                Cell(r.QuestionText),
                Cell(r.SelectedChoiceText),
                Cell(r.CorrectChoiceText),
                r.EarnedPoints?.ToString(CultureInfo.InvariantCulture) ?? "",
                r.QuestionPoints.ToString(CultureInfo.InvariantCulture),
                Cell(r.Result)));
        }

        return sb.ToString();
    }

    public static byte[] ToUtf8BytesWithBom(string csvText)
    {
        byte[] preamble = Encoding.UTF8.GetPreamble();
        byte[] body = Encoding.UTF8.GetBytes(csvText ?? "");
        byte[] combined = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, combined, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, combined, preamble.Length, body.Length);
        return combined;
    }
}
