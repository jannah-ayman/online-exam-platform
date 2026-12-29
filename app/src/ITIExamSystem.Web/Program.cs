using System.Threading.RateLimiting;
using ITIExamSystem.Core.Entities;
using ITIExamSystem.Infrastructure.Data;
using ITIExamSystem.Infrastructure.Repositories;
using ITIExamSystem.Web;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// The admin password hash lives in user-secrets, which ASP.NET Core loads by itself only in Development
if (!builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets<Program>(optional: true);
    builder.Configuration.AddEnvironmentVariables();
}

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});

bool requireHttpsCookies = builder.Configuration.GetValue<bool>("Security:RequireHttpsCookies") ||
    (!builder.Environment.IsDevelopment() &&
     (builder.Configuration["ASPNETCORE_URLS"] ?? builder.Configuration["urls"] ?? "")
         .Contains("https://", StringComparison.OrdinalIgnoreCase));

var cookieSecurePolicy = requireHttpsCookies
    ? CookieSecurePolicy.Always
    : CookieSecurePolicy.SameAsRequest;

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "ITIExamSystem.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            "Too many sign-in attempts. Please wait one minute before trying again.",
            token);
    };

    // Per-IP ceiling sized for labs behind one public address; AccountController also allows 10/minute per account
    options.AddPolicy("LoginPolicy", httpContext =>
    {
        string partitionKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "local";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 200,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
});

builder.Services.AddSingleton(PartitionedRateLimiter.Create<string, string>(key =>
    RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = 10,
        Window = TimeSpan.FromMinutes(1)
    })));

if (builder.Configuration.GetValue<bool>("Exams:AutoCloseExpired"))
    builder.Services.AddHostedService<ExpiredAttemptCloser>();

builder.Services.AddSingleton<SqlConnectionFactory>();
builder.Services.AddSingleton<SessionRevocationStore>();
builder.Services.AddScoped<SessionCookieEvents>();
builder.Services.AddScoped<AuthRepository>();
builder.Services.AddScoped<AcademicRepository>();
builder.Services.AddScoped<ExamRepository>();
builder.Services.AddScoped<ReportRepository>();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "ITIExamSystem.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = cookieSecurePolicy;
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        options.EventsType = typeof(SessionCookieEvents);
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AppRoles.Admin, p => p.RequireRole(AppRoles.Admin))
    .AddPolicy(AppRoles.Instructor, p => p.RequireRole(AppRoles.Instructor))
    .AddPolicy(AppRoles.Student, p => p.RequireRole(AppRoles.Student));

var app = builder.Build();

if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ITI_ADMIN_PASSWORD_HASH") ?? app.Configuration["AdminAccount:PasswordHash"]))
    app.Logger.LogWarning("No administrator password hash is configured, so administrator sign-in is disabled. See README, Getting Started.");

// Inline styles are still used by the views; scripts must come from this site only.
// Development also allows the hot-reload web socket.
string contentSecurityPolicy =
    "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
    "font-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'self'; " +
    "form-action 'self'; frame-ancestors 'none'" +
    (app.Environment.IsDevelopment() ? "; connect-src 'self' ws: wss: http://localhost:*" : "");

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Baseline security headers & cache protection for authenticated pages
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Content-Security-Policy"] = contentSecurityPolicy;
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

    context.Response.OnStarting(() =>
    {
        if (context.User.Identity?.IsAuthenticated == true &&
            !context.Request.Path.StartsWithSegments("/css") &&
            !context.Request.Path.StartsWithSegments("/js") &&
            !context.Request.Path.StartsWithSegments("/images"))
        {
            context.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
            context.Response.Headers["Pragma"] = "no-cache";
        }
        return Task.CompletedTask;
    });

    await next();
});

app.UseStatusCodePagesWithReExecute("/Home/Error");
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

public partial class Program { }
