namespace WorkflowManager.Application.Jobs;

/// <summary>
/// The names of the jobs the platform runs.
/// </summary>
public static class WorkflowJobNames
{
    /// <summary>
    /// The job that carries the events of the platform out to the clients.
    /// </summary>
    /// <remarks>
    /// The events are written in the transaction of the request that raised them, and
    /// this job is what carries them out. It is the first job of the platform: the
    /// scheduler runs the jobs of the platform behind this name.
    /// </remarks>
    public const string OutboxDispatch = "outbox.dispatch";

    /// <summary>
    /// The job that checks the service level of the workflows and reports the ones that
    /// are late.
    /// </summary>
    public const string SlaCheck = "sla.check";

    /// <summary>
    /// The job that ends the gates that waited for their deadline.
    /// </summary>
    public const string ApprovalExpiry = "approval.expiry";
}
