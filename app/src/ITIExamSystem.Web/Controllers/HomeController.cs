using System.Diagnostics;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace ITIExamSystem.Web.Controllers;

public sealed class HomeController : AppControllerBase
{
    [HttpGet]
    public IActionResult Index()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return CurrentUserRole switch
            {
                AppRoles.Admin => RedirectToAction("Index", "Dashboard", new { area = AppRoles.Admin }),
                AppRoles.Instructor => RedirectToAction("Index", "Dashboard", new { area = AppRoles.Instructor }),
                AppRoles.Student => RedirectToAction("Index", "Dashboard", new { area = AppRoles.Student }),
                _ => View()
            };
        }

        return View();
    }

    // Re-executed for failed POSTs too, so it must not demand a fresh antiforgery token
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}
