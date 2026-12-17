using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Jobs;

/// <summary>
/// Schedules a one-off, delayed or recurring background job.
/// </summary>
public sealed record ScheduleJobRequest
    : IRequest<ScheduleJobResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string JobName { get; init; } = string.Empty;

    public IReadOnlyDictionary<string, string?> Payload { get; init; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>Delay for a one-off job. Ignored when <see cref="CronExpression"/> is set.</summary>
    public TimeSpan? Delay { get; init; }

    public string? CronExpression { get; init; }

    public string TenantId { get; init; } = string.Empty;

    public string Action => "Workflow.Job.Schedule";

    public string ResourceType => "BackgroundJob";

    public string ResourceId => JobName;

    public string RequiredPermission => PermissionKey.WorkflowJobManage.Value;

    public ResourceScope Scope => ResourceScope.Domain;

    /// <summary>
    /// The record says which job was scheduled and when it runs.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["jobName"] = JobName,
            ["cronExpression"] = CronExpression ?? string.Empty,
            ["delay"] = Delay?.ToString("c", CultureInfo.InvariantCulture) ?? string.Empty,
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(JobName))
        {
            yield return new ValidationFailure(nameof(JobName), "A job name is required.");
        }

        if (Delay is null && string.IsNullOrWhiteSpace(CronExpression))
        {
            yield return new ValidationFailure(nameof(CronExpression), "A delay or a cron expression is required.");
        }
    }
}

public sealed record ScheduleJobResponse(string JobId, BackgroundJobStatus Status);

public sealed class ScheduleJobHandler(IBackgroundJobScheduler scheduler)
    : IRequestHandler<ScheduleJobRequest, ScheduleJobResponse>
{
    public async Task<ScheduleJobResponse> HandleAsync(
        ScheduleJobRequest request,
        CancellationToken cancellationToken)
    {
        var jobId = request.CronExpression is not null
            ? await scheduler.ScheduleRecurringAsync(
                request.JobName,
                request.CronExpression,
                request.Payload,
                cancellationToken)
            : request.Delay is not null
                ? await scheduler.ScheduleAsync(
                    request.JobName,
                    request.Payload,
                    request.Delay.Value,
                    cancellationToken)
                : await scheduler.EnqueueAsync(request.JobName, request.Payload, cancellationToken);

        var status = await scheduler.GetStatusAsync(jobId, cancellationToken);

        return new ScheduleJobResponse(jobId, status);
    }
}
