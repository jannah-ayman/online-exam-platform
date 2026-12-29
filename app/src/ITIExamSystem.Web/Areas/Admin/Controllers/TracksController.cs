using ITIExamSystem.Core.Entities;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Controllers;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Admin.Controllers;

[Area(AppRoles.Admin)]
[Authorize(Policy = AppRoles.Admin)]
public sealed class TracksController(AcademicRepository academicRepo) : AppControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(string? tab = null, int? trackId = null, int? courseId = null, string? q = null)
    {
        // Track and course filters only ever applied to the curriculum, so older bookmarked URLs still open the right tab
        bool showCurriculum = tab == "curriculum" || (tab is null && (trackId.HasValue || courseId.HasValue));
        string term = (q ?? "").Trim();
        try
        {
            var allTracks = await academicRepo.GetTracksAsync();
            if (!showCurriculum)
            {
                return View(new TracksPageViewModel
                {
                    Tracks = allTracks.Where(t => Matches(term, t.TrackName, t.TrackDescription)).ToList(),
                    SearchQuery = q
                });
            }

            var curriculum = await academicRepo.GetCourseTracksAsync(courseId, trackId);
            return View(new TracksPageViewModel
            {
                ShowCurriculum = true,
                Tracks = allTracks,
                Courses = await academicRepo.GetCoursesAsync(),
                CourseTracks = curriculum.Where(ct => Matches(term, ct.TrackName, ct.CourseName)).ToList(),
                FilterTrackId = trackId,
                FilterCourseId = courseId,
                SearchQuery = q
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Tracks");
            return View(new TracksPageViewModel { ShowCurriculum = showCurriculum });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(string trackName, string? trackDescription)
    {
        string cleanName = (trackName ?? "").Trim();
        string? cleanDesc = trackDescription?.Trim();
        if (cleanName.Length is < 2 or > 100 || (cleanDesc is not null && cleanDesc.Length > 500))
        {
            TempData["Error"] = "Track name must be 2–100 characters and description up to 500 characters.";
            return RedirectToAction(nameof(Index));
        }

        await ExecuteSafeAsync(() => academicRepo.CreateTrackAsync(cleanName, cleanDesc), "Track created successfully.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int trackId, string trackName, string? trackDescription)
    {
        string cleanName = (trackName ?? "").Trim();
        string cleanDesc = (trackDescription ?? "").Trim();
        if (trackId <= 0 || cleanName.Length is < 2 or > 100 || cleanDesc.Length > 500)
        {
            TempData["Error"] = "Track name must be 2–100 characters and description up to 500 characters.";
            return RedirectToAction(nameof(Index));
        }

        await ExecuteSafeAsync(() => academicRepo.UpdateTrackAsync(trackId, cleanName, cleanDesc), "Track updated successfully.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int trackId)
    {
        bool ok = await ExecuteSafeAsync(() => academicRepo.DeleteTrackAsync(trackId), "Track deleted successfully.");
        if (ok) LogAudit("TrackDeleted", $"TrackID={trackId}");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> LinkCourse(int courseId, int trackId)
    {
        await ExecuteSafeAsync(() => academicRepo.LinkCourseTrackAsync(courseId, trackId), "Course added to track curriculum.");
        return RedirectToAction(nameof(Index), new { tab = "curriculum", trackId });
    }

    [HttpPost]
    public async Task<IActionResult> UpdateCourseLink(int oldCourseId, int oldTrackId, int courseId, int trackId)
    {
        await ExecuteSafeAsync(() => academicRepo.UpdateCourseTrackAsync(oldCourseId, oldTrackId, courseId, trackId), "Curriculum updated.");
        return RedirectToAction(nameof(Index), new { tab = "curriculum", trackId });
    }

    [HttpPost]
    public async Task<IActionResult> UnlinkCourse(int courseId, int trackId)
    {
        await ExecuteSafeAsync(() => academicRepo.UnlinkCourseTrackAsync(courseId, trackId), "Course removed from track curriculum.");
        return RedirectToAction(nameof(Index), new { tab = "curriculum", trackId });
    }
}
