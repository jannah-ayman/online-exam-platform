using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Controllers;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Admin.Controllers;

[Area(AppRoles.Admin)]
[Authorize(Policy = AppRoles.Admin)]
public sealed class CoursesController(AcademicRepository academicRepo) : AppControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(string? tab = null, int? courseId = null, string? q = null, int? minHours = null)
    {
        // The course filter only ever applied to topics, so older bookmarked URLs still open the right tab
        bool showTopics = tab == "topics" || (tab is null && courseId.HasValue);
        string term = (q ?? "").Trim();
        try
        {
            var allCourses = await academicRepo.GetCoursesAsync();
            if (!showTopics)
            {
                return View(new CoursesPageViewModel
                {
                    Courses = allCourses.Where(c => Matches(term, c.Name) && (minHours is null || c.Hours >= minHours)).ToList(),
                    SearchQuery = q,
                    MinHours = minHours
                });
            }

            var topics = await academicRepo.GetTopicsAsync(null, courseId);
            return View(new CoursesPageViewModel
            {
                ShowTopics = true,
                Courses = allCourses,
                Topics = topics.Where(t => Matches(term, t.TopicName, t.CourseName)).ToList(),
                SelectedCourseId = courseId,
                SearchQuery = q
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Courses");
            return View(new CoursesPageViewModel { ShowTopics = showTopics });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(string name, int points, int hours)
    {
        string cleanName = (name ?? "").Trim();
        if (cleanName.Length is < 2 or > 100 || points is < 1 or > 1000 || hours is < 1 or > 500)
        {
            TempData["Error"] = "Course name (2–100 chars), points (1–1000), and hours (1–500) must be valid.";
            return RedirectToAction(nameof(Index));
        }

        await ExecuteSafeAsync(() => academicRepo.CreateCourseAsync(cleanName, points, hours), "Course created successfully.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int courseId, string name, int points, int hours)
    {
        string cleanName = (name ?? "").Trim();
        if (courseId <= 0 || cleanName.Length is < 2 or > 100 || points is < 1 or > 1000 || hours is < 1 or > 500)
        {
            TempData["Error"] = "Course name (2–100 chars), points (1–1000), and hours (1–500) must be valid.";
            return RedirectToAction(nameof(Index));
        }

        await ExecuteSafeAsync(() => academicRepo.UpdateCourseAsync(courseId, cleanName, points, hours), "Course updated successfully.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int courseId)
    {
        bool ok = await ExecuteSafeAsync(() => academicRepo.DeleteCourseAsync(courseId), "Course deleted successfully.");
        if (ok) LogAudit("CourseDeleted", $"CourseID={courseId}");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> CreateTopic(string name, int courseId)
    {
        if (!InputValidators.ValidateTopicTitle(name, out string cleanName, out string error))
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index), new { tab = "topics", courseId });
        }

        await ExecuteSafeAsync(() => academicRepo.CreateTopicAsync(cleanName, courseId), "Topic added to course.");
        return RedirectToAction(nameof(Index), new { tab = "topics", courseId });
    }

    [HttpPost]
    public async Task<IActionResult> EditTopic(int topicId, string name, int courseId)
    {
        if (!InputValidators.ValidateTopicTitle(name, out string cleanName, out string error))
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index), new { tab = "topics", courseId });
        }

        await ExecuteSafeAsync(() => academicRepo.UpdateTopicAsync(topicId, cleanName, courseId), "Topic updated successfully.");
        return RedirectToAction(nameof(Index), new { tab = "topics", courseId });
    }

    [HttpPost]
    public async Task<IActionResult> DeleteTopic(int topicId, int? returnCourseId = null)
    {
        await ExecuteSafeAsync(() => academicRepo.DeleteTopicAsync(topicId), "Topic deleted successfully.");
        return RedirectToAction(nameof(Index), new { tab = "topics", courseId = returnCourseId });
    }
}
