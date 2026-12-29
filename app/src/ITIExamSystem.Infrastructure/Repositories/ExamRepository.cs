using System.Data;
using Dapper;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;

namespace ITIExamSystem.Infrastructure.Repositories;

public sealed class ExamRepository(SqlConnectionFactory db)
{
    private const int BulkCommandTimeoutSeconds = 60;

    private sealed class QuestionChoiceCountRow
    {
        public int QuestionID { get; set; }
        public int TotalCnt { get; set; }
        public int CorrectCnt { get; set; }
    }

    public static void HydrateStudentExams(
        IList<StudentExamDto> rows,
        IReadOnlyDictionary<int, ExamDto> examsById,
        IReadOnlyDictionary<int, StudentDto> studentsById)
    {
        foreach (var row in rows)
        {
            if (examsById.TryGetValue(row.ExamID, out var exam))
            {
                if (row.CourseID == 0) row.CourseID = exam.CourseID;
                if (string.IsNullOrEmpty(row.CourseName)) row.CourseName = exam.CourseName;
                if (string.IsNullOrEmpty(row.ExamType)) row.ExamType = exam.Type;
                if (row.ExamWindowStart == default) row.ExamWindowStart = exam.Start_Date;
                if (row.ExamWindowEnd == default) row.ExamWindowEnd = exam.End_Date;
                if (row.ExamDurationMinutes <= 0) row.ExamDurationMinutes = exam.Duration;
            }

            if (studentsById.TryGetValue(row.StudentID, out var stu))
            {
                if (string.IsNullOrEmpty(row.StudentName)) row.StudentName = stu.FullName;
                if (string.IsNullOrEmpty(row.StudentStatus)) row.StudentStatus = stu.Status;
            }
        }
    }

    // ==================== 10. QUESTION & 11. CHOICE ====================
    public async Task<IReadOnlyList<QuestionDto>> GetQuestionsAsync(int? questionId = null, int? courseId = null, string? type = null)
    {
        return await SqlConnectionFactory.ExecuteWithRetryAsync(async _ =>
        {
            await using var conn = db.CreateConnection();
            var list = (await conn.QueryAsync<QuestionDto>(
                "[CRUD].[SP_Question_Select]",
                new { QuestionID = questionId, CourseID = courseId, Type = string.IsNullOrWhiteSpace(type) ? null : type },
                commandType: CommandType.StoredProcedure)).AsList();

            // Fallback hydration if target DB's SP_Question_Select omits aggregated choice readiness columns
            if (list.Count > 0 && list.All(q => q.ChoicesCount == 0 && !q.IsReadyForExam))
            {
                var counts = (await conn.QueryAsync<QuestionChoiceCountRow>(
                    """
                    SELECT c.[QuestionID],
                           COUNT(*) AS [TotalCnt],
                           SUM(CASE WHEN c.[IsCorrect] = 1 THEN 1 ELSE 0 END) AS [CorrectCnt]
                    FROM [dbo].[CHOICE] c
                    INNER JOIN [dbo].[QUESTION] q ON q.[QuestionID] = c.[QuestionID]
                    WHERE (@QuestionID IS NULL OR q.[QuestionID] = @QuestionID)
                      AND (@CourseID IS NULL OR q.[CourseID] = @CourseID)
                    GROUP BY c.[QuestionID];
                    """,
                    new { QuestionID = questionId, CourseID = courseId })).ToDictionary(x => x.QuestionID);

                foreach (var q in list)
                {
                    if (counts.TryGetValue(q.QuestionID, out var cnt))
                    {
                        q.ChoicesCount = cnt.TotalCnt;
                        q.CorrectChoicesCount = cnt.CorrectCnt;
                        q.IsReadyForExam =
                            (string.Equals(q.Type, "MCQ", StringComparison.OrdinalIgnoreCase) && cnt.TotalCnt == 4 && cnt.CorrectCnt == 1) ||
                            (string.Equals(q.Type, "TF", StringComparison.OrdinalIgnoreCase) && cnt.TotalCnt == 2 && cnt.CorrectCnt == 1);
                    }
                }
            }

            return (IReadOnlyList<QuestionDto>)list;
        });
    }

    public async Task<int> CreateQuestionWithChoicesAsync(int courseId, string text, string type, int points, IEnumerable<ChoiceInputDto> choices)
    {
        await using var conn = db.CreateConnection();
        var p = new DynamicParameters();
        p.Add("@CourseID", courseId);
        p.Add("@Text", text);
        p.Add("@Type", type);
        p.Add("@Points", points);
        p.Add("@Choices", TvpHelper.ToQuestionChoicesTvp(choices));
        p.Add("@NewQuestionID", dbType: DbType.Int32, direction: ParameterDirection.Output);
        await conn.ExecuteAsync("[CRUD].[SP_Question_Insert]", p, commandType: CommandType.StoredProcedure);
        return p.Get<int?>("@NewQuestionID")
            ?? throw new InvalidOperationException("Failed to retrieve the newly created question identifier.");
    }

    /// <summary>
    /// Atomically updates question metadata, choice texts (handling text swaps safely without unique-index collisions),
    /// and the single correct choice inside one SQL transaction.
    /// </summary>
    public async Task UpdateQuestionWithChoicesAsync(
        int questionId,
        int courseId,
        string text,
        int points,
        IReadOnlyList<ChoiceInputDto> updatedChoices,
        int correctChoiceNo)
    {
        await using var conn = db.CreateConnection();
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            await conn.ExecuteAsync(
                "[CRUD].[SP_Question_Update]",
                new { QuestionID = questionId, Text = text, Points = points, CourseID = courseId },
                transaction: tx,
                commandType: CommandType.StoredProcedure);

            var currentChoices = (await conn.QueryAsync<ChoiceDto>(
                "[CRUD].[SP_Choice_Select]",
                new { QuestionID = questionId, ChoiceNo = (int?)null },
                transaction: tx,
                commandType: CommandType.StoredProcedure)).AsList();

            var currentTextByNo = currentChoices.ToDictionary(c => c.ChoiceNo, c => (c.ChoiceText ?? "").Trim());

            // Stage any choice whose new text collides with another choice's existing text (e.g., swapping Choice 1 & Choice 2)
            string swapTokenPrefix = $"__SWAP_{Guid.NewGuid():N}_";
            foreach (var choice in updatedChoices)
            {
                bool collidesWithOtherExisting = currentTextByNo.Any(kv =>
                    kv.Key != choice.ChoiceNo &&
                    string.Equals(kv.Value, choice.Text, StringComparison.OrdinalIgnoreCase));

                if (collidesWithOtherExisting)
                {
                    await conn.ExecuteAsync(
                        "[CRUD].[SP_Choice_Update]",
                        new
                        {
                            QuestionID = questionId,
                            ChoiceNo = choice.ChoiceNo,
                            Text = $"{swapTokenPrefix}{choice.ChoiceNo}__",
                            IsCorrect = (bool?)null,
                            SwitchCorrect = true
                        },
                        transaction: tx,
                        commandType: CommandType.StoredProcedure);
                }
            }

            // Apply final choice texts
            foreach (var choice in updatedChoices)
            {
                await conn.ExecuteAsync(
                    "[CRUD].[SP_Choice_Update]",
                    new
                    {
                        QuestionID = questionId,
                        ChoiceNo = choice.ChoiceNo,
                        Text = choice.Text,
                        IsCorrect = (bool?)null,
                        SwitchCorrect = true
                    },
                    transaction: tx,
                    commandType: CommandType.StoredProcedure);
            }

            // Atomically switch the single correct choice
            await conn.ExecuteAsync(
                "[CRUD].[SP_Choice_Update]",
                new
                {
                    QuestionID = questionId,
                    ChoiceNo = correctChoiceNo,
                    Text = (string?)null,
                    IsCorrect = true,
                    SwitchCorrect = true
                },
                transaction: tx,
                commandType: CommandType.StoredProcedure);

            await tx.CommitAsync();
        }
        catch
        {
            if (tx.Connection is not null)
                await tx.RollbackAsync();
            throw;
        }
    }

    public Task DeleteQuestionAsync(int questionId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Question_Delete]", new { QuestionID = questionId });

    public Task<IReadOnlyList<ChoiceDto>> GetChoicesAsync(int questionId) =>
        db.QueryProcAsync<ChoiceDto>("[CRUD].[SP_Choice_Select]", new { QuestionID = questionId });

    public async Task<IReadOnlyList<ChoiceDto>> GetChoicesByCourseAsync(int courseId)
    {
        return await SqlConnectionFactory.ExecuteWithRetryAsync(async _ =>
        {
            await using var conn = db.CreateConnection();
            var rows = await conn.QueryAsync<ChoiceDto>(
                """
                SELECT
                    c.[QuestionID],
                    q.[Text] AS [QuestionText],
                    q.[Type] AS [QuestionType],
                    c.[ChoiceNo],
                    c.[Text] AS [ChoiceText],
                    c.[IsCorrect]
                FROM [dbo].[CHOICE] c
                INNER JOIN [dbo].[QUESTION] q ON q.[QuestionID] = c.[QuestionID]
                WHERE q.[CourseID] = @CourseID
                ORDER BY c.[QuestionID], c.[ChoiceNo];
                """,
                new { CourseID = courseId });
            return (IReadOnlyList<ChoiceDto>)rows.AsList();
        });
    }

    // ==================== 12. EXAM & 13. EXAM_QUESTION ====================
    public Task<IReadOnlyList<ExamDto>> GetExamsAsync(int? examId = null, int? courseId = null, string? type = null) =>
        db.QueryProcAsync<ExamDto>("[CRUD].[SP_Exam_Select]", new { ExamID = examId, CourseID = courseId, Type = string.IsNullOrWhiteSpace(type) ? null : type });

    public async Task<int> GenerateRandomExamAsync(int courseId, int mcqCount, int tfCount, DateTime startDate, DateTime endDate, int duration, string type)
    {
        await using var conn = db.CreateConnection();
        var p = new DynamicParameters();
        p.Add("@CourseID", courseId);
        p.Add("@MCQCount", mcqCount);
        p.Add("@TFCount", tfCount);
        p.Add("@StartDate", startDate);
        p.Add("@EndDate", endDate);
        p.Add("@Duration", duration);
        p.Add("@Type", type);
        p.Add("@ExamID", dbType: DbType.Int32, direction: ParameterDirection.Output);
        await conn.ExecuteAsync(
            "[dbo].[SP_ExamGeneration]",
            p,
            commandTimeout: BulkCommandTimeoutSeconds,
            commandType: CommandType.StoredProcedure);
        return p.Get<int?>("@ExamID")
            ?? throw new InvalidOperationException("Exam generation did not return an exam identifier.");
    }

    public async Task<int> CreateManualExamAsync(DateTime startDate, DateTime endDate, int duration, string type, int courseId)
    {
        await using var conn = db.CreateConnection();
        var p = new DynamicParameters();
        p.Add("@Start_Date", startDate);
        p.Add("@End_Date", endDate);
        p.Add("@Duration", duration);
        p.Add("@Type", type);
        p.Add("@CourseID", courseId);
        p.Add("@NewExamID", dbType: DbType.Int32, direction: ParameterDirection.Output);
        await conn.ExecuteAsync("[CRUD].[SP_Exam_Insert]", p, commandType: CommandType.StoredProcedure);
        return p.Get<int?>("@NewExamID")
            ?? throw new InvalidOperationException("Manual exam creation did not return an exam identifier.");
    }

    public Task UpdateExamAsync(int examId, DateTime? startDate, DateTime? endDate, int? duration, string? type, int? courseId) =>
        db.ExecuteProcAsync(
            "[CRUD].[SP_Exam_Update]",
            new { ExamID = examId, Start_Date = startDate, End_Date = endDate, Duration = duration, Type = type, CourseID = courseId });

    public Task DeleteExamAsync(int examId) =>
        db.ExecuteProcAsync("[CRUD].[SP_Exam_Delete]", new { ExamID = examId });

    public Task<IReadOnlyList<ExamQuestionDto>> GetExamQuestionsAdminAsync(int examId) =>
        db.QueryProcAsync<ExamQuestionDto>("[CRUD].[SP_ExamQuestion_Select]", new { ExamID = examId });

    public Task AddQuestionToExamAsync(int examId, int questionId) =>
        db.ExecuteProcAsync("[CRUD].[SP_ExamQuestion_Insert]", new { ExamID = examId, QuestionID = questionId });

    public Task ReplaceQuestionInExamAsync(int examId, int oldQuestionId, int newQuestionId) =>
        db.ExecuteProcAsync("[CRUD].[SP_ExamQuestion_Update]", new { ExamID = examId, OldQuestionID = oldQuestionId, NewQuestionID = newQuestionId });

    public Task RemoveQuestionFromExamAsync(int examId, int questionId) =>
        db.ExecuteProcAsync("[CRUD].[SP_ExamQuestion_Delete]", new { ExamID = examId, QuestionID = questionId });

    // ==================== 14. STUDENT_EXAM & 15. STUDENT_ANSWERS & CORE WORKFLOW ====================
    public async Task<int> RegisterBranchTrackForExamAsync(int examId, int branchId, int trackId)
    {
        await using var conn = db.CreateConnection();
        int? count = await conn.ExecuteScalarAsync<int?>(
            "[dbo].[SP_ExamRegisterBranchTrack]",
            new { ExamID = examId, BranchID = branchId, TrackID = trackId },
            commandTimeout: BulkCommandTimeoutSeconds,
            commandType: CommandType.StoredProcedure);
        return count ?? 0;
    }

    public async Task<int> CloseUnsubmittedExamsAsync(int examId, int graceMinutes = 5)
    {
        int clampedGrace = InputValidators.ClampGraceMinutes(graceMinutes);
        await using var conn = db.CreateConnection();
        int? closed = await conn.ExecuteScalarAsync<int?>(
            "[dbo].[SP_CloseUnsubmittedExams]",
            new { ExamID = examId, GraceMinutes = clampedGrace },
            commandTimeout: BulkCommandTimeoutSeconds,
            commandType: CommandType.StoredProcedure);
        return closed ?? 0;
    }

    public async Task StartExamAsync(int studentId, int examId)
    {
        await using var conn = db.CreateConnection();
        var p = new DynamicParameters();
        p.Add("@StudentID", studentId);
        p.Add("@ExamID", examId);
        p.Add("@StartTime", dbType: DbType.DateTime2, direction: ParameterDirection.Output);
        p.Add("@Deadline", dbType: DbType.DateTime2, direction: ParameterDirection.Output);
        await conn.ExecuteAsync("[dbo].[SP_ExamStart]", p, commandType: CommandType.StoredProcedure);
    }

    public Task SubmitExamAnswersAsync(int studentId, int examId, IEnumerable<AnswerInputDto> answers) =>
        db.ExecuteProcAsync(
            "[dbo].[SP_ExamAnswers]",
            new { StudentID = studentId, ExamID = examId, Answers = TvpHelper.ToExamAnswersTvp(answers) },
            BulkCommandTimeoutSeconds);

    public async Task<decimal> RecalculateCorrectionAsync(int studentId, int examId)
    {
        await using var conn = db.CreateConnection();
        var p = new DynamicParameters();
        p.Add("@StudentID", studentId);
        p.Add("@ExamID", examId);
        p.Add("@Grade", dbType: DbType.Decimal, precision: 6, scale: 2, direction: ParameterDirection.Output);
        await conn.ExecuteAsync("[dbo].[SP_ExamCorrection]", p, commandType: CommandType.StoredProcedure);
        return p.Get<decimal?>("@Grade")
            ?? throw new InvalidOperationException("Grade recalculation did not return a grade value.");
    }

    public async Task<IReadOnlyList<StudentExamDto>> GetStudentExamsAsync(int? studentId = null, int? examId = null)
    {
        return await SqlConnectionFactory.ExecuteWithRetryAsync(async _ =>
        {
            await using var conn = db.CreateConnection();
            var list = (await conn.QueryAsync<StudentExamDto>(
                "[CRUD].[SP_StudentExam_Select]",
                new { StudentID = studentId, ExamID = examId },
                commandType: CommandType.StoredProcedure)).AsList();

            // Fallback hydration if target DB's SP_StudentExam_Select omits joined EXAM/COURSE/STUDENT columns
            if (list.Count > 0 && list.Any(r => r.ExamWindowStart == default || string.IsNullOrEmpty(r.CourseName) || string.IsNullOrEmpty(r.StudentName)))
            {
                var exams = (await conn.QueryAsync<ExamDto>(
                    "[CRUD].[SP_Exam_Select]",
                    new { ExamID = examId, CourseID = (int?)null, Type = (string?)null },
                    commandType: CommandType.StoredProcedure)).ToDictionary(e => e.ExamID);

                var students = (await conn.QueryAsync<StudentDto>(
                    "[CRUD].[SP_Student_Select]",
                    new { StudentID = studentId, BranchID = (int?)null, TrackID = (int?)null, Status = (string?)null },
                    commandType: CommandType.StoredProcedure)).ToDictionary(s => s.StudentID);

                HydrateStudentExams(list, exams, students);
            }

            return (IReadOnlyList<StudentExamDto>)list;
        });
    }

    public async Task<IReadOnlyList<StudentAnswerDetailDto>> GetStudentAnswerDetailsAsync(int examId)
    {
        return await SqlConnectionFactory.ExecuteWithRetryAsync(async _ =>
        {
            await using var conn = db.CreateConnection();
            var list = (await conn.QueryAsync<StudentAnswerDetailDto>(
                "[CRUD].[SP_StudentAnswers_Select]",
                new { ExamID = examId },
                commandType: CommandType.StoredProcedure)).AsList();

            // Fallback hydration if target DB's SP_StudentAnswers_Select omits joined QUESTION/CHOICE/anti-leak columns
            if (list.Count > 0 && list.Any(a => string.IsNullOrEmpty(a.QuestionText) || string.IsNullOrEmpty(a.SelectedChoiceText)))
            {
                list = (await conn.QueryAsync<StudentAnswerDetailDto>(
                    """
                    DECLARE @Now DATETIME2 = SYSDATETIME();
                    SELECT
                        sa.[StudentID],
                        CONCAT(s.[FirstName], N' ', s.[LastName]) AS [StudentName],
                        sa.[ExamID],
                        sa.[QuestionID],
                        q.[Text]       AS [QuestionText],
                        q.[Type]       AS [QuestionType],
                        q.[Points]     AS [QuestionPoints],
                        sa.[ChoiceNo],
                        ch.[Text]      AS [SelectedChoiceText],
                        CASE WHEN @Now > e.[End_Date] THEN ch.[IsCorrect] ELSE NULL END AS [IsCorrect],
                        CASE WHEN @Now > e.[End_Date] THEN CASE WHEN ch.[IsCorrect] = 1 THEN q.[Points] ELSE 0 END ELSE NULL END AS [EarnedPoints]
                    FROM [dbo].[STUDENT_ANSWERS] sa
                    INNER JOIN [dbo].[STUDENT]  s  ON s.[StudentID]  = sa.[StudentID]
                    INNER JOIN [dbo].[EXAM]     e  ON e.[ExamID]     = sa.[ExamID]
                    INNER JOIN [dbo].[QUESTION] q  ON q.[QuestionID] = sa.[QuestionID]
                    INNER JOIN [dbo].[CHOICE]   ch ON ch.[QuestionID] = sa.[QuestionID] AND ch.[ChoiceNo] = sa.[ChoiceNo]
                    WHERE sa.[ExamID] = @ExamID
                    ORDER BY sa.[StudentID], sa.[QuestionID];
                    """,
                    new { ExamID = examId })).AsList();
            }

            return (IReadOnlyList<StudentAnswerDetailDto>)list;
        });
    }

    // Inline SQL: no stored procedure returns unanswered questions together with the correct choice.
    // The window check is in the query so the answer key never reaches the app while the exam is open.
    public async Task<IReadOnlyList<AnswerSheetRowDto>> GetAnswerSheetAsync(int studentId, int examId)
    {
        return await SqlConnectionFactory.ExecuteWithRetryAsync(async _ =>
        {
            await using var conn = db.CreateConnection();
            return (IReadOnlyList<AnswerSheetRowDto>)(await conn.QueryAsync<AnswerSheetRowDto>(
                """
                DECLARE @Now DATETIME2 = SYSDATETIME();
                SELECT
                    q.[QuestionID],
                    q.[Text]           AS [QuestionText],
                    q.[Points]         AS [QuestionPoints],
                    sa.[ChoiceNo],
                    picked.[Text]      AS [SelectedChoiceText],
                    answer.[ChoiceNo]  AS [CorrectChoiceNo],
                    answer.[Text]      AS [CorrectChoiceText],
                    CASE WHEN @Now > e.[End_Date] THEN ISNULL(picked.[IsCorrect], 0) END AS [IsCorrect],
                    CASE WHEN @Now > e.[End_Date] THEN IIF(picked.[IsCorrect] = 1, q.[Points], 0) END AS [EarnedPoints]
                FROM [dbo].[STUDENT_EXAM] se
                INNER JOIN [dbo].[EXAM]          e  ON e.[ExamID]     = se.[ExamID]
                INNER JOIN [dbo].[EXAM_QUESTION] eq ON eq.[ExamID]    = se.[ExamID]
                INNER JOIN [dbo].[QUESTION]      q  ON q.[QuestionID] = eq.[QuestionID]
                LEFT JOIN [dbo].[STUDENT_ANSWERS] sa
                    ON sa.[StudentID] = se.[StudentID] AND sa.[ExamID] = se.[ExamID] AND sa.[QuestionID] = q.[QuestionID]
                LEFT JOIN [dbo].[CHOICE] picked
                    ON picked.[QuestionID] = sa.[QuestionID] AND picked.[ChoiceNo] = sa.[ChoiceNo]
                OUTER APPLY (
                    SELECT TOP (1) c.[ChoiceNo], c.[Text]
                    FROM [dbo].[CHOICE] c
                    WHERE c.[QuestionID] = q.[QuestionID] AND c.[IsCorrect] = 1 AND @Now > e.[End_Date]
                    ORDER BY c.[ChoiceNo]
                ) answer
                WHERE se.[StudentID] = @StudentID AND se.[ExamID] = @ExamID
                ORDER BY q.[QuestionID];
                """,
                new { StudentID = studentId, ExamID = examId })).AsList();
        });
    }
}
