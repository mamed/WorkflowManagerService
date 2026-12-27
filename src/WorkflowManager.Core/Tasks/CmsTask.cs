using WorkflowManager.Core.Correspondences;

namespace WorkflowManager.Core.Tasks;

/// <summary>
/// A unit of work of an officer: one item, one job, one deadline.
/// </summary>
/// <remarks>
/// The row is the one of Annex B of the frozen baseline (D16): <c>cms_tasks</c>. The
/// platform stores it and serves it, and the names of the tables of the CMS are written
/// down in the CMS itself.
/// <para>
/// A task is <strong>held</strong> by one officer at a time. The claim is the moment the
/// task changes hands, and it is refused when another officer already holds it: two
/// officers that claim the same task at the same moment do not both hold it, and the
/// loser is told that the task is taken.
/// </para>
/// <para>
/// The state of the service level is <strong>computed</strong> and never stored: a
/// deadline passes without a write, so a stored state would lie between two writes.
/// </para>
/// </remarks>
public sealed class CmsTask
{
    /// <summary>The longest title a task may carry.</summary>
    public const int TitleMaxLength = 200;

    private CmsTask(
        Guid id,
        string tenantId,
        string title,
        Guid? correspondenceId,
        Guid? workflowInstanceId,
        string? assigneeUserId,
        string? assigneeGroupId,
        CmsTaskStatus status,
        DateTimeOffset? dueAtUtc,
        CorrespondenceClassification classification,
        string createdBy,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        DateTimeOffset? escalatedAtUtc,
        int rowVersion)
    {
        Id = id;
        TenantId = tenantId;
        Title = title;
        CorrespondenceId = correspondenceId;
        WorkflowInstanceId = workflowInstanceId;
        AssigneeUserId = assigneeUserId;
        AssigneeGroupId = assigneeGroupId;
        Status = status;
        DueAtUtc = dueAtUtc;
        Classification = classification;
        CreatedBy = createdBy;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = updatedAtUtc;
        EscalatedAtUtc = escalatedAtUtc;
        RowVersion = rowVersion;
    }

    /// <summary>The identity of the task.</summary>
    public Guid Id { get; }

    /// <summary>The tenant the task belongs to.</summary>
    public string TenantId { get; }

    /// <summary>What the task is about, in the words of the officer who raised it.</summary>
    public string Title { get; }

    /// <summary>The item the task is about, when it is about one.</summary>
    public Guid? CorrespondenceId { get; }

    /// <summary>The instance of the workflow the task belongs to, when it belongs to one.</summary>
    public Guid? WorkflowInstanceId { get; }

    /// <summary>The officer who holds the task, when it is held by one.</summary>
    public string? AssigneeUserId { get; private set; }

    /// <summary>The team the task belongs to, when it belongs to one.</summary>
    public string? AssigneeGroupId { get; }

    /// <summary>The state of the task.</summary>
    public CmsTaskStatus Status { get; private set; }

    /// <summary>The deadline of the task, when it has one.</summary>
    public DateTimeOffset? DueAtUtc { get; }

    /// <summary>The level of sensitivity of the task.</summary>
    public CorrespondenceClassification Classification { get; }

    /// <summary>The officer who raised the task.</summary>
    public string CreatedBy { get; }

    /// <summary>The moment the task was raised.</summary>
    public DateTimeOffset CreatedAtUtc { get; }

    /// <summary>The moment the task was changed for the last time.</summary>
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// The moment the task was escalated to the manager of the officer who held it.
    /// </summary>
    /// <remarks>
    /// The marker is what stops the escalation from climbing the chart of the
    /// organisation: a task that was escalated is escalated once, and the manager of the
    /// manager is not the next one to answer for it.
    /// </remarks>
    public DateTimeOffset? EscalatedAtUtc { get; private set; }

    /// <summary>
    /// The token of the row: a write that lost the race against another request is
    /// refused instead of overwriting the change of the other one.
    /// </summary>
    public int RowVersion { get; private set; }

    /// <summary>
    /// A task of the queue of an officer.
    /// </summary>
    /// <remarks>
    /// The task belongs to a **team** (the queue it is in) and it is held by **at most
    /// one officer**: a task of a team that a member takes keeps its team — it is still
    /// the work of the team — and gains a holder.
    /// <para>
    /// The identity of the task is minted here and not by the caller: the domain mints
    /// the identity of everything it owns.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The title is empty, or the tenant or the officer who raised the task is empty.
    /// </exception>
    public static CmsTask Create(
        string tenantId,
        string title,
        Guid? correspondenceId,
        Guid? workflowInstanceId,
        string? assigneeUserId,
        string? assigneeGroupId,
        DateTimeOffset? dueAtUtc,
        CorrespondenceClassification classification,
        string createdBy,
        DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentException.ThrowIfNullOrWhiteSpace(createdBy);

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("A task needs a title.", nameof(title));
        }

        if (title.Trim().Length > TitleMaxLength)
        {
            throw new ArgumentException(
                $"The title of a task is at most {TitleMaxLength} characters long.",
                nameof(title));
        }

        return new CmsTask(
            Guid.NewGuid(),
            tenantId.Trim(),
            title.Trim(),
            correspondenceId,
            workflowInstanceId,
            TheNameOf(assigneeUserId),
            TheNameOf(assigneeGroupId),
            // A task that is given to an officer is held by that officer from the start:
            // a task of nobody is open, and a task that was given is claimed.
            TheNameOf(assigneeUserId) is null ? CmsTaskStatus.Open : CmsTaskStatus.Claimed,
            dueAtUtc,
            classification,
            createdBy.Trim(),
            now,
            now,
            null,
            0);
    }

    /// <summary>
    /// The name of an officer or of a team, and nothing when there is none.
    /// </summary>
    /// <remarks>
    /// A name of white space is no name: a task that is held by nobody is a task of
    /// nobody, and a task whose holder is the empty string is a task of nobody with a
    /// holder.
    /// </remarks>
    private static string? TheNameOf(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// The row of the task, as it comes back from the store.
    /// </summary>
    public static CmsTask Restore(
        Guid id,
        string tenantId,
        string title,
        Guid? correspondenceId,
        Guid? workflowInstanceId,
        string? assigneeUserId,
        string? assigneeGroupId,
        CmsTaskStatus status,
        DateTimeOffset? dueAtUtc,
        CorrespondenceClassification classification,
        string createdBy,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc,
        DateTimeOffset? escalatedAtUtc,
        int rowVersion) =>
        new(
            id,
            tenantId,
            title,
            correspondenceId,
            workflowInstanceId,
            assigneeUserId,
            assigneeGroupId,
            status,
            dueAtUtc,
            classification,
            createdBy,
            createdAtUtc,
            updatedAtUtc,
            escalatedAtUtc,
            rowVersion);

    /// <summary>
    /// The officer takes the task.
    /// </summary>
    /// <remarks>
    /// A task that nobody holds is taken by the officer who asks for it. A task that
    /// another officer holds is refused with
    /// <see cref="TaskAlreadyClaimedException"/>: the queue of the officers is a queue,
    /// and a task is taken once.
    /// <para>
    /// A task that the officer already holds moves to <c>in_progress</c>: the officer
    /// takes the task and then picks the work up, and the two are two moments of the
    /// same work.
    /// </para>
    /// </remarks>
    /// <exception cref="TaskAlreadyClaimedException">
    /// Another officer holds the task.
    /// </exception>
    /// <exception cref="TaskClosedException">
    /// The task is over.
    /// </exception>
    /// <exception cref="TaskAlreadyClaimedException">
    /// Another officer holds the task.
    /// </exception>
    public void Claim(string actorUserId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);

        if (Status is CmsTaskStatus.Completed or CmsTaskStatus.Cancelled)
        {
            throw new TaskClosedException("A task that is over cannot be claimed.");
        }

        if (AssigneeUserId is not null && !string.Equals(AssigneeUserId, actorUserId, StringComparison.Ordinal))
        {
            throw new TaskAlreadyClaimedException(
                "The task is held by another officer.",
                AssigneeUserId);
        }

        if (string.Equals(AssigneeUserId, actorUserId, StringComparison.Ordinal))
        {
            // The officer already holds the task: the officer picks the work up.
            if (Status == CmsTaskStatus.Claimed)
            {
                Status = CmsTaskStatus.InProgress;
                UpdatedAtUtc = now;
            }

            return;
        }

        AssigneeUserId = actorUserId.Trim();
        Status = CmsTaskStatus.Claimed;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// The officer gives the task back to the queue.
    /// </summary>
    /// <remarks>
    /// Only the officer who holds the task may give it back: a task that nobody holds
    /// is already in the queue, and a task that another officer holds is not the caller's
    /// to release.
    /// </remarks>
    /// <exception cref="TaskClosedException">
    /// The task is over.
    /// </exception>
    /// <exception cref="TaskNotHeldException">
    /// The task is not held by the caller.
    /// </exception>
    public void Release(string actorUserId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);

        if (Status is CmsTaskStatus.Completed or CmsTaskStatus.Cancelled)
        {
            throw new TaskClosedException("A task that is over cannot be released.");
        }

        if (AssigneeUserId is null)
        {
            throw new TaskNotHeldException("The task is not held by anybody.");
        }

        if (!string.Equals(AssigneeUserId, actorUserId, StringComparison.Ordinal))
        {
            throw new TaskNotHeldException("The task is held by another officer.");
        }

        AssigneeUserId = null;
        Status = CmsTaskStatus.Open;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// The officer is done with the task.
    /// </summary>
    /// <remarks>
    /// Only the officer who holds the task may complete it, and a task that is over is
    /// not completed twice.
    /// </remarks>
    /// <exception cref="TaskClosedException">
    /// The task is over.
    /// </exception>
    /// <exception cref="TaskNotHeldException">
    /// The task is not held by the caller.
    /// </exception>
    public void Complete(string actorUserId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);

        if (Status is CmsTaskStatus.Completed or CmsTaskStatus.Cancelled)
        {
            throw new TaskClosedException("A task that is over cannot be completed.");
        }

        if (AssigneeUserId is null)
        {
            throw new TaskNotHeldException("The task is not held by anybody.");
        }

        if (!string.Equals(AssigneeUserId, actorUserId, StringComparison.Ordinal))
        {
            throw new TaskNotHeldException("The task is held by another officer.");
        }

        Status = CmsTaskStatus.Completed;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// The task is handed to the manager of the officer who holds it, because its
    /// deadline has passed.
    /// </summary>
    /// <remarks>
    /// The escalation moves the task to the manager: the officer who was late stays the
    /// one the trail names, and the manager gets the task that is late. The task is
    /// escalated **once**: the marker of the escalation stops it from climbing the chart
    /// of the organisation.
    /// </remarks>
    /// <exception cref="TaskClosedException">
    /// The task is over.
    /// </exception>
    /// <exception cref="TaskNotHeldException">
    /// The manager of the task already holds it.
    /// </exception>
    /// <exception cref="TaskAlreadyEscalatedException">
    /// The task was escalated already.
    /// </exception>
    /// <summary>
    /// The task is cancelled: the work of it will not be done.
    /// </summary>
    /// <remarks>
    /// A task whose approval was refused is cancelled: the work of the task was not
    /// approved, and a task that waits for ever is a task that nobody ends.
    /// </remarks>
    /// <exception cref="TaskClosedException">
    /// The task is over already.
    /// </exception>
    public void Cancel(string actorUserId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);

        if (IsClosed)
        {
            throw new TaskClosedException("A task that is over cannot be cancelled.");
        }

        Status = CmsTaskStatus.Cancelled;
        UpdatedAtUtc = now;
    }

    public void Escalate(string managerUserId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(managerUserId);

        if (Status is CmsTaskStatus.Completed or CmsTaskStatus.Cancelled)
        {
            throw new TaskClosedException("A task that is over cannot be escalated.");
        }

        if (string.Equals(AssigneeUserId, managerUserId, StringComparison.Ordinal))
        {
            throw new TaskEscalationRefusedException("The manager of the task already holds it.");
        }

        if (EscalatedAtUtc is not null)
        {
            // The task was escalated already: the escalation climbs one level and not
            // the whole chart of the organisation.
            throw new TaskAlreadyEscalatedException("The task was escalated already.");
        }

        AssigneeUserId = managerUserId.Trim();
        EscalatedAtUtc = now;

        // The manager takes the task as it was: a task that was in progress is in
        // progress with the manager.
        if (Status == CmsTaskStatus.Open)
        {
            Status = CmsTaskStatus.Claimed;
        }

        UpdatedAtUtc = now;
    }

    /// <summary>
    /// The state of the service level of the task, at a moment.
    /// </summary>
    public TaskSlaState SlaStateAt(DateTimeOffset now, TaskSlaPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);

        return policy.StateOf(DueAtUtc, now);
    }

    /// <summary>Whether the officer holds the task.</summary>
    public bool IsHeldBy(string userId) =>
        string.Equals(AssigneeUserId, userId, StringComparison.Ordinal);

    /// <summary>Whether the task belongs to a team.</summary>
    public bool IsTeamTask => AssigneeGroupId is not null;

    /// <summary>Whether the task is over.</summary>
    public bool IsClosed => Status is CmsTaskStatus.Completed or CmsTaskStatus.Cancelled;

    /// <summary>The aggregate learns the token of the row it was written with.</summary>
    public void AcceptRowVersion(int rowVersion) => RowVersion = rowVersion;
}
