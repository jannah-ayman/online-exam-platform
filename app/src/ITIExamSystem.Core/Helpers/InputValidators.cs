using System.Globalization;
using System.Text.RegularExpressions;
using ITIExamSystem.Core.Entities;

namespace ITIExamSystem.Core.Helpers;

public static partial class InputValidators
{
    public const int MinQuestionPoints = 1;
    public const int MaxQuestionPoints = 100;
    public const int MaxQuestionTextLength = 1000;
    public const int MaxChoiceTextLength = 500;
    public const int MinExamDurationMinutes = 5;
    public const int MaxExamDurationMinutes = 360;

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^[0-9+() \-]{7,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex PhonePattern();

    /// <summary>SQL accepts late answers for DefaultGraceMinutes, so closing any earlier would zero a valid attempt.</summary>
    public static int ClampGraceMinutes(int graceMinutes) =>
        Math.Clamp(graceMinutes, ExamTimerCalculator.DefaultGraceMinutes, 60);

    public static bool TryParseInvariantGrade(string? rawGrade, out decimal grade) =>
        decimal.TryParse(rawGrade, NumberStyles.Number, CultureInfo.InvariantCulture, out grade);

    public static bool ValidateEmail(string? rawEmail, out string normalized, out string error)
    {
        normalized = (rawEmail ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > 150 || !EmailPattern().IsMatch(normalized))
        {
            error = "Please provide a valid email address (up to 150 characters).";
            return false;
        }

        error = "";
        return true;
    }

    public static bool ValidatePersonName(string? rawName, string label, out string cleaned, out string error)
    {
        cleaned = (rawName ?? "").Trim();
        if (cleaned.Length is < 2 or > 50)
        {
            error = $"{label} must be between 2 and 50 characters.";
            return false;
        }

        error = "";
        return true;
    }

    public static bool ValidateTopicTitle(string? rawTitle, out string cleaned, out string error)
    {
        cleaned = (rawTitle ?? "").Trim();
        error = cleaned.Length is < 2 or > 150 ? "Topic title must be between 2 and 150 characters." : "";
        return error.Length == 0;
    }

    public static bool ValidatePhone(string? rawPhone, out string cleaned, out string error)
    {
        cleaned = (rawPhone ?? "").Trim();
        if (!PhonePattern().IsMatch(cleaned) || !cleaned.Any(char.IsDigit))
        {
            error = "Phone number must be 7 to 20 characters and contain valid digits.";
            return false;
        }

        error = "";
        return true;
    }

    public static bool ValidateGender(string? rawGender, out string? normalized, out string error)
    {
        string trimmed = (rawGender ?? "").Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            normalized = null;
            error = "";
            return true;
        }

        if (trimmed.Equals("Male", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Male";
            error = "";
            return true;
        }

        if (trimmed.Equals("Female", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Female";
            error = "";
            return true;
        }

        normalized = null;
        error = "Gender must be Male, Female, or unspecified.";
        return false;
    }

    public static bool ValidateStudentStatus(string? rawStatus, out string normalized, out string error)
    {
        string trimmed = (rawStatus ?? "").Trim();
        if (trimmed.Equals("Active", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Active";
            error = "";
            return true;
        }
        if (trimmed.Equals("Graduated", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Graduated";
            error = "";
            return true;
        }
        if (trimmed.Equals("Suspended", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Suspended";
            error = "";
            return true;
        }

        normalized = "";
        error = "Student status must be Active, Graduated, or Suspended.";
        return false;
    }

    public static bool ValidateGpa(decimal gpa, out string error)
    {
        if (gpa is < 0.00m or > 4.00m)
        {
            error = "GPA must be between 0.00 and 4.00.";
            return false;
        }

        error = "";
        return true;
    }

    public static bool ValidateQuestionInput(
        string? rawText,
        string? rawType,
        int points,
        IReadOnlyList<string>? rawChoices,
        int correctChoiceNo,
        out string normalizedType,
        out string cleanedText,
        out List<ChoiceInputDto> choices,
        out string error)
    {
        normalizedType = "";
        cleanedText = (rawText ?? "").Trim();
        choices = [];

        string typeToken = (rawType ?? "").Trim().ToUpperInvariant();
        if (typeToken is not ("MCQ" or "TF"))
        {
            error = "Question type must be explicitly 'MCQ' or 'TF'.";
            return false;
        }
        normalizedType = typeToken;

        if (cleanedText.Length < 3 || cleanedText.Length > MaxQuestionTextLength)
        {
            error = $"Question text must be between 3 and {MaxQuestionTextLength} characters.";
            return false;
        }

        if (points < MinQuestionPoints || points > MaxQuestionPoints)
        {
            error = $"Question points must be between {MinQuestionPoints} and {MaxQuestionPoints}.";
            return false;
        }

        int expectedChoices = normalizedType == "TF" ? 2 : 4;
        if (rawChoices is null || rawChoices.Count < expectedChoices)
        {
            error = $"A {normalizedType} question requires {expectedChoices} choices.";
            return false;
        }

        if (correctChoiceNo < 1 || correctChoiceNo > expectedChoices)
        {
            error = $"Correct choice number must be between 1 and {expectedChoices}.";
            return false;
        }

        for (int i = 0; i < expectedChoices; i++)
        {
            string cText = (rawChoices[i] ?? "").Trim();
            if (string.IsNullOrEmpty(cText) || cText.Length > MaxChoiceTextLength)
            {
                error = $"Choice #{i + 1} is required and cannot exceed {MaxChoiceTextLength} characters.";
                return false;
            }
            choices.Add(new ChoiceInputDto(i + 1, cText, (i + 1) == correctChoiceNo));
        }

        if (choices.Select(c => c.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() != expectedChoices)
        {
            error = "All choices within a question must have distinct text.";
            return false;
        }

        error = "";
        return true;
    }

    public static bool ValidateExamSchedule(
        DateTime startDate,
        DateTime endDate,
        int duration,
        string? rawType,
        out string normalizedType,
        out string error)
    {
        normalizedType = "";
        string t = (rawType ?? "").Trim();
        if (t.Equals("Normal", StringComparison.OrdinalIgnoreCase))
            normalizedType = "Normal";
        else if (t.Equals("Corrective", StringComparison.OrdinalIgnoreCase))
            normalizedType = "Corrective";
        else
        {
            error = "Exam type must be Normal or Corrective.";
            return false;
        }

        if (duration < MinExamDurationMinutes || duration > MaxExamDurationMinutes)
        {
            error = $"Exam duration must be between {MinExamDurationMinutes} and {MaxExamDurationMinutes} minutes.";
            return false;
        }

        if (endDate <= startDate)
        {
            error = "Exam window end time must be after the start time.";
            return false;
        }

        if ((endDate - startDate).TotalMinutes < duration)
        {
            error = "Exam availability window must be at least as long as the exam duration.";
            return false;
        }

        error = "";
        return true;
    }
}
