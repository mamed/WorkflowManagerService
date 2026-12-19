using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Jobs;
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

    /// <summary>
    /// The cron expression of a recurring job. Without one the job runs once: now, or
    /// after the delay.
    /// </summary>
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

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        // A job without a delay and without a cron expression runs at once: it is
        // enqueued and the workers pick it up. A negative delay would be a job that
        // should have run in the past, so it is refused.
        if (Delay is { } delay && delay < TimeSpan.Zero)
        {
            yield return new ValidationFailure(nameof(Delay), "A delay cannot be negative.");
        }
    }
}

public sealed record ScheduleJobResponse(string JobId, BackgroundJobStatus Status);

public sealed class ScheduleJobHandler(
    IBackgroundJobScheduler scheduler,
    IWorkflowJobCatalog catalog,
    IPlatformJobOwnership ownership)
    : IRequestHandler<ScheduleJobRequest, ScheduleJobResponse>
{
    public async Task<ScheduleJobResponse> HandleAsync(
        ScheduleJobRequest request,
        CancellationToken cancellationToken)
    {
        // A job nobody can run is refused here: the scheduler would accept it and the
        // worker would fail with it, again and again, long after the caller was told
        // that the job was scheduled.
        if (!catalog.Knows(request.JobName))
        {
            throw new ValidationException(
                [
                    new ValidationFailure(
                        nameof(ScheduleJobRequest.JobName),
                        $"There is no job named '{request.JobName}'."),
                ]);
        }

        // The jobs of the platform serve every tenant of the platform, so they are the
        // host's business: a tenant that scheduled one would run the work of the
        // platform in the name of its own tenant, and the owner of the job would say
        // that the work belongs to it. The rule itself is in Core, so the request and
        // the scheduler ask the same question.
        if (!ownership.MaySchedule(request.TenantId, request.JobName))
        {
            throw new ValidationException(
                [
                    new ValidationFailure(
                        nameof(ScheduleJobRequest.JobName),
                        PlatformInternalJobException.MessageOf(request.JobName)),
                ]);
        }

        // The tenant of the request is the tenant that owns the job: the scheduler keeps
        // it with the job, so another tenant can neither read it nor cancel it.
        var jobId = !string.IsNullOrWhiteSpace(request.CronExpression)
            ? await ScheduleRecurringAsync(request, cancellationToken)
            : request.Delay is not null
                ? await scheduler.ScheduleAsync(
                    request.TenantId,
                    request.JobName,
                    request.Payload,
                    request.Delay.Value,
                    cancellationToken)
                : await scheduler.EnqueueAsync(
                    request.TenantId,
                    request.JobName,
                    request.Payload,
                    cancellationToken);

        var status = await scheduler.GetStatusAsync(request.TenantId, jobId, cancellationToken);

        return new ScheduleJobResponse(jobId, status);
    }

    /// <summary>
    /// Schedules a recurring job.
    /// </summary>
    /// <remarks>
    /// The scheduler knows the cron expressions it can run, so it is the one that refuses
    /// them. The refusal is a fact about the request, so it is answered as one.
    /// </remarks>
    private async Task<string> ScheduleRecurringAsync(
        ScheduleJobRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await scheduler.ScheduleRecurringAsync(
                request.TenantId,
                request.JobName,
                request.CronExpression!,
                request.Payload,
                cancellationToken);
        }
        catch (InvalidCronExpressionException)
        {
            throw new ValidationException(
                [
                    new ValidationFailure(
                        nameof(ScheduleJobRequest.CronExpression),
                        "The cron expression is not a valid cron expression."),
                ]);
        }
    }
}
