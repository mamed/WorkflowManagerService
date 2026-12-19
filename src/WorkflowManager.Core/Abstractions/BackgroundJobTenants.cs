namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// The tenants of the background jobs.
/// </summary>
public static class BackgroundJobTenants
{
    /// <summary>
    /// The tenant of the jobs the platform schedules for itself.
    /// </summary>
    /// <remarks>
    /// The jobs of the platform - the dispatch of the events, the check of the service
    /// level, the expiry of the gates - serve every tenant of the platform and belong to
    /// none of them. They carry the reserved platform tenant, so no tenant can read their
    /// status and no tenant can cancel them.
    /// </remarks>
    public const string Platform = "__platform__";
}
