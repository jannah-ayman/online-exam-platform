using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;

namespace ITIExamSystem.Web.Controllers;

public sealed class AccountController(
    AuthRepository authRepo,
    AcademicRepository academicRepo,
    SessionRevocationStore sessionStore,
    PartitionedRateLimiter<string> loginAttempts) : AppControllerBase
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [HttpPost]
    [EnableRateLimiting("LoginPolicy")]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
            return View(model);

        // Per account + IP, so one user's mistakes cannot lock out a whole lab sharing the same address
        using var lease = loginAttempts.AttemptAcquire(
            $"{HttpContext.Connection.RemoteIpAddress}|{model.Email.Trim().ToLowerInvariant()}");
        if (!lease.IsAcquired)
        {
            Response.StatusCode = StatusCodes.Status429TooManyRequests;
            ModelState.AddModelError(string.Empty, "Too many sign-in attempts for this account. Please wait one minute before trying again.");
            return View(model);
        }

        AuthResult result;
        string? stamp = null;
        try
        {
            result = await authRepo.AuthenticateAsync(model.Email, model.Password, cancellationToken);
            if (result.User is not null)
                stamp = await authRepo.GetSessionStampAsync(result.User.Role, result.User.UserId, cancellationToken);
        }
        catch (SqlException ex)
        {
            Logger.LogWarning(ex, "Database error ({SqlNumber}) during sign-in attempt", ex.Number);
            ModelState.AddModelError(string.Empty, SqlErrorTranslator.Translate(ex));
            return View(model);
        }

        if (!result.Succeeded || result.User is null || stamp is null)
        {
            Logger.LogWarning("Failed sign-in attempt for {Email}", (model.Email ?? "").Trim());
            ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "Invalid sign-in attempt.");
            return View(model);
        }

        // Prevent session fixation by clearing any pre-existing session before issuing new principal
        if (User.Identity?.IsAuthenticated == true)
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        await IssueSignInCookieAsync(result.User, stamp);
        Logger.LogInformation("Authenticated {Role}#{UserId}", result.User.Role, result.User.UserId);

        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);

        return RedirectToAction("Index", "Home");
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Profile()
    {
        var vm = await BuildProfileViewModelAsync();
        if (vm is null)
            return RedirectToAction("Index", "Home");

        return View(vm);
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Profile(string phone, string? address)
    {
        if (CurrentUserRole == AppRoles.Admin)
        {
            TempData["Error"] = "System Administrator account settings are managed centrally by platform administration.";
            return RedirectToAction(nameof(Profile));
        }

        if (!InputValidators.ValidatePhone(phone, out string cleanPhone, out string phoneError))
        {
            TempData["Error"] = phoneError;
            return RedirectToAction(nameof(Profile));
        }

        string cleanAddress = (address ?? "").Trim();
        if (cleanAddress.Length > 250)
        {
            TempData["Error"] = "Residential address cannot exceed 250 characters.";
            return RedirectToAction(nameof(Profile));
        }

        if (CurrentUserRole == AppRoles.Instructor)
        {
            await ExecuteSafeAsync(
                () => academicRepo.UpdateInstructorAsync(CurrentUserId, null, null, null, null, cleanPhone, null, null, null),
                "Your contact phone number has been updated.");
        }
        else if (CurrentUserRole == AppRoles.Student)
        {
            await ExecuteSafeAsync(
                () => academicRepo.UpdateStudentAsync(CurrentUserId, null, null, null, null, cleanPhone, null, null, cleanAddress, null, null, null, null, null),
                "Your contact details have been updated.");
        }
        else
        {
            TempData["Error"] = "Profile updates are not available for this account type.";
        }

        return RedirectToAction(nameof(Profile));
    }

    [Authorize]
    [HttpGet]
    public IActionResult ChangePassword()
    {
        if (CurrentUserRole == AppRoles.Admin)
        {
            TempData["Error"] = "System Administrator credentials are managed centrally by platform administration.";
            return RedirectToAction("Index", "Home");
        }

        return RedirectToAction(nameof(Profile), "Account", null, "security-section");
    }

    [Authorize]
    [HttpPost]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model, CancellationToken cancellationToken)
    {
        if (CurrentUserRole == AppRoles.Admin)
        {
            TempData["Error"] = "System Administrator credentials are managed centrally by platform administration.";
            return RedirectToAction("Index", "Home");
        }

        if (!ModelState.IsValid)
        {
            var invalidVm = await BuildProfileViewModelAsync();
            return invalidVm is not null ? View("Profile", invalidVm) : RedirectToAction(nameof(Profile));
        }

        try
        {
            var (succeeded, error, newStamp) = await authRepo.ChangePasswordAsync(
                CurrentUserId,
                CurrentUserRole,
                model.CurrentPassword,
                model.NewPassword,
                cancellationToken);

            if (!succeeded)
            {
                ModelState.AddModelError(string.Empty, error ?? "Unable to update password.");
                var failedVm = await BuildProfileViewModelAsync();
                return failedVm is not null ? View("Profile", failedVm) : RedirectToAction(nameof(Profile));
            }

            // The new password hash changes the stamp, which ends every older session; reissue this one
            sessionStore.Revoke(CurrentUserRole, CurrentUserId);
            await IssueSignInCookieAsync(
                new AuthenticatedUser(CurrentUserId, CurrentUserName, CurrentUserEmail, CurrentUserRole),
                newStamp ?? "");

            LogAudit("PasswordChanged", "Self-service password rotation completed");
            TempData["Success"] = "Your password has been updated securely.";
            return RedirectToAction(nameof(Profile));
        }
        catch (SqlException ex)
        {
            Logger.LogWarning(ex, "SQL error ({SqlNumber}) during ChangePassword for {Role}#{UserId}", ex.Number, CurrentUserRole, CurrentUserId);
            ModelState.AddModelError(string.Empty, SqlErrorTranslator.Translate(ex));
            var errVm = await BuildProfileViewModelAsync();
            return errVm is not null ? View("Profile", errVm) : RedirectToAction(nameof(Profile));
        }
    }

    [HttpGet]
    public IActionResult AccessDenied() => View();

    private async Task IssueSignInCookieAsync(AuthenticatedUser user, string sessionStamp)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString(CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role),
            new("SessionStamp", sessionStamp),
            new("IssuedUtcTicks", DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture))
        };

        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = false, AllowRefresh = true });
    }

    private async Task<UserProfileViewModel?> BuildProfileViewModelAsync()
    {
        try
        {
            if (CurrentUserRole == AppRoles.Admin)
            {
                return new UserProfileViewModel
                {
                    Role = AppRoles.Admin,
                    FullName = CurrentUserName,
                    Email = CurrentUserEmail,
                    Status = "System Administrator"
                };
            }

            if (CurrentUserRole == AppRoles.Instructor)
            {
                var ins = (await academicRepo.GetInstructorsAsync(instructorId: CurrentUserId)).FirstOrDefault();
                if (ins is null)
                {
                    TempData["Error"] = "Instructor profile not found.";
                    return null;
                }

                return new UserProfileViewModel
                {
                    Role = AppRoles.Instructor,
                    FullName = ins.FullName,
                    Email = ins.Email,
                    Phone = ins.Phone,
                    Gender = ins.Gender,
                    BranchName = ins.BranchName,
                    TrackName = ins.TrackName,
                    Status = "Active Faculty"
                };
            }

            if (CurrentUserRole == AppRoles.Student)
            {
                var stu = (await academicRepo.GetStudentsAsync(studentId: CurrentUserId)).FirstOrDefault();
                if (stu is null)
                {
                    TempData["Error"] = "Student profile not found.";
                    return null;
                }

                return new UserProfileViewModel
                {
                    Role = AppRoles.Student,
                    FullName = stu.FullName,
                    Email = stu.Email,
                    Phone = stu.Phone,
                    Address = stu.Address,
                    Gender = stu.Gender,
                    BranchName = stu.BranchName,
                    TrackName = stu.TrackName,
                    University = stu.University,
                    Faculty = stu.Faculty,
                    GPA = stu.GPA,
                    Status = stu.Status
                };
            }

            TempData["Error"] = "Account profile could not be loaded.";
            return null;
        }
        catch (Exception ex)
        {
            HandleReadException(ex, "Account.Profile");
            return null;
        }
    }
}
