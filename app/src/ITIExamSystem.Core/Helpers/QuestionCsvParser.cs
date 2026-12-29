using System.Globalization;
using System.Text;
using ITIExamSystem.Core.Entities;

namespace ITIExamSystem.Core.Helpers;

public sealed record ParsedCsvQuestionRow(
    string Type,
    int Points,
    string QuestionText,
    IReadOnlyList<ChoiceInputDto> Choices,
    int LineNumber = 0);

public sealed record CsvImportParseResult(
    IReadOnlyList<ParsedCsvQuestionRow> ValidRows,
    IReadOnlyList<string> Errors);

public static class QuestionCsvParser
{
    public const int MaxImportRows = 500;
    public const long MaxImportFileBytes = 1 * 1024 * 1024; // 1 MB

    public const string SampleTemplateCsv =
        "Type,Points,QuestionText,Choice1,Choice2,Choice3,Choice4,CorrectChoiceNo\r\n" +
        "MCQ,5,\"Which clause filters aggregated groups in a query?\",WHERE,HAVING,ORDER BY,DISTINCT,2\r\n" +
        "TF,2,\"A PRIMARY KEY column allows NULL values.\",True,False,,,2\r\n";

    public static CsvImportParseResult Parse(string? csvContent)
    {
        var valid = new List<ParsedCsvQuestionRow>();
        var errors = new List<string>();

        string cleanedInput = (csvContent ?? "").TrimStart('\uFEFF');
        if (string.IsNullOrWhiteSpace(cleanedInput))
        {
            errors.Add("CSV content is empty.");
            return new CsvImportParseResult(valid, errors);
        }

        var records = TokenizeCsvRecords(cleanedInput, out string? syntaxError);
        if (syntaxError is not null)
        {
            errors.Add(syntaxError);
            return new CsvImportParseResult(valid, errors);
        }

        int dataRowCount = 0;
        foreach (var (lineNum, cols) in records)
        {
            if (cols.All(string.IsNullOrWhiteSpace))
                continue;

            string firstCol = cols[0].TrimStart('\uFEFF').Trim();

            // Skip optional header row
            if (cols.Count >= 3 &&
                firstCol.Equals("Type", StringComparison.OrdinalIgnoreCase) &&
                cols[1].Trim().Equals("Points", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            dataRowCount++;
            if (dataRowCount > MaxImportRows)
            {
                errors.Add($"CSV exceeds maximum batch limit of {MaxImportRows} rows per import.");
                break;
            }

            if (cols.Count != 8)
            {
                errors.Add($"Line {lineNum}: Expected exactly 8 columns (got {cols.Count}). Wrap text containing commas in double quotes.");
                continue;
            }

            if (!int.TryParse(cols[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int points) ||
                !int.TryParse(cols[7].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int correctNo))
            {
                errors.Add($"Line {lineNum}: Points and CorrectChoiceNo must be whole numbers.");
                continue;
            }

            if (!InputValidators.ValidateQuestionInput(
                cols[2], firstCol, points, cols.GetRange(3, 4), correctNo,
                out string type, out string text, out var choices, out string error))
            {
                errors.Add($"Line {lineNum}: {error}");
                continue;
            }

            if (type == "TF" && (!string.IsNullOrWhiteSpace(cols[5]) || !string.IsNullOrWhiteSpace(cols[6])))
            {
                errors.Add($"Line {lineNum}: TF questions must have exactly 2 choices (leave Choice3 and Choice4 empty).");
                continue;
            }

            valid.Add(new ParsedCsvQuestionRow(type, points, text, choices, lineNum));
        }

        return new CsvImportParseResult(valid, errors);
    }

    private static List<(int LineNumber, List<string> Columns)> TokenizeCsvRecords(string text, out string? syntaxError)
    {
        syntaxError = null;
        var records = new List<(int, List<string>)>();
        var currentCols = new List<string>();
        var currentCell = new StringBuilder();

        bool inQuotes = false;
        int currentLine = 1;
        int recordStartLine = 1;

        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        currentCell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    if (ch == '\r')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '\n')
                            i++;
                        currentCell.Append('\n');
                        currentLine++;
                    }
                    else
                    {
                        if (ch == '\n')
                            currentLine++;
                        currentCell.Append(ch);
                    }
                }
            }
            else
            {
                if (ch == '"')
                {
                    inQuotes = true;
                }
                else if (ch == ',')
                {
                    currentCols.Add(currentCell.ToString());
                    currentCell.Clear();
                }
                else if (ch is '\r' or '\n')
                {
                    if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                        i++;

                    currentCols.Add(currentCell.ToString());
                    currentCell.Clear();
                    records.Add((recordStartLine, currentCols));
                    currentCols = [];

                    currentLine++;
                    recordStartLine = currentLine;
                }
                else
                {
                    currentCell.Append(ch);
                }
            }
        }

        if (inQuotes)
        {
            syntaxError = $"Line {recordStartLine}: Unclosed double quote in CSV content.";
            return records;
        }

        if (currentCell.Length > 0 || currentCols.Count > 0)
        {
            currentCols.Add(currentCell.ToString());
            records.Add((recordStartLine, currentCols));
        }

        return records;
    }
}
