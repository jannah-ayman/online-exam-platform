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
public sealed class InstructorsController(
    AcademicRepository academicRepo,
    AuthRepository authRepo,
    SessionRevocationStore sessionStore) : AppControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(
        string? tab = null,
        int? branchId = null,
        int? trackId = null,
        string? gender = null,
        string? q = null,
        int? assignInstructorId = null,
        int pageNo = 1)
    {
        bool showAssignments = tab == "assignments" || (tab is null && assignInstructorId.HasValue);
        string term = (q ?? "").Trim();
        try
        {
            var branchesTask = academicRepo.GetBranchesAsync();
            var tracksTask = academicRepo.GetTracksAsync();
            var branchTracksTask = academicRepo.GetBranchTracksAsync();

            if (!showAssignments)
            {
                var instructorsTask = academicRepo.GetInstructorsAsync(null, branchId, trackId);
                await Task.WhenAll(branchesTask, tracksTask, branchTracksTask, instructorsTask);

                return View(new InstructorsPageViewModel
                {
                    Instructors = (await instructorsTask).Where(i =>
                        (string.IsNullOrWhiteSpace(gender) || string.Equals(i.Gender, gender, StringComparison.OrdinalIgnoreCase)) &&
                        Matches(term, i.FullName, i.Email, i.Phone)).ToList(),
                    Branches = await branchesTask,
                    Tracks = await tracksTask,
                    BranchTracks = await branchTracksTask,
                    FilterBranchId = branchId,
                    FilterTrackId = trackId,
                    FilterGender = gender,
                    SearchQuery = q
                });
            }

            var allInstructorsTask = academicRepo.GetInstructorsAsync();
            var assignmentsTask = academicRepo.GetInstructorCoursesAsync(branchId, trackId, assignInstructorId);
            var courseTracksTask = academicRepo.GetCourseTracksAsync();
            var coursesTask = academicRepo.GetCoursesAsync();
            await Task.WhenAll(branchesTask, tracksTask, branchTracksTask, allInstructorsTask, assignmentsTask, courseTracksTask, coursesTask);

            var matches = (await assignmentsTask)
                .Where(a => Matches(term, a.InstructorName, a.CourseName, a.BranchName, a.TrackName))
                .ToList();
            var (pageRows, pageInfo) = Paging.Slice(matches, pageNo);

            return View(new InstructorsPageViewModel
            {
                ShowAssignments = true,
                Instructors = await allInstructorsTask,
                Assignments = pageRows,
                Page = pageInfo,
                Branches = await branchesTask,
                Tracks = await tracksTask,
                BranchTracks = await branchTracksTask,
                CourseTracks = await courseTracksTask,
                Courses = await coursesTask,
                FilterBranchId = branchId,
                FilterTrackId = trackId,
                FilterAssignmentInstructorId = assignInstructorId,
                SearchQuery = q
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Instructors");
            return View(new InstructorsPageViewModel { ShowAssignments = showAssignments });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(string firstName, string lastName, string email, string password, string phone, int branchId, int trackId, string? gender)
    {
        if (!InputValidators.ValidatePersonName(firstName, "First name", out string cleanFirst, out string err) ||
            !InputValidators.ValidatePersonName(lastName, "Last name", out string cleanLast, out err) ||
            !InputValidators.ValidateEmail(email, out string cleanEmail, out err) ||
            !PasswordSecurity.ValidateNewPassword(password, out err) ||
            !InputValidators.ValidatePhone(phone, out string cleanPhone, out err) ||
            !InputValidators.ValidateGender(gender, out string? cleanGender, out err))
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Index));
        }

        if (await authRepo.IsEmailInUseCrossRoleAsync(cleanEmail))
        {
            TempData["Error"] = "This email address is already registered to another account in the system.";
            return RedirectToAction(nameof(Index));
        }

        string hash = PasswordSecurity.HashPassword(password);
        bool ok = await ExecuteSafeAsync(
            () => academicRepo.CreateInstructorAsync(cleanFirst, cleanLast, cleanEmail, hash, cleanPhone, branchId, trackId, cleanGender),
            "Instructor account created.");
        if (ok) LogAudit("InstructorCreated", $"Email={cleanEmail}");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int instructorId, string firstName, string lastName, string email, string? newPassword, string phone, int branchId, int trackId, string? gender)
    {
        if (instructorId <= 0)
        {
            TempData["Error"] = "Invalid instructor record.";
            return RedirectToAction(nameof(Index));
        }

        if (!InputValidators.ValidatePersonName(firstName, "First name", out string cleanFirst, out string err) ||
            !InputValidators.ValidatePersonName(lastName, "Last name", out string cleanLast, out err) ||
            !InputValidators.ValidateEmail(email, out string cleanEmail, out err) ||
            !InputValidators.ValidatePhone(phone, out string cleanPhone, out err) ||
            !InputValidators.ValidateGender(gender, out string? cleanGender, out err))
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Index));
        }

        string? hash = null;
        if (!string.IsNullOrWhiteSpace(newPassword))
        {
            if (!PasswordSecurity.ValidateNewPassword(newPassword, out string pwdErr))
            {
                TempData["Error"] = pwdErr;
                return RedirectToAction(nameof(Index));
            }
            hash = PasswordSecurity.HashPassword(newPassword);
        }

        if (await authRepo.IsEmailInUseCrossRoleAsync(cleanEmail, AppRoles.Instructor, instructorId))
        {
            TempData["Error"] = "This email address is already registered to another account in the system.";
            return RedirectToAction(nameof(Index));
        }

        bool ok = await ExecuteSafeAsync(
            () => academicRepo.UpdateInstructorAsync(instructorId, cleanFirst, cleanLast, cleanEmail, hash, cleanPhone, branchId, trackId, cleanGender ?? ""),
            "Instructor updated successfully.");

        if (ok && hash is not null)
        {
            sessionStore.Revoke(AppRoles.Instructor, instructorId);
            LogAudit("InstructorPasswordReset", $"InstructorID={instructorId}");
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int instructorId)
    {
        bool ok = await ExecuteSafeAsync(() => academicRepo.DeleteInstructorAsync(instructorId), "Instructor deleted.");
        if (ok)
        {
            sessionStore.Revoke(AppRoles.Instructor, instructorId);
            LogAudit("InstructorDeleted", $"InstructorID={instructorId}");
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> AssignCourse(int branchId, int courseId, int trackId, int instructorId)
    {
        await ExecuteSafeAsync(
            () => academicRepo.AssignInstructorCourseAsync(branchId, courseId, trackId, instructorId),
            "Teaching assignment saved.");
        return RedirectToAction(nameof(Index), new { tab = "assignments" });
    }

    [HttpPost]
    public async Task<IActionResult> ReassignCourse(int oldBranchId, int oldCourseId, int oldTrackId, int branchId, int courseId, int trackId, int instructorId)
    {
        await ExecuteSafeAsync(
            () => academicRepo.UpdateInstructorCourseAsync(oldBranchId, oldCourseId, oldTrackId, instructorId, branchId, courseId, trackId),
            "Teaching assignment updated.");
        return RedirectToAction(nameof(Index), new { tab = "assignments" });
    }

    [HttpPost]
    public async Task<IActionResult> RemoveAssignment(int branchId, int courseId, int trackId)
    {
        await ExecuteSafeAsync(
            () => academicRepo.DeleteInstructorCourseAsync(branchId, courseId, trackId),
            "Teaching assignment removed.");
        return RedirectToAction(nameof(Index), new { tab = "assignments" });
    }
}
