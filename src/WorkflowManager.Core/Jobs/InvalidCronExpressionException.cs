namespace WorkflowManager.Core.Jobs;

/// <summary>
/// The cron expression of a job is not one the scheduler can run.
/// </summary>
/// <remarks>
/// The scheduler knows the dialect of its own cron expressions, so it is the one that
/// refuses them. The exception says which expression was refused, so the request that
/// carried it can be answered with the field that was wrong.
/// </remarks>
public sealed class InvalidCronExpressionException : Exception
{
    public InvalidCronExpressionException(string cronExpression, Exception? innerException = null)
        : base($"The cron expression '{cronExpression}' is not a valid cron expression.", innerException)
    {
        CronExpression = cronExpression;
    }

    /// <summary>The cron expression the scheduler refused.</summary>
    public string CronExpression { get; }
}
