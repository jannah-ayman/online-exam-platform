using System.Globalization;
using System.Text;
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
public sealed class StudentsController(
    AcademicRepository academicRepo,
    AuthRepository authRepo,
    SessionRevocationStore sessionStore) : AppControllerBase
{
    private static List<StudentDto> FilterAndSortStudents(
        IReadOnlyList<StudentDto> students,
        string? q,
        decimal? minGpa,
        decimal? maxGpa,
        string sortBy)
    {
        string term = (q ?? "").Trim();
        IEnumerable<StudentDto> query = students.Where(s =>
            (!minGpa.HasValue || s.GPA >= minGpa.Value) &&
            (!maxGpa.HasValue || s.GPA <= maxGpa.Value) &&
            (string.IsNullOrEmpty(term) ||
                (s.FullName ?? "").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.Email ?? "").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.Phone ?? "").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.University ?? "").Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.Faculty ?? "").Contains(term, StringComparison.OrdinalIgnoreCase)));

        query = sortBy switch
        {
            "gpa_desc" => query.OrderByDescending(s => s.GPA).ThenBy(s => s.FullName),
            "gpa_asc" => query.OrderBy(s => s.GPA).ThenBy(s => s.FullName),
            "name" => query.OrderBy(s => s.FullName),
            _ => query.OrderBy(s => s.StudentID)
        };

        return query.ToList();
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        int? branchId = null,
        int? trackId = null,
        string? status = null,
        string? q = null,
        decimal? minGpa = null,
        decimal? maxGpa = null,
        string sortBy = "id",
        int pageNo = 1)
    {
        try
        {
            var rawTask = academicRepo.GetStudentsAsync(null, branchId, trackId, status);
            var branchesTask = academicRepo.GetBranchesAsync();
            var tracksTask = academicRepo.GetTracksAsync();
            var branchTracksTask = academicRepo.GetBranchTracksAsync();

            await Task.WhenAll(rawTask, branchesTask, tracksTask, branchTracksTask);

            var matches = FilterAndSortStudents(await rawTask, q, minGpa, maxGpa, sortBy);
            var (pageRows, pageInfo) = Paging.Slice(matches, pageNo);

            return View(new StudentsPageViewModel
            {
                Students = pageRows,
                Page = pageInfo,
                Branches = await branchesTask,
                Tracks = await tracksTask,
                BranchTracks = await branchTracksTask,
                FilterBranchId = branchId,
                FilterTrackId = trackId,
                FilterStatus = status,
                SearchQuery = q,
                MinGpa = minGpa,
                MaxGpa = maxGpa,
                SortBy = sortBy
            });
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Students");
            return View(new StudentsPageViewModel());
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(string firstName, string lastName, string email, string password, string phone, string university, string faculty, decimal gpa, int branchId, int trackId, string? address, string? gender, string status = "Active")
    {
        string cleanUni = (university ?? "").Trim();
        string cleanFac = (faculty ?? "").Trim();
        string cleanAddr = (address ?? "").Trim();

        if (!InputValidators.ValidatePersonName(firstName, "First name", out string cleanFirst, out string err) ||
            !InputValidators.ValidatePersonName(lastName, "Last name", out string cleanLast, out err) ||
            !InputValidators.ValidateEmail(email, out string cleanEmail, out err) ||
            !PasswordSecurity.ValidateNewPassword(password, out err) ||
            !InputValidators.ValidatePhone(phone, out string cleanPhone, out err) ||
            !InputValidators.ValidateGpa(gpa, out err) ||
            !InputValidators.ValidateGender(gender, out string? cleanGender, out err) ||
            !InputValidators.ValidateStudentStatus(status, out string cleanStatus, out err))
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Index));
        }

        if (cleanUni.Length is < 2 or > 150 || cleanFac.Length is < 2 or > 150 || cleanAddr.Length > 250)
        {
            TempData["Error"] = "University and faculty must be 2–150 characters (address up to 250 characters).";
            return RedirectToAction(nameof(Index));
        }

        if (await authRepo.IsEmailInUseCrossRoleAsync(cleanEmail))
        {
            TempData["Error"] = "This email address is already registered to another account in the system.";
            return RedirectToAction(nameof(Index));
        }

        string hash = PasswordSecurity.HashPassword(password);
        bool ok = await ExecuteSafeAsync(
            () => academicRepo.CreateStudentAsync(cleanFirst, cleanLast, cleanEmail, hash, cleanPhone, cleanUni, cleanFac, gpa, branchId, trackId, string.IsNullOrEmpty(cleanAddr) ? null : cleanAddr, cleanGender, cleanStatus),
            "Student enrolled successfully.");
        if (ok) LogAudit("StudentEnrolled", $"Email={cleanEmail}");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int studentId, string firstName, string lastName, string email, string? newPassword, string phone, string university, string faculty, string? address, decimal gpa, int branchId, int trackId, string? gender, string status)
    {
        if (studentId <= 0)
        {
            TempData["Error"] = "Invalid student record.";
            return RedirectToAction(nameof(Index));
        }

        string cleanUni = (university ?? "").Trim();
        string cleanFac = (faculty ?? "").Trim();
        string cleanAddr = (address ?? "").Trim();

        if (!InputValidators.ValidatePersonName(firstName, "First name", out string cleanFirst, out string err) ||
            !InputValidators.ValidatePersonName(lastName, "Last name", out string cleanLast, out err) ||
            !InputValidators.ValidateEmail(email, out string cleanEmail, out err) ||
            !InputValidators.ValidatePhone(phone, out string cleanPhone, out err) ||
            !InputValidators.ValidateGpa(gpa, out err) ||
            !InputValidators.ValidateGender(gender, out string? cleanGender, out err) ||
            !InputValidators.ValidateStudentStatus(status, out string cleanStatus, out err))
        {
            TempData["Error"] = err;
            return RedirectToAction(nameof(Index));
        }

        if (cleanUni.Length is < 2 or > 150 || cleanFac.Length is < 2 or > 150 || cleanAddr.Length > 250)
        {
            TempData["Error"] = "University and faculty must be 2–150 characters (address up to 250 characters).";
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

        if (await authRepo.IsEmailInUseCrossRoleAsync(cleanEmail, AppRoles.Student, studentId))
        {
            TempData["Error"] = "This email address is already registered to another account in the system.";
            return RedirectToAction(nameof(Index));
        }

        bool ok = await ExecuteSafeAsync(
            () => academicRepo.UpdateStudentAsync(studentId, cleanFirst, cleanLast, cleanEmail, hash, cleanPhone, cleanUni, cleanFac, cleanAddr, gpa, branchId, trackId, cleanGender ?? "", cleanStatus),
            "Student record updated.");

        if (ok)
        {
            sessionStore.Revoke(AppRoles.Student, studentId);
            LogAudit("StudentUpdated", $"StudentID={studentId}, Status={cleanStatus}, PasswordReset={hash is not null}");
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int studentId)
    {
        bool ok = await ExecuteSafeAsync(() => academicRepo.DeleteStudentAsync(studentId), "Student record deleted.");
        if (ok)
        {
            sessionStore.Revoke(AppRoles.Student, studentId);
            LogAudit("StudentDeleted", $"StudentID={studentId}");
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> ExportCsv(
        int? branchId = null,
        int? trackId = null,
        string? status = null,
        string? q = null,
        decimal? minGpa = null,
        decimal? maxGpa = null,
        string sortBy = "id")
    {
        try
        {
            var raw = await academicRepo.GetStudentsAsync(null, branchId, trackId, status);
            var filtered = FilterAndSortStudents(raw, q, minGpa, maxGpa, sortBy);
            var sb = new StringBuilder();
            sb.AppendLine("StudentID,FullName,Email,Phone,Gender,University,Faculty,GPA,Branch,Track,Status");
            foreach (var s in filtered)
            {
                sb.AppendLine(string.Join(",",
                    s.StudentID.ToString(CultureInfo.InvariantCulture),
                    CsvFormatter.Cell(s.FullName),
                    CsvFormatter.Cell(s.Email),
                    CsvFormatter.Cell(s.Phone),
                    CsvFormatter.Cell(s.Gender ?? ""),
                    CsvFormatter.Cell(s.University),
                    CsvFormatter.Cell(s.Faculty),
                    s.GPA.ToString("0.00", CultureInfo.InvariantCulture),
                    CsvFormatter.Cell(s.BranchName),
                    CsvFormatter.Cell(s.TrackName),
                    CsvFormatter.Cell(s.Status)));
            }

            LogAudit("ExportStudentsCsv", $"Rows={filtered.Count}");
            return CsvFile(sb.ToString(), $"ITI_Students_{DateTime.Now:yyyyMMdd_HHmm}.csv");
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Admin.Students.ExportCsv");
            return RedirectToAction(nameof(Index));
        }
    }
}
