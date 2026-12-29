using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web;

namespace ITIExamSystem.Tests;

public sealed class ExamSystemUnitTests
{
    // ==================== 1. TVP SCHEMA & VALIDATION CONTRACTS (TST-04, DAT-06) ====================
    [Fact]
    public void BuildQuestionChoicesTable_Mcq_MatchesSqlTvpSchemaAndValues()
    {
        var choices = new[]
        {
            new ChoiceInputDto(1, "SELECT", true),
            new ChoiceInputDto(2, "INSERT", false),
            new ChoiceInputDto(3, "DELETE", false),
            new ChoiceInputDto(4, "DROP", false)
        };

        var dt = TvpHelper.BuildQuestionChoicesTable(choices);
        var tvpParam = TvpHelper.ToQuestionChoicesTvp(choices);

        Assert.NotNull(tvpParam);
        Assert.Equal(3, dt.Columns.Count);
        Assert.Equal("ChoiceNo", dt.Columns[0].ColumnName);
        Assert.Equal(typeof(int), dt.Columns[0].DataType);
        Assert.Equal("Text", dt.Columns[1].ColumnName);
        Assert.Equal(typeof(string), dt.Columns[1].DataType);
        Assert.Equal("IsCorrect", dt.Columns[2].ColumnName);
        Assert.Equal(typeof(bool), dt.Columns[2].DataType);

        Assert.Equal(4, dt.Rows.Count);
        Assert.Equal(1, dt.Rows[0]["ChoiceNo"]);
        Assert.Equal("SELECT", dt.Rows[0]["Text"]);
        Assert.Equal(true, dt.Rows[0]["IsCorrect"]);
        Assert.Equal(false, dt.Rows[3]["IsCorrect"]);
    }

    [Fact]
    public void BuildQuestionChoicesTable_RejectsDuplicateChoiceNumbersAndEmptyText()
    {
        var duplicateNos = new[]
        {
            new ChoiceInputDto(1, "True", true),
            new ChoiceInputDto(1, "False", false)
        };
        Assert.Throws<ArgumentException>(() => TvpHelper.BuildQuestionChoicesTable(duplicateNos));

        var emptyText = new[]
        {
            new ChoiceInputDto(1, "   ", true),
            new ChoiceInputDto(2, "False", false)
        };
        Assert.Throws<ArgumentException>(() => TvpHelper.BuildQuestionChoicesTable(emptyText));
    }

    [Fact]
    public void BuildExamAnswersTable_DeduplicatesQuestionsAndIgnoresNonPositiveIds()
    {
        var answers = new[]
        {
            new AnswerInputDto(101, 2),
            new AnswerInputDto(101, 4), // Updated choice on same question
            new AnswerInputDto(0, 1),   // Invalid QuestionID
            new AnswerInputDto(105, -1),// Invalid ChoiceNo
            new AnswerInputDto(108, 3)
        };

        var dt = TvpHelper.BuildExamAnswersTable(answers);
        var tvpParam = TvpHelper.ToExamAnswersTvp(answers);

        Assert.NotNull(tvpParam);
        Assert.Equal(2, dt.Columns.Count);
        Assert.Equal("QuestionID", dt.Columns[0].ColumnName);
        Assert.Equal("ChoiceNo", dt.Columns[1].ColumnName);
        Assert.Equal(2, dt.Rows.Count);
        Assert.Equal(101, dt.Rows[0]["QuestionID"]);
        Assert.Equal(4, dt.Rows[0]["ChoiceNo"]);
        Assert.Equal(108, dt.Rows[1]["QuestionID"]);
        Assert.Equal(3, dt.Rows[1]["ChoiceNo"]);
    }

    // ==================== 2. PASSWORD SECURITY & INPUT VALIDATORS (SEC-03, SEC-07, TST-01) ====================
    [Fact]
    public void PasswordSecurity_HashPassword_ProducesBcryptCost12_AndRejectsPlainTextOrOverlong()
    {
        string hash = PasswordSecurity.HashPassword("StrongFaculty#2026");

        Assert.Equal(60, hash.Length);
        Assert.StartsWith("$2", hash, StringComparison.Ordinal);
        Assert.False(PasswordSecurity.NeedsRehash(hash));
        Assert.True(PasswordSecurity.VerifyPassword("StrongFaculty#2026", hash));
        Assert.False(PasswordSecurity.VerifyPassword("WrongFaculty#2026", hash));

        // Plain-text fallback must never succeed
        Assert.False(PasswordSecurity.VerifyPassword("PlainTextSecret99", "PlainTextSecret99"));

        // Truncated/malformed BCrypt must fail safely without throwing
        Assert.False(PasswordSecurity.VerifyPassword("StrongFaculty#2026", "$2a$12$short"));

        // Overlong (>128 chars) passwords must be rejected to prevent CPU hashing DoS
        string overlong = new('A', 129);
        Assert.Throws<ArgumentOutOfRangeException>(() => PasswordSecurity.HashPassword(overlong));
        Assert.False(PasswordSecurity.VerifyPassword(overlong, hash));
    }

    [Fact]
    public void PasswordSecurity_VerifiesLegacyPbkdf2AndSha256_AndFlagsNeedsRehash()
    {
        // Ephemeral test-only legacy PBKDF2 hash (no live credentials embedded — TST-01)
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] derived = Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes("EphemeralUnitPass!99"),
            salt,
            100_000,
            HashAlgorithmName.SHA256,
            32);
        string legacyPbkdf2 = $"PBKDF2${Convert.ToBase64String(salt)}${Convert.ToBase64String(derived)}";

        Assert.True(PasswordSecurity.VerifyPassword("EphemeralUnitPass!99", legacyPbkdf2));
        Assert.False(PasswordSecurity.VerifyPassword("WrongPass!99", legacyPbkdf2));
        Assert.True(PasswordSecurity.NeedsRehash(legacyPbkdf2));

        // Truncated PBKDF2 key (<32 bytes) must be rejected even if derived prefix matches
        string truncatedPbkdf2 = $"PBKDF2${Convert.ToBase64String(salt)}${Convert.ToBase64String(derived[..16])}";
        Assert.False(PasswordSecurity.VerifyPassword("EphemeralUnitPass!99", truncatedPbkdf2));

        // Legacy 64-char SHA-256 hex
        string sha256Hex = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("LegacySeed#2026")));
        Assert.True(PasswordSecurity.VerifyPassword("LegacySeed#2026", sha256Hex));
        Assert.True(PasswordSecurity.NeedsRehash(sha256Hex));

        // 64-char non-hex string must fail cleanly
        Assert.False(PasswordSecurity.VerifyPassword("LegacySeed#2026", new string('Z', 64)));
    }

    [Theory]
    [InlineData("short7!", false)]
    [InlineData("ValidPass#2026", true)]
    [InlineData("", false)]
    public void PasswordSecurity_ValidateNewPassword_EnforcesUnifiedPolicy(string candidate, bool expectedValid)
    {
        Assert.Equal(expectedValid, PasswordSecurity.ValidateNewPassword(candidate, out _));
    }

    [Fact]
    public void InputValidators_EnforceStrictTypePointsScheduleAndGraceBounds()
    {
        // Question type must not silently coerce unknown strings into MCQ (EX-23)
        bool badType = InputValidators.ValidateQuestionInput(
            "Valid question?", "ESSAY", 5, ["A", "B", "C", "D"], 1,
            out _, out _, out _, out string typeErr);
        Assert.False(badType);
        Assert.Contains("MCQ", typeErr, StringComparison.OrdinalIgnoreCase);

        // Points > 100 rejected (EX-15)
        bool badPoints = InputValidators.ValidateQuestionInput(
            "Valid question?", "TF", 150, ["True", "False"], 1,
            out _, out _, out _, out _);
        Assert.False(badPoints);

        // Exam window shorter than duration rejected (EX-13)
        var t0 = new DateTime(2026, 12, 25, 10, 0, 0);
        Assert.False(InputValidators.ValidateExamSchedule(t0, t0.AddMinutes(30), 60, "Normal", out _, out _));
        Assert.True(InputValidators.ValidateExamSchedule(t0, t0.AddMinutes(90), 60, "Corrective", out string normType, out _));
        Assert.Equal("Corrective", normType);

        // Grace minutes clamped to 0..60 (EX-12)
        Assert.Equal(5, InputValidators.ClampGraceMinutes(0));
        Assert.Equal(60, InputValidators.ClampGraceMinutes(999));
        Assert.Equal(5, InputValidators.ClampGraceMinutes(5));
    }

    // ==================== 3. SQL ERROR TRANSLATOR ZERO-LEAK GUARANTEES (SEC-13) ====================
    [Theory]
    [InlineData(2601, "Cannot insert duplicate key row")]
    [InlineData(2627, "Violation of UNIQUE KEY constraint")]
    [InlineData(547, "The DELETE statement conflicted with the REFERENCE constraint")]
    [InlineData(1205, "Transaction was deadlocked on lock resources")]
    [InlineData(2628, "String or binary data would be truncated")]
    [InlineData(-2, "Execution Timeout Expired")]
    [InlineData(4060, "Cannot open database db87568")]
    [InlineData(18456, "Login failed for user sa")]
    [InlineData(9999, "Internal SQL Server stack trace")]
    public void SqlErrorTranslator_NeverLeaksConfigKeysServerNamesOrDatabaseInternals(int code, string raw)
    {
        string translated = SqlErrorTranslator.Translate(code, raw);

        Assert.DoesNotContain("ConnectionStrings", translated, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("appsettings", translated, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SQL Server", translated, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("db87568", translated, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("database", translated, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SqlErrorTranslator_HumanizesParameterAndColumnIdentifiersInDomainErrors()
    {
        string msg = SqlErrorTranslator.Translate(52110, "Set @SwitchCorrect = 1 before Start_Date on [CRUD].[SP_Choice_Update].");

        Assert.DoesNotContain("@SwitchCorrect", msg, StringComparison.Ordinal);
        Assert.DoesNotContain("Start_Date", msg, StringComparison.Ordinal);
        Assert.DoesNotContain("SP_Choice_Update", msg, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Start Date", msg, StringComparison.Ordinal);
    }

    // ==================== 4. TIMER, PERSONAL DEADLINES & ANALYTICS BOUNDARIES (EX-08, EX-11, EX-17, TST-05) ====================
    [Fact]
    public void ExamTimerCalculator_ComputesPersonalDeadlineSubmissionCutoffAndRemainingSeconds()
    {
        var start = new DateTime(2026, 12, 25, 10, 0, 0);
        var windowEnd = new DateTime(2026, 12, 25, 12, 0, 0);

        // 30-min exam started at 10:00 inside 10:00-12:00 window -> personal deadline 10:30, grace cutoff 10:35
        Assert.Equal(start.AddMinutes(30), ExamTimerCalculator.ComputePersonalDeadline(start, 30, windowEnd));
        Assert.Equal(start.AddMinutes(35), ExamTimerCalculator.ComputeSubmissionCutoff(start, 30, windowEnd, 5));
        Assert.False(ExamTimerCalculator.IsAttemptExpired(start.AddMinutes(34), start, null, 30, windowEnd, 5));
        Assert.True(ExamTimerCalculator.IsAttemptExpired(start.AddMinutes(36), start, null, 30, windowEnd, 5));

        // Started at 11:58 inside 10:00-12:00 window -> capped at windowEnd (12:00), no grace beyond windowEnd
        var lateStart = new DateTime(2026, 12, 25, 11, 58, 0);
        Assert.Equal(windowEnd, ExamTimerCalculator.ComputePersonalDeadline(lateStart, 30, windowEnd));
        Assert.Equal(windowEnd, ExamTimerCalculator.ComputeSubmissionCutoff(lateStart, 30, windowEnd, 5));

        // SQL rejects answers after windowEnd, so a window-capped attempt must auto-submit before it
        Assert.Equal(start.AddMinutes(30), ExamTimerCalculator.ComputeAutoSubmitDeadline(start, 30, windowEnd));
        Assert.Equal(windowEnd.AddSeconds(-15), ExamTimerCalculator.ComputeAutoSubmitDeadline(lateStart, 30, windowEnd));
        Assert.Equal(windowEnd.AddSeconds(-15), ExamTimerCalculator.ComputeAutoSubmitDeadline(start, 120, windowEnd));

        Assert.Equal(121, ExamTimerCalculator.CalculateRemainingSeconds(start, start.AddSeconds(120.2)));
        Assert.Equal(0, ExamTimerCalculator.CalculateRemainingSeconds(start, start.AddSeconds(-5)));
    }

    [Theory]
    [InlineData("upcoming", null, 9, true)]
    [InlineData("upcoming", null, 10, false)]
    [InlineData("active", null, 10, true)]
    [InlineData("active", null, 12, true)]
    [InlineData("completed", null, 12, false)]
    [InlineData("completed", null, 13, true)]
    [InlineData(null, " sql ", 11, true)]
    [InlineData("all", "42", 11, true)]
    [InlineData("active", "java", 11, false)]
    public void ExamDto_MatchesFilter_ByWindowStateAndSearchTerm(string? state, string? search, int hour, bool expected)
    {
        var day = new DateTime(2026, 12, 25);
        var exam = new ExamDto { ExamID = 42, CourseName = "SQL Basics", Start_Date = day.AddHours(10), End_Date = day.AddHours(12) };

        Assert.Equal(expected, exam.MatchesFilter(state, search, day.AddHours(hour)));
    }

    [Theory]
    [InlineData(-1, false, ExamState.Active)]
    [InlineData(0, false, ExamState.Active)] // exactly at End_Date the window is still open
    [InlineData(1, true, ExamState.Completed)]
    public void GradeRelease_HappensOnlyAfterTheWindowCloses(int secondsFromEnd, bool released, ExamState expected)
    {
        var end = new DateTime(2026, 12, 25, 12, 0, 0);
        var now = end.AddSeconds(secondsFromEnd);
        var attempt = new StudentExamDto { ExamWindowStart = end.AddHours(-2), ExamWindowEnd = end, SubmitTime = end.AddHours(-1) };

        Assert.Equal(released, attempt.IsGradeReleased(now));
        Assert.Equal(expected, new ExamDto { Start_Date = end.AddHours(-2), End_Date = end }.GetState(now));
        attempt.SubmitTime = null;
        Assert.False(attempt.IsGradeReleased(now));
    }

    [Theory]
    [InlineData(9, null, false, AttemptState.Upcoming)]
    [InlineData(10, null, false, AttemptState.Open)]
    [InlineData(11, 10, false, AttemptState.Expired)] // 30 minutes plus grace already used
    [InlineData(13, null, false, AttemptState.Expired)]
    [InlineData(11, 10, true, AttemptState.Submitted)]
    public void StudentExamDto_GetState(int hour, int? startedHour, bool submitted, AttemptState expected)
    {
        var day = new DateTime(2026, 12, 25);
        var attempt = new StudentExamDto
        {
            ExamWindowStart = day.AddHours(10),
            ExamWindowEnd = day.AddHours(12),
            ExamDurationMinutes = 30,
            StartTime = startedHour is int h ? day.AddHours(h) : null,
            SubmitTime = submitted ? day.AddHours(10.25) : null
        };

        Assert.Equal(expected, attempt.GetState(day.AddHours(hour)));
    }

    [Fact]
    public void ExamAnalyticsCalculator_VerifiesExactBucketBoundariesAbsentSeparationAndZeroAnswerQuestions()
    {
        var t0 = new DateTime(2026, 12, 25, 10, 0, 0);
        var roster = new List<StudentExamDto>
        {
            new() { StudentID = 1, StartTime = t0, SubmitTime = t0.AddMinutes(10), Grade = 85.00m }, // Excellent
            new() { StudentID = 2, StartTime = t0, SubmitTime = t0.AddMinutes(10), Grade = 84.99m }, // VeryGood
            new() { StudentID = 3, StartTime = t0, SubmitTime = t0.AddMinutes(10), Grade = 75.00m }, // VeryGood
            new() { StudentID = 4, StartTime = t0, SubmitTime = t0.AddMinutes(10), Grade = 74.99m }, // Good
            new() { StudentID = 5, StartTime = t0, SubmitTime = t0.AddMinutes(10), Grade = 65.00m }, // Good
            new() { StudentID = 6, StartTime = t0, SubmitTime = t0.AddMinutes(10), Grade = 64.99m }, // Pass
            new() { StudentID = 7, StartTime = t0, SubmitTime = t0.AddMinutes(10), Grade = 60.00m }, // Pass
            new() { StudentID = 8, StartTime = t0, SubmitTime = t0.AddMinutes(10), Grade = 59.99m }, // Fail
            // Absent student closed at 0 without StartTime must NOT inflate StartedCount (EX-17)
            new() { StudentID = 9, StartTime = null, SubmitTime = t0.AddMinutes(60), Grade = 0.00m },
            new() { StudentID = 10, StartTime = null, SubmitTime = null, Grade = null }
        };

        var examQuestions = new List<ExamQuestionDto>
        {
            new() { QuestionID = 100, QuestionText = "Answered Question", QuestionType = "MCQ", QuestionPoints = 5 },
            new() { QuestionID = 200, QuestionText = "Skipped Hard Question", QuestionType = "MCQ", QuestionPoints = 5 }
        };

        var details = new List<StudentAnswerDetailDto>
        {
            new() { QuestionID = 100, QuestionText = "Answered Question", QuestionType = "MCQ", QuestionPoints = 5, IsCorrect = true }
        };

        var stats = ExamAnalyticsCalculator.Calculate(roster, details, examQuestions);

        Assert.Equal(10, stats.TotalRegistered);
        Assert.Equal(8, stats.StartedCount);
        Assert.Equal(1, stats.AbsentClosedCount);
        Assert.Equal(80.0m, stats.AttendanceRate);
        Assert.Equal(9, stats.GradedCount);
        Assert.Equal(7, stats.PassedCount);
        Assert.Equal(2, stats.FailedCount);
        Assert.Equal(1, stats.ExcellentCount);
        Assert.Equal(2, stats.VeryGoodCount);
        Assert.Equal(2, stats.GoodCount);
        Assert.Equal(2, stats.PassCount);
        Assert.Equal(2, stats.FailCount);

        // Unanswered question #200 must appear at 0% accuracy rather than disappearing (EX-17)
        Assert.Equal(2, stats.QuestionStats.Count);
        Assert.Equal(200, stats.QuestionStats[0].QuestionID);
        Assert.Equal(0m, stats.QuestionStats[0].AccuracyPercent);
        Assert.Equal(9, stats.QuestionStats[0].UnansweredResponses);

        // Pre-close answers where IsCorrect == null must never leak question stats
        var preClose = ExamAnalyticsCalculator.Calculate(
            roster,
            [new StudentAnswerDetailDto { QuestionID = 100, IsCorrect = null }]);
        Assert.Empty(preClose.QuestionStats);
    }

    // ==================== 5. CSV PARSER & FORMULA-INJECTION DEFENSE (EX-16, SEC-09) ====================
    [Fact]
    public void QuestionCsvParser_HandlesUtf8BomMultilineQuotesAndRejectsShiftedColumnsOrExtraTfChoices()
    {
        string bomAndMultiline =
            "\uFEFFType,Points,QuestionText,Choice1,Choice2,Choice3,Choice4,CorrectChoiceNo\r\n" +
            "MCQ,10,\"Line 1 of question\r\nLine 2 with \"\"quoted\"\" identifier\",A,B,C,D,3\r\n" +
            "TF,5,\"Valid True/False\",True,False,,,1\r\n" +
            "MCQ,5,Unquoted,comma,shifts,columns,A,B,C,2\r\n" +
            "TF,5,\"TF with extra choices\",True,False,Extra,,1\r\n";

        var result = QuestionCsvParser.Parse(bomAndMultiline);

        Assert.Equal(2, result.ValidRows.Count);
        Assert.Contains("Line 2 with \"quoted\" identifier", result.ValidRows[0].QuestionText, StringComparison.Ordinal);
        Assert.Equal(2, result.Errors.Count);
        Assert.Contains(result.Errors, e => e.Contains("Expected exactly 8 columns", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Errors, e => e.Contains("TF questions must have exactly 2 choices", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("=CMD|' /C calc'!A0", "\"'=CMD|' /C calc'!A0\"")]
    [InlineData("+1+1", "\"'+1+1\"")]
    [InlineData("-2+5", "\"'-2+5\"")]
    [InlineData("@SUM(A1:A5)", "\"'@SUM(A1:A5)\"")]
    [InlineData("  =HYPERLINK(\"evil\")", "\"'  =HYPERLINK(\"\"evil\"\")\"")]
    [InlineData("Normal Student Name", "\"Normal Student Name\"")]
    public void CsvFormatter_NeutralizesFormulaInjectionAndEscapesQuotes(string input, string expected)
    {
        Assert.Equal(expected, CsvFormatter.Cell(input));
    }

    [Fact]
    public void AnswerSheetCsv_ShowsCorrectAnswerAndScoreOnlyWhenReleased()
    {
        string csv = CsvFormatter.AnswerSheet(
        [
            new() { QuestionID = 1, QuestionText = "Q1", QuestionPoints = 5, ChoiceNo = 2, SelectedChoiceText = "B", CorrectChoiceText = "A", IsCorrect = false, EarnedPoints = 0 },
            new() { QuestionID = 2, QuestionText = "Q2", QuestionPoints = 3, CorrectChoiceText = "True", IsCorrect = false, EarnedPoints = 0 },
            new() { QuestionID = 3, QuestionText = "Q3", QuestionPoints = 4, ChoiceNo = 1, SelectedChoiceText = "A" }
        ]);

        Assert.Equal(
            [
                "QuestionID,Question,ChosenAnswer,CorrectAnswer,Score,Points,Result",
                "1,\"Q1\",\"B\",\"A\",0,5,\"Incorrect\"",
                "2,\"Q2\",\"\",\"True\",0,3,\"Not answered\"",
                "3,\"Q3\",\"A\",\"\",,4,\"After the exam closes\""
            ],
            csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
    }

    // ==================== 6. UI HYGIENE, TOPBAR & ACCESSIBILITY REGRESSION GUARD ====================
    [Fact]
    public void AllRazorViews_ContainZeroTechnicalJargonLeaksNoTopbarPasswordAndAllLabelsLinked()
    {
        string webRoot = FindWebProjectDirectory();
        var viewFiles = Directory.GetFiles(webRoot, "*.cshtml", SearchOption.AllDirectories);
        Assert.NotEmpty(viewFiles);

        string[] forbiddenPatterns =
        [
            @"SP_[A-Za-z0-9_]+",
            @"\[Report\]",
            @"\[CRUD\]",
            @"\[dbo\]",
            @"\bSSRS\b",
            @"SQL\s+Server",
            @"\bdatabase\b",
            @"appsettings",
            @"ConnectionStrings",
            @"<code>IsCorrect",
            @"<code>EarnedPoints",
            @"Server\s+Time:",
            @"this\.form\.submit"
        ];

        foreach (string file in viewFiles)
        {
            string content = File.ReadAllText(file);
            string relPath = Path.GetRelativePath(webRoot, file);

            foreach (string pattern in forbiddenPatterns)
            {
                Assert.False(
                    Regex.IsMatch(content, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                    $"Forbidden technical leak or anti-pattern '{pattern}' found in view '{relPath}'.");
            }

            // Every .form-label must have either for="..." or asp-for="..."
            var unlinkedLabels = Regex.Matches(content, @"<label\s+class=""form-label""\s*>");
            Assert.True(
                unlinkedLabels.Count == 0,
                $"View '{relPath}' has {unlinkedLabels.Count} unlinked <label class=\"form-label\"> element(s) missing 'for' or 'asp-for'.");
        }

        // Screenshot 2 regression check: _Layout.cshtml must NEVER contain a ChangePassword link in topbar
        string layoutContent = File.ReadAllText(Path.Combine(webRoot, "Views", "Shared", "_Layout.cshtml"));
        Assert.DoesNotContain("ChangePassword", layoutContent, StringComparison.OrdinalIgnoreCase);
    }

    // ==================== 7. SESSION REVOCATION, HYDRATION & WEB INTEGRATION (TST-02) ====================
    [Fact]
    public void HydrateStudentExams_PopulatesExamWindowCourseAndStudentFieldsWhenSelectProcOmitsJoins()
    {
        var rawRows = new List<StudentExamDto>
        {
            new() { StudentID = 1, ExamID = 2, StartTime = new DateTime(2026, 12, 20, 15, 0, 0), SubmitTime = null, Grade = null }
        };

        var exams = new Dictionary<int, ExamDto>
        {
            [2] = new ExamDto
            {
                ExamID = 2,
                CourseID = 7,
                CourseName = "C# Programming",
                Type = "Normal",
                Start_Date = new DateTime(2026, 12, 20, 14, 48, 0),
                End_Date = new DateTime(2026, 12, 27, 15, 48, 0),
                Duration = 45
            }
        };

        var students = new Dictionary<int, StudentDto>
        {
            [1] = new StudentDto { StudentID = 1, FullName = "Ahmed Hassan", Status = "Active" }
        };

        ExamRepository.HydrateStudentExams(rawRows, exams, students);

        Assert.Equal(7, rawRows[0].CourseID);
        Assert.Equal("C# Programming", rawRows[0].CourseName);
        Assert.Equal("Normal", rawRows[0].ExamType);
        Assert.Equal(new DateTime(2026, 12, 20, 14, 48, 0), rawRows[0].ExamWindowStart);
        Assert.Equal(new DateTime(2026, 12, 27, 15, 48, 0), rawRows[0].ExamWindowEnd);
        Assert.Equal(45, rawRows[0].ExamDurationMinutes);
        Assert.Equal("Ahmed Hassan", rawRows[0].StudentName);
        Assert.Equal("Active", rawRows[0].StudentStatus);
    }

    [Fact]
    public void SessionStamp_IsCachedUntilRevokedAndChangesWithPasswordHash()
    {
        var store = new SessionRevocationStore();
        long version = store.GetVersion(AppRoles.Student, 42);
        store.CacheStamp(AppRoles.Student, 42, "stamp", version);

        Assert.True(store.TryGetStamp(AppRoles.Student, 42, out string? stamp));
        Assert.Equal("stamp", stamp);
        Assert.False(store.TryGetStamp(AppRoles.Instructor, 42, out _));

        store.Revoke(AppRoles.Student, 42);
        Assert.False(store.TryGetStamp(AppRoles.Student, 42, out _));

        // A request that read the old stamp before the revoke caches it late: it must not count
        store.CacheStamp(AppRoles.Student, 42, "stamp", version);
        Assert.False(store.TryGetStamp(AppRoles.Student, 42, out _));

        store.CacheStamp(AppRoles.Student, 42, "new", store.GetVersion(AppRoles.Student, 42));
        Assert.True(store.TryGetStamp(AppRoles.Student, 42, out stamp));
        Assert.Equal("new", stamp);

        Assert.Null(PasswordSecurity.ComputeSessionStamp(""));
        Assert.Equal(PasswordSecurity.ComputeSessionStamp("hash-a"), PasswordSecurity.ComputeSessionStamp("hash-a"));
        Assert.NotEqual(PasswordSecurity.ComputeSessionStamp("hash-a"), PasswordSecurity.ComputeSessionStamp("hash-b"));
    }

    private static string FindWebProjectDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ITIExamSystem.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "ITIExamSystem.Web");
    }

    [Theory]
    [InlineData(0, 1, 1, 1, 0)]
    [InlineData(50, 1, 1, 1, 50)]
    [InlineData(51, 2, 2, 2, 1)]
    [InlineData(120, 99, 3, 3, 20)]
    [InlineData(120, -4, 1, 3, 50)]
    public void Paging_Slice_ClampsPageAndReturnsItsRows(int total, int requested, int page, int pages, int rows)
    {
        var (items, info) = Paging.Slice(Enumerable.Range(1, total).ToList(), requested);

        Assert.Equal((page, pages, total), (info.Page, info.TotalPages, info.TotalCount));
        Assert.Equal(rows, items.Count);
        if (rows > 0)
            Assert.Equal((page - 1) * Paging.PageSize + 1, items[0]);
    }

    [Fact]
    public void InStudentOrder_PutsOpenFirst_ThenNearestUpcoming_ThenLatestFinished()
    {
        var now = new DateTime(2026, 6, 1, 12, 0, 0);
        StudentExamDto Exam(int id, int startHours, int endHours, bool submitted = false) => new()
        {
            ExamID = id,
            ExamDurationMinutes = 60,
            ExamWindowStart = now.AddHours(startHours),
            ExamWindowEnd = now.AddHours(endHours),
            SubmitTime = submitted ? now.AddHours(startHours) : null
        };

        var ordered = StudentExamDto.InStudentOrder(
            [Exam(1, -90, -80), Exam(2, 40, 42), Exam(3, -1, 5), Exam(4, 10, 12), Exam(5, -30, -20, submitted: true), Exam(6, -1, 2)], now);

        Assert.Equal([6, 3, 4, 2, 5, 1], ordered.Select(e => e.ExamID));
    }

    [Theory]
    [InlineData("Mona Ibrahim", "MI")]
    [InlineData("  omar  ben ali ", "OA")]
    [InlineData("Heba", "H")]
    [InlineData("", "?")]
    [InlineData(null, "?")]
    public void Icons_Initials_NeverFailsOnShortOrEmptyNames(string? name, string expected) =>
        Assert.Equal(expected, ITIExamSystem.Web.Icons.Initials(name));
}
