namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Who may schedule a job of the platform.
/// </summary>
/// <remarks>
/// The jobs of the platform serve every tenant of the platform, so they are the host's
/// business: only the platform schedules them, under the reserved platform tenant. The
/// rule is asked of this port, so the request and the scheduler answer the same way.
/// </remarks>
public interface IPlatformJobOwnership
{
    /// <summary>
    /// Whether the tenant may schedule the job of that name.
    /// </summary>
    /// <param name="tenantId">The tenant that asks for the job.</param>
    /// <param name="jobName">The name of the job.</param>
    bool MaySchedule(string tenantId, string jobName);
}
