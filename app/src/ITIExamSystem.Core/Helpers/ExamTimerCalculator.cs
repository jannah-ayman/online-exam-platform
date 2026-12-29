namespace ITIExamSystem.Core.Helpers;

public static class ExamTimerCalculator
{
    public const int DefaultGraceMinutes = 5;
    public static readonly TimeSpan SubmitSafetyMargin = TimeSpan.FromSeconds(15);

    public static DateTime ComputePersonalDeadline(DateTime? startTime, int durationMinutes, DateTime windowEnd)
    {
        if (!startTime.HasValue)
            return windowEnd;

        DateTime byDuration = startTime.Value.AddMinutes(Math.Max(1, durationMinutes));
        return byDuration < windowEnd ? byDuration : windowEnd;
    }

    /// <summary>
    /// Personal deadline shown to the student. SQL rejects answers once the window ends, so an attempt
    /// capped by the window must auto-submit slightly early or its answers would be lost.
    /// </summary>
    public static DateTime ComputeAutoSubmitDeadline(DateTime startTime, int durationMinutes, DateTime windowEnd)
    {
        DateTime deadline = ComputePersonalDeadline(startTime, durationMinutes, windowEnd);
        DateTime latestSafe = windowEnd - SubmitSafetyMargin;
        return deadline < latestSafe ? deadline : latestSafe;
    }

    public static DateTime ComputeSubmissionCutoff(
        DateTime? startTime,
        int durationMinutes,
        DateTime windowEnd,
        int graceMinutes = DefaultGraceMinutes)
    {
        if (!startTime.HasValue)
            return windowEnd;

        int clampedGrace = Math.Clamp(graceMinutes, 0, 60);
        DateTime withGrace = startTime.Value.AddMinutes(Math.Max(1, durationMinutes) + clampedGrace);
        return withGrace < windowEnd ? withGrace : windowEnd;
    }

    public static bool IsAttemptExpired(
        DateTime serverNow,
        DateTime? startTime,
        DateTime? submitTime,
        int durationMinutes,
        DateTime windowEnd,
        int graceMinutes = DefaultGraceMinutes)
    {
        if (submitTime.HasValue)
            return false;

        if (serverNow > windowEnd)
            return true;

        if (!startTime.HasValue)
            return false;

        return serverNow > ComputeSubmissionCutoff(startTime, durationMinutes, windowEnd, graceMinutes);
    }

    public static int CalculateRemainingSeconds(DateTime serverNow, DateTime deadline)
    {
        if (deadline <= serverNow)
            return 0;

        double diff = (deadline - serverNow).TotalSeconds;
        return diff > int.MaxValue ? int.MaxValue : (int)Math.Ceiling(diff);
    }
}
