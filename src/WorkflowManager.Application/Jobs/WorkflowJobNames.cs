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
    /// The job that carries the mail of the CMS out to the relay.
    /// </summary>
    /// <remarks>
    /// The outbox of the mail is a table of the CMS, and it is not the outbox of the
    /// platform: it has its own table, its own states and its own rule of the retry.
    /// </remarks>
    public const string EmailOutboxDispatch = "email-outbox.dispatch";

    /// <summary>
    /// The job that checks the service level of the workflows and reports the ones that
    /// are late.
    /// </summary>
    public const string SlaCheck = "sla.check";

    /// <summary>
    /// The job that escalates the tasks whose deadline has passed.
    /// </summary>
    /// <remarks>
    /// A task that is late is handed to the manager of the officer who holds it, so the
    /// manager answers for the work that was not done in time.
    /// </remarks>
    public const string TaskEscalation = "task.escalation";

    /// <summary>
    /// The job that ends the gates that waited for their deadline.
    /// </summary>
    public const string ApprovalExpiry = "approval.expiry";

    /// <summary>
    /// The job that gives the hidden items back when the moment of their return has passed.
    /// </summary>
    /// <remarks>
    /// The hidden box is a flag and not a state: an item that is hidden comes back by
    /// itself when the moment the caller named has passed, and this job is what gives it
    /// back.
    /// </remarks>
    public const string CorrespondenceHiddenRestore = "correspondence.hidden.restore";

    /// <summary>
    /// The job that removes the diagnostic logs that are too old to keep.
    /// </summary>
    /// <remarks>
    /// The trail of the platform is a table of its own, and it grew for ever: nobody
    /// removed the logs that were too old to keep. This job is the one that does.
    /// </remarks>
    public const string LogRetention = "logs.retention";

    /// <summary>
    /// The job that drives the engine again for the workflows whose drive is still open.
    /// </summary>
    /// <remarks>
    /// The platform commits its decision first and drives the engine afterwards: a drive
    /// that failed leaves the platform committed and the workflow of the engine waiting
    /// for a step that is not coming. This job is what drives it again.
    /// </remarks>
    public const string EngineSync = "engine.sync";

    /// <summary>
    /// The job that keeps the partitions of the audit trail in step with the calendar.
    /// </summary>
    /// <remarks>
    /// The trail is split into one partition per month, and a month that has no partition
    /// collects its records where they cannot be moved afterwards. The run that brings the
    /// schema up creates the partitions, but the calendar moves on: this job is the one
    /// that keeps the window ahead of the present, and it is the one that says when the
    /// partition that takes what no month takes receives a record.
    /// </remarks>
    public const string AuditPartitionMaintenance = "audit.partition-maintenance";
}
