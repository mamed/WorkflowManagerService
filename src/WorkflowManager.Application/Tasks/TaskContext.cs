using System.Globalization;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The context of a step, read as the task and the stage it asks for.
/// </summary>
/// <remarks>
/// The activities <c>CmsTask</c> and <c>CmsApproval</c> carry no parameters of their
/// own: the parameters of a task are read from the context of the step, and the keys
/// are named here and in no other place.
/// </remarks>
public static class TaskContext
{
    /// <summary>The key of the title of the task.</summary>
    public const string TitleKey = "task.title";

    /// <summary>The key of the item the task is about.</summary>
    public const string CorrespondenceIdKey = "task.correspondence_id";

    /// <summary>The key of the officer the task is given to.</summary>
    public const string AssigneeUserIdKey = "task.assignee_user_id";

    /// <summary>The key of the team the task is given to.</summary>
    public const string AssigneeGroupIdKey = "task.assignee_group_id";

    /// <summary>The key of the deadline of the task.</summary>
    public const string DueAtUtcKey = "task.due_at_utc";

    /// <summary>The key of the level of sensitivity of the task.</summary>
    public const string ClassificationKey = "task.classification";

    /// <summary>The key of the task the stage belongs to.</summary>
    public const string ApprovalTaskIdKey = "approval.task_id";

    /// <summary>
    /// The key under which the raiser of a task publishes its identity for the steps
    /// that come after it.
    /// </summary>
    public const string RaisedTaskIdKey = "task.id";

    /// <summary>The key of the number of the stage.</summary>
    public const string ApprovalStageNoKey = "approval.stage_no";

    /// <summary>The key of the mode of the stage.</summary>
    public const string ApprovalModeKey = "approval.mode";

    /// <summary>The key of the number of approvals the stage needs.</summary>
    public const string ApprovalRequiredCountKey = "approval.required_count";

    /// <summary>The key of the officers the stage waits for.</summary>
    public const string ApprovalApproversKey = "approval.approver_user_ids";

    /// <summary>
    /// The task the context asks for, and nothing when the context does not ask for one.
    /// </summary>
    /// <remarks>
    /// The context of a step that does not raise a task says nothing about a task, and a
    /// context that carries a title without an officer names no one: the task would
    /// belong to nobody, and a task of nobody is a task in the queue of the officer.
    /// </remarks>
    public static TaskAssignment? TaskOf(
        IReadOnlyDictionary<string, string?> context,
        string tenantId,
        Guid? workflowInstanceId,
        string createdBy,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);

        var title = Value(context, TitleKey);

        if (string.IsNullOrWhiteSpace(title))
        {
            throw new TaskContextRefusedException(
                "The context of the step names no title for the task.");
        }

        var assignee = Value(context, AssigneeUserIdKey);
        var group = Value(context, AssigneeGroupIdKey);

        if (string.IsNullOrWhiteSpace(assignee) && string.IsNullOrWhiteSpace(group))
        {
            return null;
        }

        if (title.Length > CmsTask.TitleMaxLength)
        {
            throw new TaskContextRefusedException(
                $"The title of a task is at most {CmsTask.TitleMaxLength} characters long.");
        }

        return new TaskAssignment(
            tenantId,
            title,
            GuidOf(context, CorrespondenceIdKey),
            workflowInstanceId,
            assignee,
            group,
            MomentOf(context, DueAtUtcKey),
            ClassificationOf(context),
            createdBy,
            now);
    }

    /// <summary>
    /// The stage the context asks for, and nothing when the context does not ask for one.
    /// </summary>
    /// <remarks>
    /// The stage is the mode, the count of the approvals and the officers it waits for.
    /// The task the stage belongs to is **not** part of it: the identity of a task is
    /// minted by the platform, and the stage finds its task through the context or
    /// through the tasks of the instance.
    /// </remarks>
    public static ApprovalStageAssignment? StageOf(
        IReadOnlyDictionary<string, string?> context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var approvers = (Value(context, ApprovalApproversKey) ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (approvers.Length == 0)
        {
            return null;
        }

        var named = Value(context, ApprovalModeKey);
        var mode = ApprovalMode.Sequential;

        if (named is not null)
        {
            if (!ApprovalModes.TryParse(named, out mode))
            {
                throw new TaskContextRefusedException(
                    $"The mode of an approval is one of sequential, parallel, quorum and conditional, and '{named}' is not one of them.");
            }
        }

        // A stage that is decided by several officers needs as many approvals as the
        // mode asks for: a parallel stage needs **all** of them, and a quorum stage
        // needs a **majority** of them. The count the context does not name is the count
        // the mode asks for: all of them for a parallel stage, the majority for a quorum
        // stage, and one for the modes that are decided by one officer.
        var stageNo = NumberOf(context, ApprovalStageNoKey) ?? 1;

        if (stageNo < 1)
        {
            throw new TaskContextRefusedException(
                "The stages of a task are numbered from one.");
        }

        var required = NumberOf(context, ApprovalRequiredCountKey)
            ?? ApprovalStages.RequiredCountFor(mode, approvers.Length);

        if (required < 1)
        {
            throw new TaskContextRefusedException(
                "A stage of an approval needs at least one approval.");
        }

        if (required > approvers.Length)
        {
            throw new TaskContextRefusedException(
                $"A stage that waits for {approvers.Length} officers cannot ask for {required} approvals.");
        }

        if (required > approvers.Length)
        {
            // A stage that waits for more approvals than it has officers can never be
            // satisfied, and the task that waits for it would wait for ever.
            required = approvers.Length;
        }

        return new ApprovalStageAssignment(
            stageNo,
            mode,
            required,
            approvers);
    }

    /// <summary>
    /// The task the stage belongs to, as the context names it.
    /// </summary>
    /// <remarks>
    /// The task is the one the context names, and it is the one the raiser of the task
    /// published: a step that raises a task and a step that raises the approval of that
    /// task are two steps of the same workflow, and the identity of the task travels
    /// from the first to the second in the context of the workflow.
    /// </remarks>
    public static Guid? ApprovalTaskIdOf(IReadOnlyDictionary<string, string?> context) =>
        GuidOf(context, ApprovalTaskIdKey) ?? GuidOf(context, RaisedTaskIdKey);

    /// <summary>The value of a key, or nothing when the context does not carry it.</summary>
    private static string? Value(IReadOnlyDictionary<string, string?> context, string key) =>
        context.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;

    /// <summary>
    /// The number of a key, and a refusal when the key carries something else.
    /// </summary>
    /// <remarks>
    /// A number that cannot be read is a number the caller wrote wrong, and a default
    /// would hide it: a stage that is numbered below one, or a count of approvals that
    /// is not a number, is refused at the boundary of the input.
    /// </remarks>
    private static int? NumberOf(
        IReadOnlyDictionary<string, string?> context,
        string key)
    {
        var value = Value(context, key);

        if (value is null)
        {
            return null;
        }

        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            throw new TaskContextRefusedException(
                $"The '{key}' of the context is not a number.");
        }

        return number;
    }

    /// <summary>The moment of a key, and nothing when the context does not carry one.</summary>
    private static DateTimeOffset? MomentOf(IReadOnlyDictionary<string, string?> context, string key)
    {
        var value = Value(context, key);

        if (value is null)
        {
            return null;
        }

        if (!DateTimeOffset.TryParse(
            value,
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var moment))
        {
            // A deadline that cannot be read is a deadline the caller wrote wrong: a
            // task without a deadline is never late, and a task whose deadline was
            // misspelled would never be late either.
            throw new TaskContextRefusedException(
                $"The '{key}' of the context is not a moment.");
        }

        return moment;
    }

    /// <summary>The identifier of a key, and nothing when the context does not carry one.</summary>
    private static Guid? GuidOf(IReadOnlyDictionary<string, string?> context, string key)
    {
        var value = Value(context, key);

        return value is not null && Guid.TryParse(value, out var id) ? id : null;
    }

    /// <summary>
    /// The level of sensitivity the context asks for.
    /// </summary>
    /// <remarks>
    /// A context that names no level asks for the default level. A context that names a
    /// level the platform does not know is **refused**: the default level is the one
    /// every officer may see, and a level that was misspelled would hide nothing. The
    /// level of a task decides who may see it, and a level that is not known must not be
    /// the one that everybody sees.
    /// </remarks>
    /// <exception cref="TaskContextRefusedException">
    /// The context names a level the platform does not know.
    /// </exception>
    private static CorrespondenceClassification ClassificationOf(
        IReadOnlyDictionary<string, string?> context)
    {
        var value = Value(context, ClassificationKey);

        if (value is null)
        {
            return CorrespondenceClassification.Normal;
        }

        if (!CorrespondenceClassifications.TryParse(value, out var classification))
        {
            throw new TaskContextRefusedException(
                $"The level of a task is one of Normal, Secret and Restricted, and '{value}' is not one of them.");
        }

        return classification;
    }
}
