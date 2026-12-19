namespace WorkflowManager.Core.Jobs;

/// <summary>
/// A job of the platform was scheduled by a tenant.
/// </summary>
/// <remarks>
/// The jobs of the platform serve every tenant, so they are scheduled by the host and
/// under the reserved platform tenant. A tenant that schedules one runs the work of the
/// platform in the name of its own tenant, and the owner of the job says that the work
/// belongs to it. The exception says which job was refused and who asked for it; the
/// wording it carries is the wording of the request as well, so the two paths answer the
/// same way.
/// </remarks>
public sealed class PlatformInternalJobException : Exception
{
    /// <summary>
    /// The field of the request that was wrong: the name of the job.
    /// </summary>
    public const string Field = "JobName";

    public PlatformInternalJobException(string jobName, string tenantId)
        : base(MessageOf(jobName))
    {
        JobName = jobName;
        TenantId = tenantId;
    }

    /// <summary>The job of the platform that was refused.</summary>
    public string JobName { get; }

    /// <summary>The tenant that asked for it.</summary>
    public string TenantId { get; }

    /// <summary>
    /// The wording of the refusal. The tenant is not part of it: the caller knows who it
    /// is, and the tenant of a refusal does not belong in the answer.
    /// </summary>
    public static string MessageOf(string jobName) =>
        $"The job '{jobName}' is a job of the platform and cannot be scheduled by a tenant.";
}
