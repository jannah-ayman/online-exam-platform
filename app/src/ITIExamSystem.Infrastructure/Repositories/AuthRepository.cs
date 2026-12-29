using Dapper;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;
using Microsoft.Extensions.Configuration;

namespace ITIExamSystem.Infrastructure.Repositories;

public sealed record AuthResult(bool Succeeded, AuthenticatedUser? User, string? ErrorMessage);

public sealed class AuthRepository(SqlConnectionFactory db, IConfiguration config)
{
    private sealed class CredentialRow
    {
        public int Id { get; set; }
        public string FirstName { get; set; } = "";
        public string LastName { get; set; } = "";
        public string Email { get; set; } = "";
        public string PasswordHash { get; set; } = "";
        public int BranchID { get; set; }
        public int TrackID { get; set; }
        public string? Status { get; set; }
    }

    private string? GetConfiguredAdminEmail() =>
        (Environment.GetEnvironmentVariable("ITI_ADMIN_EMAIL") ?? config["AdminAccount:Email"])
        ?.Trim()
        .ToLowerInvariant();

    private string? GetConfiguredAdminPasswordHash() =>
        Environment.GetEnvironmentVariable("ITI_ADMIN_PASSWORD_HASH") ?? config["AdminAccount:PasswordHash"];

    private string GetConfiguredAdminFullName() =>
        Environment.GetEnvironmentVariable("ITI_ADMIN_FULLNAME")
        ?? config["AdminAccount:FullName"]
        ?? "ITI System Administrator";

    public async Task<AuthResult> AuthenticateAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return new AuthResult(false, null, "Email and password are required.");

        if (!InputValidators.ValidateEmail(email, out string normalizedEmail, out _))
        {
            PasswordSecurity.DummyVerify(password);
            return new AuthResult(false, null, "Invalid email address or password.");
        }

        // 1) System Administrator account (supports environment variable or UserSecrets/configuration)
        string? adminEmail = GetConfiguredAdminEmail();
        string? adminHash = GetConfiguredAdminPasswordHash();
        string adminDisplayName = GetConfiguredAdminFullName();

        if (!string.IsNullOrEmpty(adminEmail) &&
            string.Equals(normalizedEmail, adminEmail, StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrEmpty(adminHash) && PasswordSecurity.VerifyPassword(password, adminHash))
            {
                return new AuthResult(
                    true,
                    new AuthenticatedUser(0, adminDisplayName, adminEmail, AppRoles.Admin),
                    null);
            }

            return new AuthResult(false, null, "Invalid email address or password.");
        }

        await using var conn = db.CreateConnection();

        // 2) Instructor lookup (sargable indexed Email lookup)
        var instructor = await conn.QueryFirstOrDefaultAsync<CredentialRow>(
            new CommandDefinition(
                """
                SELECT InstructorID AS Id, FirstName, LastName, Email, PasswordHash, BranchID, TrackID
                FROM [dbo].[INSTRUCTOR]
                WHERE [Email] = @Email;
                """,
                new { Email = normalizedEmail },
                cancellationToken: cancellationToken));

        if (instructor is not null)
        {
            if (!PasswordSecurity.VerifyPassword(password, instructor.PasswordHash))
                return new AuthResult(false, null, "Invalid email address or password.");

            if (PasswordSecurity.NeedsRehash(instructor.PasswordHash))
            {
                await TryUpgradeLegacyHashAsync(AppRoles.Instructor, instructor.Id, password);
            }

            return new AuthResult(
                true,
                new AuthenticatedUser(
                    instructor.Id,
                    $"{instructor.FirstName} {instructor.LastName}".Trim(),
                    instructor.Email,
                    AppRoles.Instructor,
                    instructor.BranchID,
                    instructor.TrackID),
                null);
        }

        // 3) Student lookup (sargable indexed Email lookup)
        var student = await conn.QueryFirstOrDefaultAsync<CredentialRow>(
            new CommandDefinition(
                """
                SELECT StudentID AS Id, FirstName, LastName, Email, PasswordHash, BranchID, TrackID, [Status]
                FROM [dbo].[STUDENT]
                WHERE [Email] = @Email;
                """,
                new { Email = normalizedEmail },
                cancellationToken: cancellationToken));

        if (student is not null)
        {
            if (!PasswordSecurity.VerifyPassword(password, student.PasswordHash))
                return new AuthResult(false, null, "Invalid email address or password.");

            string cleanStatus = (student.Status ?? "").Trim();
            if (string.Equals(cleanStatus, "Suspended", StringComparison.OrdinalIgnoreCase))
                return new AuthResult(false, null, "Your student account is currently Suspended. Please contact ITI Administration.");

            if (PasswordSecurity.NeedsRehash(student.PasswordHash))
            {
                await TryUpgradeLegacyHashAsync(AppRoles.Student, student.Id, password);
            }

            return new AuthResult(
                true,
                new AuthenticatedUser(
                    student.Id,
                    $"{student.FirstName} {student.LastName}".Trim(),
                    student.Email,
                    AppRoles.Student,
                    student.BranchID,
                    student.TrackID,
                    cleanStatus),
                null);
        }

        // Unknown email — perform constant-time dummy verification to prevent timing enumeration
        PasswordSecurity.DummyVerify(password);
        return new AuthResult(false, null, "Invalid email address or password.");
    }

    /// <summary>
    /// Stamp stored in the auth cookie, or null when the account may not hold a session. It is derived from the
    /// password hash, so a password change invalidates older cookies even across application restarts.
    /// </summary>
    public async Task<string?> GetSessionStampAsync(string role, int userId, CancellationToken cancellationToken = default)
    {
        if (role == AppRoles.Admin)
        {
            return userId == 0 && !string.IsNullOrEmpty(GetConfiguredAdminEmail())
                ? PasswordSecurity.ComputeSessionStamp(GetConfiguredAdminPasswordHash())
                : null;
        }

        if (userId <= 0 || role is not (AppRoles.Instructor or AppRoles.Student))
            return null;

        await using var conn = db.CreateConnection();
        string? hash = await conn.QueryFirstOrDefaultAsync<string>(
            new CommandDefinition(
                role == AppRoles.Instructor
                    ? "SELECT PasswordHash FROM [dbo].[INSTRUCTOR] WHERE InstructorID = @Id;"
                    : "SELECT PasswordHash FROM [dbo].[STUDENT] WHERE StudentID = @Id AND [Status] IS NOT NULL AND TRIM([Status]) NOT IN ('', 'Suspended');",
                new { Id = userId },
                cancellationToken: cancellationToken));
        return PasswordSecurity.ComputeSessionStamp(hash);
    }

    public async Task<bool> IsEmailInUseCrossRoleAsync(
        string email,
        string? excludeRole = null,
        int? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        string normalized = (email ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalized))
            return false;

        string? adminEmail = GetConfiguredAdminEmail();
        if (!string.IsNullOrEmpty(adminEmail) &&
            excludeRole != AppRoles.Admin &&
            string.Equals(normalized, adminEmail, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        await using var conn = db.CreateConnection();

        int? existingInstructorId = await conn.QueryFirstOrDefaultAsync<int?>(
            new CommandDefinition(
                "SELECT InstructorID FROM [dbo].[INSTRUCTOR] WHERE [Email] = @Email;",
                new { Email = normalized },
                cancellationToken: cancellationToken));

        if (existingInstructorId.HasValue &&
            !(excludeRole == AppRoles.Instructor && excludeId == existingInstructorId.Value))
        {
            return true;
        }

        int? existingStudentId = await conn.QueryFirstOrDefaultAsync<int?>(
            new CommandDefinition(
                "SELECT StudentID FROM [dbo].[STUDENT] WHERE [Email] = @Email;",
                new { Email = normalized },
                cancellationToken: cancellationToken));

        if (existingStudentId.HasValue &&
            !(excludeRole == AppRoles.Student && excludeId == existingStudentId.Value))
        {
            return true;
        }

        return false;
    }

    /// <summary>Also returns the new session stamp, so the caller needs no further query once the password is saved.</summary>
    public async Task<(bool Succeeded, string? Error, string? SessionStamp)> ChangePasswordAsync(
        int userId,
        string role,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (role == AppRoles.Admin)
            return (false, "System Administrator credentials are managed centrally by platform administration.", null);

        if (role is not (AppRoles.Instructor or AppRoles.Student) || userId <= 0)
            return (false, "Account role is not eligible for password self-service.", null);

        if (!PasswordSecurity.ValidateNewPassword(newPassword, out string policyError))
            return (false, policyError, null);

        await using var conn = db.CreateConnection();
        string sql = role == AppRoles.Instructor
            ? "SELECT PasswordHash FROM [dbo].[INSTRUCTOR] WHERE InstructorID = @Id;"
            : "SELECT PasswordHash FROM [dbo].[STUDENT] WHERE StudentID = @Id;";

        string? storedHash = await conn.QueryFirstOrDefaultAsync<string>(
            new CommandDefinition(sql, new { Id = userId }, cancellationToken: cancellationToken));

        if (storedHash is null || !PasswordSecurity.VerifyPassword(currentPassword, storedHash))
            return (false, "Current password is incorrect.", null);

        string newHash = PasswordSecurity.HashPassword(newPassword);
        await UpdatePasswordHashAsync(role, userId, newHash);
        return (true, null, PasswordSecurity.ComputeSessionStamp(newHash));
    }

    private Task UpdatePasswordHashAsync(string role, int userId, string newHash) =>
        role == AppRoles.Instructor
            ? db.ExecuteProcAsync("[CRUD].[SP_Instructor_Update]", new { InstructorID = userId, PasswordHash = newHash })
            : db.ExecuteProcAsync("[CRUD].[SP_Student_Update]", new { StudentID = userId, PasswordHash = newHash });

    private async Task TryUpgradeLegacyHashAsync(string role, int userId, string verifiedPassword)
    {
        try
        {
            await UpdatePasswordHashAsync(role, userId, PasswordSecurity.HashPassword(verifiedPassword));
        }
        catch
        {
            // Non-fatal best-effort hash upgrade; login itself already succeeded
        }
    }
}
