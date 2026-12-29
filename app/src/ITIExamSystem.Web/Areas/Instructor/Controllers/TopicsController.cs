using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Instructor.Controllers;

public sealed class TopicsController(AcademicRepository academicRepo) : InstructorAreaControllerBase(academicRepo)
{
    [HttpGet]
    public async Task<IActionResult> Index(int? courseId = null)
    {
        try
        {
            var courses = await GetMyAssignedCoursesAsync();
            int? selected = courseId ?? courses.FirstOrDefault()?.CourseID;
            IReadOnlyList<TopicDto> topics = [];

            if (selected.HasValue && courses.Any(c => c.CourseID == selected.Value))
                topics = await AcademicRepo.GetTopicsAsync(null, selected.Value);

            return View(new InstructorTopicsViewModel
            {
                AssignedCourses = courses,
                SelectedCourseId = selected,
                Topics = topics
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Instructor.Topics");
            return View(new InstructorTopicsViewModel());
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(int courseId, string name)
    {
        if (!await IsAssignedToCourseAsync(courseId))
            return RedirectToAction(nameof(Index));

        if (!InputValidators.ValidateTopicTitle(name, out string cleanName, out string error))
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index), new { courseId });
        }

        await ExecuteSafeAsync(() => AcademicRepo.CreateTopicAsync(cleanName, courseId), "Topic added successfully.");
        return RedirectToAction(nameof(Index), new { courseId });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int topicId, int courseId, string name)
    {
        // SEC-01 fix: Load actual topic from DB and verify ownership of BOTH current and target CourseID
        var existingTopic = (await AcademicRepo.GetTopicsAsync(topicId: topicId)).FirstOrDefault();
        if (existingTopic is null)
        {
            TempData["Error"] = "Topic not found.";
            return RedirectToAction(nameof(Index));
        }

        if (!await IsAssignedToCourseAsync(existingTopic.CourseID) || !await IsAssignedToCourseAsync(courseId))
            return RedirectToAction(nameof(Index));

        if (!InputValidators.ValidateTopicTitle(name, out string cleanName, out string error))
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index), new { courseId = existingTopic.CourseID });
        }

        await ExecuteSafeAsync(() => AcademicRepo.UpdateTopicAsync(topicId, cleanName, courseId), "Topic updated successfully.");
        return RedirectToAction(nameof(Index), new { courseId });
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int topicId)
    {
        // SEC-01 fix: Verify ownership of the topic's true CourseID from DB rather than trusting form-posted courseId
        var existingTopic = (await AcademicRepo.GetTopicsAsync(topicId: topicId)).FirstOrDefault();
        if (existingTopic is null)
        {
            TempData["Error"] = "Topic not found.";
            return RedirectToAction(nameof(Index));
        }

        if (!await IsAssignedToCourseAsync(existingTopic.CourseID))
            return RedirectToAction(nameof(Index));

        await ExecuteSafeAsync(() => AcademicRepo.DeleteTopicAsync(topicId), "Topic deleted successfully.");
        return RedirectToAction(nameof(Index), new { courseId = existingTopic.CourseID });
    }
}
