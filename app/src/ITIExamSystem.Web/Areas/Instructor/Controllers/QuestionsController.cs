using System.Globalization;
using System.Text;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace ITIExamSystem.Web.Areas.Instructor.Controllers;

public sealed class QuestionsController(
    AcademicRepository academicRepo,
    ExamRepository examRepo) : InstructorAreaControllerBase(academicRepo)
{
    [HttpGet]
    public async Task<IActionResult> Index(
        int? courseId = null,
        string? type = null,
        string? q = null,
        int? cloneId = null,
        int pageNo = 1)
    {
        try
        {
            var courses = await GetMyAssignedCoursesAsync();
            int? selected = courseId ?? courses.FirstOrDefault()?.CourseID;

            QuestionDto? cloneSource = null;
            IReadOnlyList<ChoiceDto> cloneChoices = [];
            if (cloneId.HasValue)
            {
                var src = (await examRepo.GetQuestionsAsync(questionId: cloneId.Value)).FirstOrDefault();
                if (src is not null && courses.Any(c => c.CourseID == src.CourseID))
                {
                    cloneSource = src;
                    cloneChoices = (await examRepo.GetChoicesAsync(questionId: src.QuestionID)).OrderBy(c => c.ChoiceNo).ToList();
                    selected = src.CourseID;
                }
            }

            IReadOnlyList<QuestionDto> questions = [];
            PageInfo pageInfo = new();
            Dictionary<int, IReadOnlyList<ChoiceDto>> choicesMap = [];

            if (selected.HasValue && courses.Any(c => c.CourseID == selected.Value))
            {
                var rawQuestionsTask = examRepo.GetQuestionsAsync(null, selected.Value, type);
                var courseChoicesTask = examRepo.GetChoicesByCourseAsync(selected.Value);
                await Task.WhenAll(rawQuestionsTask, courseChoicesTask);

                string term = (q ?? "").Trim();
                (questions, pageInfo) = Paging.Slice((await rawQuestionsTask).Where(item =>
                    string.IsNullOrEmpty(term) ||
                        (item.QuestionText ?? "").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        item.QuestionID.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.OrdinalIgnoreCase))
                    .ToList(), pageNo);

                if (questions.Count > 0)
                {
                    var qIds = questions.Select(x => x.QuestionID).ToHashSet();
                    choicesMap = (await courseChoicesTask)
                        .Where(c => qIds.Contains(c.QuestionID))
                        .GroupBy(c => c.QuestionID)
                        .ToDictionary(
                            g => g.Key,
                            g => (IReadOnlyList<ChoiceDto>)g.OrderBy(x => x.ChoiceNo).ToList());
                }
            }

            return View(new QuestionBankViewModel
            {
                AssignedCourses = courses,
                SelectedCourseId = selected,
                SelectedType = type,
                SearchQuery = q,
                Questions = questions,
                Page = pageInfo,
                ChoicesByQuestion = choicesMap,
                CloneSource = cloneSource,
                CloneChoices = cloneChoices
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Instructor.Questions");
            return View(new QuestionBankViewModel());
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        int courseId,
        string text,
        string type,
        int points,
        List<string> choiceTexts,
        int correctChoiceNo)
    {
        if (!await IsAssignedToCourseAsync(courseId))
            return RedirectToAction(nameof(Index));

        if (!InputValidators.ValidateQuestionInput(
            text,
            type,
            points,
            choiceTexts,
            correctChoiceNo,
            out string normalizedType,
            out string cleanedText,
            out var choices,
            out string validationError))
        {
            TempData["Error"] = validationError;
            return RedirectToAction(nameof(Index), new { courseId });
        }

        await ExecuteSafeAsync(
            () => examRepo.CreateQuestionWithChoicesAsync(courseId, cleanedText, normalizedType, points, choices),
            "Question and choices saved to question bank.");

        return RedirectToAction(nameof(Index), new { courseId, type = normalizedType });
    }

    [HttpGet]
    public IActionResult DownloadCsvTemplate() =>
        CsvFile(QuestionCsvParser.SampleTemplateCsv, "ITI_Questions_Template.csv");

    [HttpPost]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<IActionResult> ImportCsv(int courseId, IFormFile? csvFile, string? csvText)
    {
        if (!await IsAssignedToCourseAsync(courseId))
            return RedirectToAction(nameof(Index));

        string? content = csvText;
        if (csvFile is not null && csvFile.Length > 0)
        {
            if (csvFile.Length > QuestionCsvParser.MaxImportFileBytes)
            {
                TempData["Error"] = "CSV file size cannot exceed 1 MB.";
                return RedirectToAction(nameof(Index), new { courseId });
            }

            string ext = Path.GetExtension(csvFile.FileName ?? "");
            if (!ext.Equals(".csv", StringComparison.OrdinalIgnoreCase) &&
                !ext.Equals(".txt", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Only .csv files are accepted for bulk question import.";
                return RedirectToAction(nameof(Index), new { courseId });
            }

            using var reader = new StreamReader(csvFile.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            content = await reader.ReadToEndAsync();
        }
        else if (content is not null && Encoding.UTF8.GetByteCount(content) > QuestionCsvParser.MaxImportFileBytes)
        {
            TempData["Error"] = "Pasted CSV content cannot exceed 1 MB.";
            return RedirectToAction(nameof(Index), new { courseId });
        }

        var parsed = QuestionCsvParser.Parse(content);
        int imported = 0;
        var rowErrors = new List<string>(parsed.Errors);

        foreach (var row in parsed.ValidRows)
        {
            try
            {
                await examRepo.CreateQuestionWithChoicesAsync(courseId, row.QuestionText, row.Type, row.Points, row.Choices);
                imported++;
            }
            catch (SqlException ex)
            {
                rowErrors.Add($"Line {row.LineNumber}: {SqlErrorTranslator.Translate(ex)}");
            }
        }

        if (imported > 0)
        {
            LogAudit("BulkQuestionsImported", $"CourseID={courseId}, Imported={imported}, Skipped={rowErrors.Count}");
            TempData["Success"] = $"Imported {imported} question(s) into the course bank.";
        }

        if (rowErrors.Count > 0)
        {
            string preview = string.Join(" | ", rowErrors.Take(8));
            string suffix = rowErrors.Count > 8 ? $" (+{rowErrors.Count - 8} more)" : "";
            TempData["Error"] = $"Skipped {rowErrors.Count} issue(s): {preview}{suffix}";
        }

        return RedirectToAction(nameof(Index), new { courseId });
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        try
        {
            var question = (await examRepo.GetQuestionsAsync(questionId: id)).FirstOrDefault();
            if (question is null)
            {
                TempData["Error"] = "Question not found.";
                return RedirectToAction(nameof(Index));
            }

            if (!await IsAssignedToCourseAsync(question.CourseID))
                return RedirectToAction(nameof(Index));

            var choices = await examRepo.GetChoicesAsync(questionId: id);
            var courses = await GetMyAssignedCoursesAsync();

            return View(new QuestionEditViewModel
            {
                Question = question,
                Choices = choices.OrderBy(c => c.ChoiceNo).ToList(),
                AssignedCourses = courses
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Instructor.Questions.Edit");
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost]
    public async Task<IActionResult> Edit(
        int questionId,
        int courseId,
        string text,
        int points,
        List<int> choiceNos,
        List<string> choiceTexts,
        int correctChoiceNo)
    {
        var existing = (await examRepo.GetQuestionsAsync(questionId: questionId)).FirstOrDefault();
        if (existing is null)
        {
            TempData["Error"] = "Question not found.";
            return RedirectToAction(nameof(Index));
        }

        if (!await IsAssignedToCourseAsync(existing.CourseID) || !await IsAssignedToCourseAsync(courseId))
            return RedirectToAction(nameof(Index));

        int expectedChoices = string.Equals(existing.Type, "TF", StringComparison.OrdinalIgnoreCase) ? 2 : 4;
        if (choiceNos is null ||
            choiceTexts is null ||
            choiceNos.Count != expectedChoices ||
            choiceTexts.Count != expectedChoices ||
            !choiceNos.OrderBy(x => x).SequenceEqual(Enumerable.Range(1, expectedChoices)))
        {
            TempData["Error"] = $"Choice numbers must be sequential (1..{expectedChoices}).";
            return RedirectToAction(nameof(Edit), new { id = questionId });
        }

        // Order texts by ChoiceNo before validation
        var orderedTexts = choiceNos
            .Zip(choiceTexts, (no, txt) => (no, txt))
            .OrderBy(pair => pair.no)
            .Select(pair => pair.txt)
            .ToList();

        if (!InputValidators.ValidateQuestionInput(
            text,
            existing.Type,
            points,
            orderedTexts,
            correctChoiceNo,
            out _,
            out string cleanedText,
            out var validatedChoices,
            out string validationError))
        {
            TempData["Error"] = validationError;
            return RedirectToAction(nameof(Edit), new { id = questionId });
        }

        bool ok = await ExecuteSafeAsync(
            () => examRepo.UpdateQuestionWithChoicesAsync(questionId, courseId, cleanedText, points, validatedChoices, correctChoiceNo),
            "Question and choices updated atomically.");

        return ok
            ? RedirectToAction(nameof(Index), new { courseId })
            : RedirectToAction(nameof(Edit), new { id = questionId });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int questionId, int? courseId = null)
    {
        var existing = (await examRepo.GetQuestionsAsync(questionId: questionId)).FirstOrDefault();
        if (existing is null)
        {
            TempData["Error"] = "Question not found.";
            return RedirectToAction(nameof(Index), new { courseId });
        }

        if (!await IsAssignedToCourseAsync(existing.CourseID))
            return RedirectToAction(nameof(Index), new { courseId });

        await ExecuteSafeAsync(() => examRepo.DeleteQuestionAsync(questionId), "Question deleted.");
        return RedirectToAction(nameof(Index), new { courseId = courseId ?? existing.CourseID });
    }
}
