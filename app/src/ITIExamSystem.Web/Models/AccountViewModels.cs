using System.ComponentModel.DataAnnotations;
using ITIExamSystem.Core.Helpers;

namespace ITIExamSystem.Web.Models;

public class ErrorViewModel
{
    public string? RequestId { get; set; }
}

public sealed class LoginViewModel
{
    [Required, EmailAddress, MaxLength(150)]
    public string Email { get; set; } = "";

    [Required, MaxLength(128), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public sealed class ChangePasswordViewModel
{
    [Required, MaxLength(128), DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = "";

    [Required, MinLength(PasswordSecurity.MinPasswordLength), MaxLength(PasswordSecurity.MaxPasswordLength), DataType(DataType.Password)]
    public string NewPassword { get; set; } = "";

    [Required, Compare(nameof(NewPassword), ErrorMessage = "Confirmation password does not match."), DataType(DataType.Password)]
    public string ConfirmPassword { get; set; } = "";
}

public sealed class UserProfileViewModel
{
    public string Role { get; init; } = "";
    public string FullName { get; init; } = "";
    public string Email { get; init; } = "";
    public string Phone { get; set; } = "";
    public string? Address { get; set; }
    public string? Gender { get; init; }
    public string? BranchName { get; init; }
    public string? TrackName { get; init; }
    public string? University { get; init; }
    public string? Faculty { get; init; }
    public decimal? GPA { get; init; }
    public string? Status { get; init; }
}
