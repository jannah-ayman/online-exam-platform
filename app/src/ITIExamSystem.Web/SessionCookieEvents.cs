using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Claims;
using ITIExamSystem.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace ITIExamSystem.Web;

/// <summary>
/// Short-lived cache of each user's database session stamp (null = account may not sign in). Revoking a user
/// after a password change, suspension, or deletion makes the next request re-check the database, and also
/// rejects a stamp that a slower request read before the change but caches after it.
/// </summary>
public sealed class SessionRevocationStore
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(30);
    private readonly ConcurrentDictionary<(string Role, int UserId), (string? Stamp, DateTime CheckedAtUtc, long Version)> _stamps = new();
    private readonly ConcurrentDictionary<(string Role, int UserId), long> _versions = new();

    public void Revoke(string role, int userId) => _versions.AddOrUpdate((role, userId), 1, (_, version) => version + 1);

    public long GetVersion(string role, int userId) => _versions.GetValueOrDefault((role, userId));

    public bool TryGetStamp(string role, int userId, out string? stamp)
    {
        bool fresh = _stamps.TryGetValue((role, userId), out var entry) &&
            entry.Version == GetVersion(role, userId) &&
            DateTime.UtcNow - entry.CheckedAtUtc <= MaxAge;
        stamp = fresh ? entry.Stamp : null;
        return fresh;
    }

    /// <param name="version">The user's version taken before the stamp was read from the database.</param>
    public void CacheStamp(string role, int userId, string? stamp, long version) =>
        _stamps[(role, userId)] = (stamp, DateTime.UtcNow, version);
}

/// <summary>Ends a signed-in session once it is too old or the account's password or status has changed.</summary>
public sealed class SessionCookieEvents(SessionRevocationStore store, AuthRepository authRepo) : CookieAuthenticationEvents
{
    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        if (principal?.Identity?.IsAuthenticated != true)
            return;

        string role = principal.FindFirstValue(ClaimTypes.Role) ?? "";
        if (!int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), NumberStyles.Integer, CultureInfo.InvariantCulture, out int userId))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        // Enforce absolute 12-hour maximum session lifetime regardless of sliding refresh
        if (long.TryParse(principal.FindFirstValue("IssuedUtcTicks"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long issuedTicks))
        {
            var issuedUtc = new DateTime(issuedTicks, DateTimeKind.Utc);
            if (DateTime.UtcNow - issuedUtc > TimeSpan.FromHours(12))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return;
            }
        }

        // Compare the cookie with the account's current stamp (database re-checked at most every 30 seconds)
        if (!store.TryGetStamp(role, userId, out string? currentStamp))
        {
            try
            {
                long version = store.GetVersion(role, userId);
                currentStamp = await authRepo.GetSessionStampAsync(role, userId, context.HttpContext.RequestAborted);
                store.CacheStamp(role, userId, currentStamp, version);
            }
            catch
            {
                // Do not drop user sessions on a transient DB hiccup during cookie validation
                return;
            }
        }

        if (currentStamp is null || principal.FindFirstValue("SessionStamp") != currentStamp)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }
}
