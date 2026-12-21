using Microsoft.Extensions.Logging;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The job that removes the diagnostic logs that are too old to keep.
/// </summary>
/// <remarks>
/// The trail of the platform grew for ever: the table of the logs held hundreds of
/// thousands of rows after a few days of operation, and nobody removed them. The job is a
/// job of the platform - it serves every tenant of the platform and not one of them - so
/// the host schedules it and a tenant may not.
/// </remarks>
public sealed class LogRetentionJobHandler(
    IDiagnosticLogStore store,
    IClock clock,
    ILogger<LogRetentionJobHandler> logger)
    : IPlatformInternalJobHandler
{
    /// <summary>How many days a log is kept, when the deployment says nothing else.</summary>
    public const int DefaultRetentionDays = 14;

    /// <summary>The shortest window a deployment may ask for.</summary>
    public const int MinimumRetentionDays = 1;

    /// <summary>The longest window a deployment may ask for (ten years).</summary>
    public const int MaxRetentionDays = 3650;

    public string JobName => WorkflowJobNames.LogRetention;

    public async Task ExecuteAsync(
        IReadOnlyDictionary<string, string?> payload,
        CancellationToken cancellationToken)
    {
        var days = ReadRetentionDays(payload);

        var cutoff = clock.UtcNow.AddDays(-days).UtcDateTime;

        var removed = await store.RemoveOlderThanAsync(cutoff, cancellationToken);

        logger.LogInformation(
            "{Count} diagnostic log(s) older than {Days} day(s) were removed.",
            removed,
            days);
    }

    /// <summary>
    /// The window the deployment asked for, in days.
    /// </summary>
    /// <remarks>
    /// A window that is not a number of days is not a window: the job falls back to the
    /// one of the platform, and a window of less than a day is raised to a day - a
    /// deployment must not be able to empty the trail of the platform by accident.
    /// </remarks>
    private static int ReadRetentionDays(IReadOnlyDictionary<string, string?> payload)
    {
        if (payload.TryGetValue("retentionDays", out var value)
            && int.TryParse(value, out var days))
        {
            return Math.Clamp(days, MinimumRetentionDays, MaxRetentionDays);
        }

        return DefaultRetentionDays;
    }
}
