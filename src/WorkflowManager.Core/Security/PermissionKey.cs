namespace WorkflowManager.Core.Security;

/// <summary>
/// Identifies an action that can be granted or denied. Comparison is case-insensitive so
/// that upper domain systems can register their own keys without matching conventions.
/// </summary>
public sealed class PermissionKey : IEquatable<PermissionKey>
{
    private PermissionKey(string value) => Value = value;

    public string Value { get; }

    public static PermissionKey Create(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return new PermissionKey(value.Trim());
    }

    public static readonly PermissionKey WorkflowDefinitionRead = Create("Workflow.Definition.Read");
    public static readonly PermissionKey WorkflowDefinitionWrite = Create("Workflow.Definition.Write");

    /// <summary>
    /// The permission of the **approval** of a definition of a custom workflow.
    /// </summary>
    /// <remarks>
    /// The four eyes of the publication (§2.1) rest on two rules and not on one: the
    /// approver may not be the author, and the approval is a permission of its own. A
    /// tenant that grants the writing of a draft to its operators and the approval to its
    /// chiefs may do so, and the name of the approver is then the second half of the rule
    /// and not the whole of it.
    /// </remarks>
    public static readonly PermissionKey WorkflowDefinitionApprove = Create("Workflow.Definition.Approve");
    public static readonly PermissionKey WorkflowInstanceStart = Create("Workflow.Instance.Start");
    public static readonly PermissionKey WorkflowInstanceRead = Create("Workflow.Instance.Read");
    public static readonly PermissionKey WorkflowInstanceAdvance = Create("Workflow.Instance.Advance");
    public static readonly PermissionKey WorkflowInstanceCancel = Create("Workflow.Instance.Cancel");
    public static readonly PermissionKey WorkflowApprovalRequest = Create("Workflow.Approval.Request");
    public static readonly PermissionKey WorkflowApprovalDecide = Create("Workflow.Approval.Decide");
    public static readonly PermissionKey WorkflowAclManage = Create("Workflow.Acl.Manage");
    public static readonly PermissionKey WorkflowJobManage = Create("Workflow.Job.Manage");
    public static readonly PermissionKey WorkflowAuditRead = Create("Workflow.Audit.Read");
    public static readonly PermissionKey WorkflowDirectoryRead = Create("Workflow.Directory.Read");
    public static readonly PermissionKey WorkflowReferenceNumberAllocate = Create("Workflow.ReferenceNumber.Allocate");
    public static readonly PermissionKey WorkflowCorrespondenceCreate = Create("Workflow.Correspondence.Create");
    public static readonly PermissionKey WorkflowCorrespondenceRead = Create("Workflow.Correspondence.Read");
    public static readonly PermissionKey WorkflowCorrespondenceSubmit = Create("Workflow.Correspondence.Submit");

    /// <summary>
    /// The clearance of a caller over the items of a level they may not see by default.
    /// </summary>
    /// <remarks>
    /// The rule of the total order (§4.5): a <c>Secret</c> or a <c>Restricted</c> item is
    /// excluded from the lists, and it is only read when the caller is cleared and asks
    /// for it on the call. The clearance is a permission of the platform, so it is granted
    /// and revoked like any other one, and a caller that does not hold it is refused
    /// without being told whether such an item exists.
    /// </remarks>
    public static readonly PermissionKey WorkflowCorrespondenceReadRestricted = Create("Workflow.Correspondence.ReadRestricted");

    /// <summary>The permission to register an attachment of an item.</summary>
    public static readonly PermissionKey WorkflowCorrespondenceAttach = Create("Workflow.Correspondence.Attach");

    /// <summary>The permission to write a note about an item.</summary>
    public static readonly PermissionKey WorkflowCorrespondenceNote = Create("Workflow.Correspondence.Note");

    /// <summary>
    /// The permission to route an item to another officer.
    /// </summary>
    /// <remarks>
    /// The routing moves an item away from the officer who holds it, so it is a
    /// permission of its own and not the permission of the holder of the item.
    /// </remarks>
    public static readonly PermissionKey WorkflowCorrespondenceTransfer = Create("Workflow.Correspondence.Transfer");

    /// <summary>The permission to link two correspondences to each other.</summary>
    public static readonly PermissionKey WorkflowCorrespondenceLink = Create("Workflow.Correspondence.Link");

    /// <summary>
    /// The permission to take an item back that nobody has read yet.
    /// </summary>
    /// <remarks>
    /// The recall takes the item away from the officer it was routed to, so it is a
    /// permission of its own and not the permission of the holder of the item.
    /// </remarks>
    public static readonly PermissionKey WorkflowCorrespondenceRecall = Create("Workflow.Correspondence.Recall");

    /// <summary>
    /// The permission to leave an item the caller was copied on.
    /// </summary>
    /// <remarks>
    /// The dismissal removes the caller from the CCed box of the item, so it is a
    /// permission of its own and not the permission of the holder of the item.
    /// </remarks>
    public static readonly PermissionKey WorkflowCorrespondenceDismissCc = Create("Workflow.Correspondence.DismissCc");

    /// <summary>
    /// The permission to watch an item.
    /// </summary>
    /// <remarks>
    /// The Follow Up box holds the items the caller watches, so putting an item in it is
    /// a permission of its own.
    /// </remarks>
    public static readonly PermissionKey WorkflowCorrespondenceFollowUp = Create("Workflow.Correspondence.FollowUp");

    /// <summary>
    /// The permission to sign an item, and to send it in the same write.
    /// </summary>
    /// <remarks>
    /// The signature is the act of the officer who holds the item, and it is a permission
    /// of its own: it says that the caller may put his signature on an item of the CMS.
    /// </remarks>
    public static readonly PermissionKey WorkflowCorrespondenceSign = Create("Workflow.Correspondence.Sign");

    /// <summary>
    /// The permission to ask for the OCR of an attachment, and to read what it read.
    /// </summary>
    /// <remarks>
    /// The OCR of an attachment is a reading of a document, so it is a permission of its
    /// own: the key that writes the jobs and the pages of the OCR is not the key that
    /// reads an item, and the clearance of a <c>Secret</c> or of a <c>Restricted</c> item
    /// is a second question on top of it (§4.5).
    /// </remarks>
    public static readonly PermissionKey WorkflowCorrespondenceOcr = Create("Workflow.Correspondence.Ocr");

    /// <summary>
    /// The permission to close the jobs of the OCR that are stalled.
    /// </summary>
    /// <remarks>
    /// The sweep closes the jobs of every tenant of the platform, so it is a privilege of
    /// the deployment and not of a tenant: it has a key of its own and not the key that
    /// reads the OCR of an item.
    /// </remarks>
    public static readonly PermissionKey WorkflowCorrespondenceOcrSweep = Create("Workflow.Correspondence.OcrSweep");

    /// <summary>
    /// The permission to record the runs of the AI, and to read them.
    /// </summary>
    /// <remarks>
    /// A run of the AI is a reading of an item and a call of the model, so it is a
    /// permission of its own and not the permission of the drawer that shows it.
    /// </remarks>
    public static readonly PermissionKey WorkflowCorrespondenceAiRun = Create("Workflow.Correspondence.AiRun");

    /// <summary>
    /// The permission to give a delegation, and to revoke one.
    /// </summary>
    /// <remarks>
    /// The delegation lends the rights of the delegating user to another one, so it is a
    /// permission of its own and not the permission of the holder of an item.
    /// </remarks>
    public static readonly PermissionKey WorkflowDelegationManage = Create("Workflow.Delegation.Manage");

    /// <summary>
    /// The permission to read the delegations of the caller.
    /// </summary>
    /// <remarks>
    /// The delegations are read in both directions, so the reading is a permission of the
    /// caller and not of the delegating user.
    /// </remarks>
    public static readonly PermissionKey WorkflowDelegationRead = Create("Workflow.Delegation.Read");

    /// <summary>
    /// The permission to read the queues of the tasks and of the approvals.
    /// </summary>
    /// <remarks>
    /// The queue of an officer is a reading of his own work, and it is a permission of
    /// its own: the rights of a caller over the items of the tenant say nothing about
    /// the right to read the work that is waiting for him.
    /// </remarks>
    public static readonly PermissionKey WorkflowTaskRead = Create("Workflow.Task.Read");

    /// <summary>
    /// The permission to take a task, to give it back and to complete it.
    /// </summary>
    /// <remarks>
    /// The work of a task belongs to the officer who holds it, and taking a task is a
    /// write of the queue of the officer: it is a permission of its own.
    /// </remarks>
    public static readonly PermissionKey WorkflowTaskClaim = Create("Workflow.Task.Claim");

    /// <summary>
    /// The permission to read the tasks of a level the caller may not see by default.
    /// </summary>
    /// <remarks>
    /// The rule of the total order (§4.5): a task of a level the caller may not see is
    /// excluded from the queues, and it is only read when the caller is cleared and asks
    /// for it on that call. The clearance is a permission of its own, because the level of
    /// a task is the level of the task and not the level of an item.
    /// </remarks>
    public static readonly PermissionKey WorkflowTaskReadRestricted = Create("Workflow.Task.ReadRestricted");

    /// <summary>
    /// The permission to administer the users and the groups of the tenant.
    /// </summary>
    /// <remarks>
    /// The administration of the tenant creates the users and the groups, changes their
    /// roles and their members, and disables them. It is a permission of its own: the
    /// rights of a caller over the items of the tenant say nothing about the right to
    /// change the people of the tenant.
    /// </remarks>
    public static readonly PermissionKey WorkflowAdminManage = Create("Workflow.Admin.Manage");

    /// <summary>
    /// The permission to read and write the settings of the tenant.
    /// </summary>
    /// <remarks>
    /// The settings say how long the trail, the exports and the quarantine of the tenant
    /// are kept, so writing them is a change of the tenant and not a read of it.
    /// </remarks>
    public static readonly PermissionKey WorkflowSettingsManage = Create("Workflow.Settings.Manage");

    /// <summary>
    /// Every permission the platform knows.
    /// </summary>
    /// <remarks>
    /// The keys are defined twice - once here, in the domain, and once in the contract of
    /// the clients - and the values have to stay identical: a client stores the value of
    /// the contract in its access control entries, and the platform compares those entries
    /// with the value of the domain. A test pins the two catalogues to each other.
    /// </remarks>
    public static IReadOnlyList<PermissionKey> All { get; } =
    [
        WorkflowDefinitionRead,
        WorkflowDefinitionWrite,
        WorkflowDefinitionApprove,
        WorkflowInstanceStart,
        WorkflowInstanceRead,
        WorkflowInstanceAdvance,
        WorkflowInstanceCancel,
        WorkflowApprovalRequest,
        WorkflowApprovalDecide,
        WorkflowAclManage,
        WorkflowJobManage,
        WorkflowAuditRead,
        WorkflowDirectoryRead,
        WorkflowReferenceNumberAllocate,
        WorkflowCorrespondenceCreate,
        WorkflowCorrespondenceRead,
        WorkflowCorrespondenceSubmit,
        WorkflowCorrespondenceReadRestricted,
        WorkflowCorrespondenceAttach,
        WorkflowCorrespondenceNote,
        WorkflowCorrespondenceTransfer,
        WorkflowCorrespondenceLink,
        WorkflowCorrespondenceRecall,
        WorkflowCorrespondenceDismissCc,
        WorkflowCorrespondenceFollowUp,
        WorkflowCorrespondenceSign,
        WorkflowCorrespondenceOcr,
        WorkflowCorrespondenceOcrSweep,
        WorkflowCorrespondenceAiRun,
        WorkflowDelegationManage,
        WorkflowDelegationRead,
        WorkflowTaskRead,
        WorkflowTaskClaim,
        WorkflowTaskReadRestricted,
        WorkflowAdminManage,
        WorkflowSettingsManage,
    ];

    public bool Equals(PermissionKey? other) =>
        other is not null && string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as PermissionKey);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value);

    public override string ToString() => Value;
}
