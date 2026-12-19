using WorkflowManager.Core.Abstractions;

namespace WorkflowManager.Core.Jobs;

/// <summary>
/// A job the platform runs for itself, and not for a tenant.
/// </summary>
/// <remarks>
/// The jobs of the platform - the dispatch of the events, the check of the service level,
/// the expiry of the gates - serve every tenant of the platform. They are scheduled by
/// the host and under the reserved platform tenant, and a tenant may not schedule them.
/// <para>
/// A handler that does not carry this marker is a job of an upper system: it is
/// scheduled by the tenants, like any other job the platform can run.
/// </para>
/// </remarks>
public interface IPlatformInternalJobHandler : IWorkflowJobHandler
{
}
