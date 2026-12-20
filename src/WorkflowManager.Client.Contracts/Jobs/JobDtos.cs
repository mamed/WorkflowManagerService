namespace WorkflowManager.Client.Contracts.Jobs;

/// <summary>
/// The state of a background job.
/// </summary>
public enum BackgroundJobStatus
{
    Unknown = 0,
    Scheduled = 1,
    Enqueued = 2,
    Succeeded = 3,
    Failed = 4,
    Deleted = 5,
}

/// <summary>
/// Schedules a background job.
/// </summary>
public sealed record ScheduleJobRequest
{
    public string JobName { get; init; } = string.Empty;

    public IReadOnlyDictionary<string, string?> Payload { get; init; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>Delay of a one-off job. Ignored when a cron expression is set.</summary>
    public TimeSpan? Delay { get; init; }

    public string? CronExpression { get; init; }

    public string TenantId { get; init; } = string.Empty;
}

public sealed record ScheduleJobResponse(string JobId, BackgroundJobStatus Status);

/// <summary>
/// Reads the state of a background job.
/// </summary>
public sealed record GetJobStatusRequest
{
    public string JobId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;
}

public sealed record GetJobStatusResponse(string JobId, BackgroundJobStatus Status);

/// <summary>
/// Cancels a background job of the tenant that scheduled it.
/// </summary>
public sealed record CancelJobRequest
{
    public string JobId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;
}

public sealed record CancelJobResponse(string JobId, bool Cancelled);
