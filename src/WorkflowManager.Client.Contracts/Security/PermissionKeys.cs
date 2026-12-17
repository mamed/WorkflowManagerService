namespace WorkflowManager.Client.Contracts.Security;

/// <summary>
/// The permission keys the platform grants. The values are part of the contract: an upper
/// domain system registers its own keys with the platform and stores them in its access
/// control entries under the same string.
/// </summary>
public static class PermissionKeys
{
    public const string WorkflowDefinitionRead = "Workflow.Definition.Read";
    public const string WorkflowDefinitionWrite = "Workflow.Definition.Write";
    public const string WorkflowInstanceStart = "Workflow.Instance.Start";
    public const string WorkflowInstanceRead = "Workflow.Instance.Read";
    public const string WorkflowInstanceAdvance = "Workflow.Instance.Advance";
    public const string WorkflowInstanceCancel = "Workflow.Instance.Cancel";
    public const string WorkflowApprovalRequest = "Workflow.Approval.Request";
    public const string WorkflowApprovalDecide = "Workflow.Approval.Decide";
    public const string WorkflowAclManage = "Workflow.Acl.Manage";
    public const string WorkflowJobManage = "Workflow.Job.Manage";
    public const string WorkflowAuditRead = "Workflow.Audit.Read";
}

/// <summary>
/// The roles a caller can hold. The administrator of a tenant sees the dashboard of the
/// scheduler, which shows the jobs of every tenant.
/// </summary>
public static class Roles
{
    /// <summary>The role of the administrator of a tenant.</summary>
    public const string Administrator = "Workflow.Admin";
}
