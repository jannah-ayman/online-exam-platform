using System.Runtime.CompilerServices;

namespace ITIExamSystem.Tests;

internal static class TestHostSetup
{
    // The web host reads the real appsettings.json: never let a test run write grades through the background job
    [ModuleInitializer]
    internal static void DisableAutoClose() =>
        Environment.SetEnvironmentVariable("Exams__AutoCloseExpired", "false");
}
