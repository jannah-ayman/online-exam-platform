using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ITIExamSystem.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ITIExamSystem.Tests;

public sealed class WebSecurityIntegrationTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public WebSecurityIntegrationTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/Admin/Dashboard")]
    [InlineData("/Admin/Reports")]
    [InlineData("/Instructor/Dashboard")]
    [InlineData("/Instructor/Topics")]
    [InlineData("/Student/Dashboard")]
    [InlineData("/Student/Grades")]
    [InlineData("/Account/Profile")]
    public async Task UnauthenticatedRequests_ToProtectedAreas_RedirectToLoginWithSecurityHeaders(string path)
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("strict-origin-when-cross-origin", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Fact]
    public async Task LoginPage_ReturnsOkWithAntiforgeryFormAndNoTopbarPassword()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/Account/Login");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Sign In to ITI Exam Portal", html, StringComparison.Ordinal);
        Assert.Contains("__RequestVerificationToken", html, StringComparison.Ordinal);
        Assert.DoesNotContain("ChangePassword", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PostWithoutAntiforgeryToken_IsRejectedWithBadRequest()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = "test@iti.gov.eg",
            ["Password"] = "AnyPass#2026"
        });

        var response = await client.PostAsync("/Account/Login", content);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_LimitsAttemptsPerAccountWithoutBlockingOtherAccountsOnSameAddress()
    {
        await using var factory = CreateRoleFactory(services =>
        {
            services.PostConfigure<MvcOptions>(o => o.Filters.Clear());
            services.AddSingleton(CreateUnreachableDatabase());
        });
        using var client = factory.CreateClient();

        async Task<HttpStatusCode> SignInAsync(string email)
        {
            using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["Email"] = email, ["Password"] = "wrong" });
            return (await client.PostAsync("/Account/Login", form)).StatusCode;
        }

        // "a@b" fails e-mail validation in the repository, so no attempt waits for a database connection
        for (int i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.OK, await SignInAsync("a@b"));

        Assert.Equal(HttpStatusCode.TooManyRequests, await SignInAsync("A@B"));
        Assert.Equal(HttpStatusCode.OK, await SignInAsync("c@d"));
    }

    [Fact]
    public async Task Pages_SendContentSecurityPolicyAndContainNoInlineScripts()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/Account/Login");

        Assert.Contains("script-src 'self';", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private static SqlConnectionFactory CreateUnreachableDatabase() =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Server=tcp:127.0.0.1,1;Database=x;User Id=x;Password=x;Connect Timeout=1;ConnectRetryCount=0"
            })
            .Build());

    [Fact]
    public async Task UnknownUrl_ShowsFriendlyPageWithNotFoundStatus()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/no-such-page");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Return to Dashboard", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SqlFailureDuringPostLookup_RedirectsHomeInsteadOfCrashing()
    {
        await using var customFactory = CreateRoleFactory(services =>
        {
            services.PostConfigure<MvcOptions>(o => o.Filters.Clear());
            services.AddSingleton(CreateUnreachableDatabase());
        });
        using var client = customFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add("X-Test-Role", "Student");

        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["examId"] = "1" });
        var response = await client.PostAsync("/Student/Exams/Start", content);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData("Student", "/Admin/Dashboard")]
    [InlineData("Student", "/Instructor/Questions")]
    [InlineData("Instructor", "/Admin/Students")]
    [InlineData("Instructor", "/Student/Dashboard")]
    [InlineData("Admin", "/Student/Dashboard")]
    public async Task CrossRoleRequests_AreBlockedByAreaAuthorizationPolicies(string callerRole, string forbiddenPath)
    {
        await using var customFactory = CreateRoleFactory();

        using var client = customFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
        client.DefaultRequestHeaders.Add("X-Test-Role", callerRole);

        var response = await client.GetAsync(forbiddenPath);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString() ?? "", StringComparison.OrdinalIgnoreCase);
    }

    private WebApplicationFactory<Program> CreateRoleFactory(Action<IServiceCollection>? configure = null) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = TestRoleAuthHandler.SchemeName;
                options.DefaultChallengeScheme = TestRoleAuthHandler.SchemeName;
                options.DefaultForbidScheme = TestRoleAuthHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, TestRoleAuthHandler>(
                TestRoleAuthHandler.SchemeName, _ => { });
            configure?.Invoke(services);
        }));

    private sealed class TestRoleAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "TestRoleScheme";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue("X-Test-Role", out var roleValues))
                return Task.FromResult(AuthenticateResult.NoResult());

            string role = roleValues.ToString();
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "99"),
                new Claim(ClaimTypes.Name, "Test User"),
                new Claim(ClaimTypes.Email, "test@iti.gov.eg"),
                new Claim(ClaimTypes.Role, role)
            };

            var identity = new ClaimsIdentity(claims, SchemeName);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
