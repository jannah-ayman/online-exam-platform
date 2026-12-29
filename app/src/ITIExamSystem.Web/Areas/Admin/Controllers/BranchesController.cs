using ITIExamSystem.Core.Entities;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Controllers;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Areas.Admin.Controllers;

[Area(AppRoles.Admin)]
[Authorize(Policy = AppRoles.Admin)]
public sealed class BranchesController(AcademicRepository academicRepo) : AppControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(string? tab = null, int? branchId = null, int? trackId = null, string? q = null)
    {
        // Branch and track filters only ever applied to the links, so older bookmarked URLs still open the right tab
        bool showLinks = tab == "links" || (tab is null && (branchId.HasValue || trackId.HasValue));
        string term = (q ?? "").Trim();
        try
        {
            var allBranches = await academicRepo.GetBranchesAsync();
            if (!showLinks)
            {
                return View(new BranchesPageViewModel
                {
                    Branches = allBranches.Where(b => Matches(term, b.Name, b.Location)).ToList(),
                    SearchQuery = q
                });
            }

            var links = await academicRepo.GetBranchTracksAsync(branchId, trackId);
            return View(new BranchesPageViewModel
            {
                ShowLinks = true,
                Branches = allBranches,
                Tracks = await academicRepo.GetTracksAsync(),
                BranchTracks = links.Where(l => Matches(term, l.BranchName, l.TrackName, l.BranchLocation)).ToList(),
                FilterBranchId = branchId,
                FilterTrackId = trackId,
                SearchQuery = q
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Branches");
            return View(new BranchesPageViewModel { ShowLinks = showLinks });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(string name, string location)
    {
        string cleanName = (name ?? "").Trim();
        string cleanLoc = (location ?? "").Trim();
        if (cleanName.Length is < 2 or > 100 || cleanLoc.Length is < 2 or > 150)
        {
            TempData["Error"] = "Branch name (2–100 chars) and location (2–150 chars) are required.";
            return RedirectToAction(nameof(Index));
        }

        await ExecuteSafeAsync(() => academicRepo.CreateBranchAsync(cleanName, cleanLoc), "Branch created successfully.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int branchId, string name, string location)
    {
        string cleanName = (name ?? "").Trim();
        string cleanLoc = (location ?? "").Trim();
        if (branchId <= 0 || cleanName.Length is < 2 or > 100 || cleanLoc.Length is < 2 or > 150)
        {
            TempData["Error"] = "Valid branch name (2–100 chars) and location (2–150 chars) are required.";
            return RedirectToAction(nameof(Index));
        }

        await ExecuteSafeAsync(() => academicRepo.UpdateBranchAsync(branchId, cleanName, cleanLoc), "Branch updated successfully.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int branchId)
    {
        bool ok = await ExecuteSafeAsync(() => academicRepo.DeleteBranchAsync(branchId), "Branch deleted successfully.");
        if (ok) LogAudit("BranchDeleted", $"BranchID={branchId}");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> LinkTrack(int branchId, int trackId)
    {
        await ExecuteSafeAsync(() => academicRepo.LinkBranchTrackAsync(branchId, trackId), "Track linked to branch.");
        return RedirectToAction(nameof(Index), new { tab = "links", branchId });
    }

    [HttpPost]
    public async Task<IActionResult> UpdateTrackLink(int oldBranchId, int oldTrackId, int branchId, int trackId)
    {
        await ExecuteSafeAsync(() => academicRepo.UpdateBranchTrackAsync(oldBranchId, oldTrackId, branchId, trackId), "Track link updated.");
        return RedirectToAction(nameof(Index), new { tab = "links", branchId });
    }

    [HttpPost]
    public async Task<IActionResult> UnlinkTrack(int branchId, int trackId)
    {
        await ExecuteSafeAsync(() => academicRepo.UnlinkBranchTrackAsync(branchId, trackId), "Track unlinked from branch.");
        return RedirectToAction(nameof(Index), new { tab = "links", branchId });
    }
}
