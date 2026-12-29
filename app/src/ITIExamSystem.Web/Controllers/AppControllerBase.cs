using System.Security.Claims;
using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Data.SqlClient;

namespace ITIExamSystem.Web.Controllers;

public abstract class AppControllerBase : Controller
{
    private ILogger? _logger;

    protected ILogger Logger =>
        _logger ??= HttpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(GetType());

    protected int CurrentUserId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int id) ? id : -1;

    protected string CurrentUserName =>
        User.FindFirstValue(ClaimTypes.Name) ?? "User";

    protected string CurrentUserEmail =>
        User.FindFirstValue(ClaimTypes.Email) ?? "";

    protected string CurrentUserRole =>
        User.FindFirstValue(ClaimTypes.Role) ?? "";

    /// <summary>
    /// Safety net for lookups that run outside ExecuteSafeAsync: a SQL failure returns the user to their
    /// dashboard with a readable message instead of an error page.
    /// </summary>
    public override void OnActionExecuted(ActionExecutedContext context)
    {
        if (context.Exception is SqlException ex && !context.ExceptionHandled)
        {
            HandleReadException(ex, context.ActionDescriptor.DisplayName ?? "Unknown action");
            context.Result = RedirectToAction("Index", "Home", new { area = "" });
            context.ExceptionHandled = true;
        }

        base.OnActionExecuted(context);
    }

    /// <summary>Case-insensitive search: true when the term is empty or found in any of the fields.</summary>
    protected static bool Matches(string term, params string?[] fields) =>
        term.Length == 0 || fields.Any(f => f?.Contains(term, StringComparison.OrdinalIgnoreCase) == true);

    protected FileContentResult CsvFile(string csv, string fileName) =>
        File(CsvFormatter.ToUtf8BytesWithBom(csv), "text/csv; charset=utf-8", fileName);

    protected void LogAudit(string actionName, string details)
    {
        Logger.LogInformation(
            "AUDIT [{Action}] by {Role}#{UserId} ({Email}): {Details}",
            actionName,
            CurrentUserRole,
            CurrentUserId,
            CurrentUserEmail,
            details);
    }

    protected void HandleReadException(Exception ex, string context)
    {
        if (ex is SqlException sqlEx)
        {
            Logger.LogWarning(
                sqlEx,
                "SQL read warning ({SqlNumber}) in {Context} for {Role}#{UserId}",
                sqlEx.Number,
                context,
                CurrentUserRole,
                CurrentUserId);
            TempData["Error"] = SqlErrorTranslator.Translate(sqlEx);
            return;
        }

        Logger.LogError(ex, "Unexpected read failure in {Context} for {Role}#{UserId}", context, CurrentUserRole, CurrentUserId);
        TempData["Error"] = "Unable to load the requested data right now. Please try again.";
    }

    protected async Task<bool> ExecuteSafeAsync(Func<Task> operation, string? successMessage = null)
    {
        try
        {
            await operation();
            if (!string.IsNullOrWhiteSpace(successMessage))
                TempData["Success"] = successMessage;
            return true;
        }
        catch (SqlException ex)
        {
            Logger.LogWarning(
                ex,
                "SQL command rejected ({SqlNumber}) for {Role}#{UserId}",
                ex.Number,
                CurrentUserRole,
                CurrentUserId);
            TempData["Error"] = SqlErrorTranslator.Translate(ex);
            return false;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            Logger.LogWarning(ex, "Validation/domain failure for {Role}#{UserId}", CurrentUserRole, CurrentUserId);
            TempData["Error"] = ex.Message;
            return false;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Unexpected command failure for {Role}#{UserId}", CurrentUserRole, CurrentUserId);
            TempData["Error"] = "An unexpected error occurred while processing your request. Please try again.";
            return false;
        }
    }
}
