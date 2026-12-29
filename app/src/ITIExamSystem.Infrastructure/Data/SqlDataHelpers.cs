using System.Data;
using System.Text.RegularExpressions;
using Dapper;
using ITIExamSystem.Core.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace ITIExamSystem.Infrastructure.Data;

public sealed class SqlConnectionFactory(IConfiguration configuration)
{
    private static readonly HashSet<int> TransientSqlErrorNumbers =
        [1205, 1222, 40197, 40501, 40613, 49918, 49919, 49920];

    private readonly string _connectionString = configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("Database connection string is not configured.");

    public SqlConnection CreateConnection() => new(_connectionString);

    public async Task<DateTime> GetServerTimeAsync(CancellationToken cancellationToken = default)
    {
        return await ExecuteWithRetryAsync(async ct =>
        {
            await using var conn = CreateConnection();
            var cmd = new CommandDefinition("SELECT SYSDATETIME();", cancellationToken: ct);
            return await conn.ExecuteScalarAsync<DateTime>(cmd);
        }, cancellationToken);
    }

    /// <summary>Runs a read-only procedure, retrying transient SQL errors.</summary>
    public Task<IReadOnlyList<T>> QueryProcAsync<T>(string procedure, object? args = null) =>
        ExecuteWithRetryAsync(async _ =>
        {
            await using var conn = CreateConnection();
            var rows = await conn.QueryAsync<T>(procedure, args, commandType: CommandType.StoredProcedure);
            return (IReadOnlyList<T>)rows.AsList();
        });

    /// <summary>Runs a data-changing procedure once; writes are never retried.</summary>
    public async Task ExecuteProcAsync(string procedure, object args, int? commandTimeout = null)
    {
        await using var conn = CreateConnection();
        await conn.ExecuteAsync(procedure, args, commandTimeout: commandTimeout, commandType: CommandType.StoredProcedure);
    }

    public static async Task<T> ExecuteWithRetryAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken = default,
        int maxAttempts = 3)
    {
        int attempt = 0;
        while (true)
        {
            attempt++;
            try
            {
                return await action(cancellationToken);
            }
            catch (SqlException ex) when (attempt < maxAttempts && IsTransient(ex))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(80 * attempt), cancellationToken);
            }
        }
    }

    private static bool IsTransient(SqlException ex)
    {
        foreach (SqlError err in ex.Errors)
        {
            if (TransientSqlErrorNumbers.Contains(err.Number))
                return true;
        }
        return false;
    }
}

public static class TvpHelper
{
    public static DataTable BuildQuestionChoicesTable(IEnumerable<ChoiceInputDto> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);

        var table = new DataTable();
        table.Columns.Add("ChoiceNo", typeof(int));
        table.Columns.Add("Text", typeof(string));
        table.Columns.Add("IsCorrect", typeof(bool));

        var seenChoiceNos = new HashSet<int>();
        foreach (var c in choices)
        {
            if (c.ChoiceNo <= 0)
                throw new ArgumentException("Choice number must be positive.", nameof(choices));
            if (!seenChoiceNos.Add(c.ChoiceNo))
                throw new ArgumentException($"Duplicate choice number {c.ChoiceNo}.", nameof(choices));
            if (string.IsNullOrWhiteSpace(c.Text))
                throw new ArgumentException($"Choice #{c.ChoiceNo} text cannot be empty.", nameof(choices));

            table.Rows.Add(c.ChoiceNo, c.Text.Trim(), c.IsCorrect);
        }

        return table;
    }

    public static SqlMapper.ICustomQueryParameter ToQuestionChoicesTvp(IEnumerable<ChoiceInputDto> choices) =>
        BuildQuestionChoicesTable(choices).AsTableValuedParameter("CRUD.QuestionChoicesType");

    public static DataTable BuildExamAnswersTable(IEnumerable<AnswerInputDto> answers)
    {
        ArgumentNullException.ThrowIfNull(answers);

        var table = new DataTable();
        table.Columns.Add("QuestionID", typeof(int));
        table.Columns.Add("ChoiceNo", typeof(int));

        // Deduplicate by QuestionID (last selection wins) and reject non-positive IDs
        var deduplicated = new Dictionary<int, int>();
        foreach (var a in answers)
        {
            if (a.QuestionID > 0 && a.ChoiceNo > 0)
                deduplicated[a.QuestionID] = a.ChoiceNo;
        }

        foreach (var kv in deduplicated)
            table.Rows.Add(kv.Key, kv.Value);

        return table;
    }

    public static SqlMapper.ICustomQueryParameter ToExamAnswersTvp(IEnumerable<AnswerInputDto> answers) =>
        BuildExamAnswersTable(answers).AsTableValuedParameter("dbo.AnswersType");
}

public static partial class SqlErrorTranslator
{
    [GeneratedRegex(@"@[A-Za-z0-9_]+", RegexOptions.CultureInvariant)]
    private static partial Regex SqlParamTokenRegex();

    [GeneratedRegex(@"\[?(?:dbo|CRUD|Report)\]?\.\[?SP_[A-Za-z0-9_]+\]?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StoredProcTokenRegex();

    public static string Translate(SqlException ex) => Translate(ex.Number, ex.Message);

    public static string Translate(int errorNumber, string rawMessage)
    {
        if (errorNumber >= 50000)
            return SanitizeDomainMessage(rawMessage);

        return errorNumber switch
        {
            2601 or 2627 => "A record with the same unique value already exists.",
            547 => "Operation blocked because related records depend on this item or a constraint failed.",
            1205 or 1222 => "The system is busy processing a concurrent request. Please try again.",
            2628 or 8152 => "One or more entered values exceed the maximum allowed length.",
            -2 => "The operation took too long to complete. Please try again.",
            4060 or 18456 => "The service is temporarily unavailable. Please try again shortly or contact system support.",
            _ => "Unable to complete the request right now. Please verify your inputs and try again."
        };
    }

    private static string SanitizeDomainMessage(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return "The operation could not be completed due to a validation rule.";

        string cleaned = StoredProcTokenRegex().Replace(message.Trim(), "the requested operation");
        cleaned = SqlParamTokenRegex().Replace(cleaned, m => HumanizeIdentifier(m.Value[1..]));

        cleaned = cleaned
            .Replace("Start_Date", "Start Date", StringComparison.OrdinalIgnoreCase)
            .Replace("End_Date", "End Date", StringComparison.OrdinalIgnoreCase)
            .Replace("PasswordHash", "Password", StringComparison.OrdinalIgnoreCase)
            .Replace("TrackName", "Track Name", StringComparison.OrdinalIgnoreCase)
            .Replace("TrackDescription", "Track Description", StringComparison.OrdinalIgnoreCase)
            .Replace("FirstName", "First Name", StringComparison.OrdinalIgnoreCase)
            .Replace("LastName", "Last Name", StringComparison.OrdinalIgnoreCase)
            .Replace("QuestionText", "Question Text", StringComparison.OrdinalIgnoreCase)
            .Replace("CourseID", "Course ID", StringComparison.Ordinal)
            .Replace("BranchID", "Branch ID", StringComparison.Ordinal)
            .Replace("TrackID", "Track ID", StringComparison.Ordinal)
            .Replace("ExamID", "Exam ID", StringComparison.Ordinal)
            .Replace("StudentID", "Student ID", StringComparison.Ordinal)
            .Replace("InstructorID", "Instructor ID", StringComparison.Ordinal)
            .Replace("QuestionID", "Question ID", StringComparison.Ordinal)
            .Replace("TopicID", "Topic ID", StringComparison.Ordinal);

        return cleaned;
    }

    private static string HumanizeIdentifier(string identifier) =>
        identifier switch
        {
            "SwitchCorrect" => "switching the correct choice",
            _ => Regex.Replace(identifier.Replace('_', ' '), "([a-z])([A-Z])", "$1 $2")
        };
}
