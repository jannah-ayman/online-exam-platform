using ITIExamSystem.Core.Helpers;
using ITIExamSystem.Infrastructure.Data;
using ITIExamSystem.Infrastructure.Repositories;

namespace ITIExamSystem.Web;

/// <summary>
/// Closes attempts that can no longer be submitted, using the same procedure as the manual button.
/// Turn it off with "Exams:AutoCloseExpired": false.
/// </summary>
public sealed class ExpiredAttemptCloser(
    IServiceScopeFactory scopes,
    ILogger<ExpiredAttemptCloser> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await CloseExpiredAsync();
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Automatic closing of expired attempts failed; retrying on the next cycle");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    private async Task CloseExpiredAsync()
    {
        using var scope = scopes.CreateScope();
        var examRepo = scope.ServiceProvider.GetRequiredService<ExamRepository>();
        var serverNow = await scope.ServiceProvider.GetRequiredService<SqlConnectionFactory>().GetServerTimeAsync();

        foreach (var exam in await examRepo.GetExamsAsync())
        {
            if (exam.Start_Date > serverNow || exam.SubmittedStudents >= exam.RegisteredStudents)
                continue;

            try
            {
                int closed = await examRepo.CloseUnsubmittedExamsAsync(exam.ExamID, ExamTimerCalculator.DefaultGraceMinutes);
                if (closed > 0)
                    logger.LogInformation("AUDIT [AutoCloseExpired] ExamID={ExamID}, Closed={Closed}", exam.ExamID, closed);
            }
            catch (Exception ex)
            {
                // One failing exam must not keep the others open
                logger.LogWarning(ex, "Automatic closing failed for exam {ExamID}; retrying on the next cycle", exam.ExamID);
            }
        }
    }
}
