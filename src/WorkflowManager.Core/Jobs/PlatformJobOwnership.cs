using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Core.Jobs;

/// <summary>
/// The rule that says who may schedule a job of the platform.
/// </summary>
/// <remarks>
/// The jobs of the platform - the dispatch of the events, the check of the service level,
/// the expiry of the gates - serve every tenant of the platform, so they are scheduled
/// by the host and under the reserved platform tenant. A job of an upper system - a
/// handler that carries no marker - is scheduled by the tenants, like any other job the
/// platform can run.
/// </remarks>
public sealed class PlatformJobOwnership(IEnumerable<IWorkflowJobHandler> handlers) : IPlatformJobOwnership
{
    public bool MaySchedule(string tenantId, string jobName) =>
        !IsPlatformInternal(jobName)
        || string.Equals(tenantId, BackgroundJobTenants.Platform, StringComparison.Ordinal);

    /// <summary>
    /// Whether the job of that name is one the platform runs for itself.
    /// </summary>
    private bool IsPlatformInternal(string jobName) =>
        handlers.Any(handler =>
            handler is IPlatformInternalJobHandler
            && string.Equals(handler.JobName, jobName, StringComparison.Ordinal));
}
