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
    public const string WorkflowDefinitionApprove = "Workflow.Definition.Approve";
    public const string WorkflowInstanceStart = "Workflow.Instance.Start";
    public const string WorkflowInstanceRead = "Workflow.Instance.Read";
    public const string WorkflowInstanceAdvance = "Workflow.Instance.Advance";
    public const string WorkflowInstanceCancel = "Workflow.Instance.Cancel";
    public const string WorkflowApprovalRequest = "Workflow.Approval.Request";
    public const string WorkflowApprovalDecide = "Workflow.Approval.Decide";
    public const string WorkflowAclManage = "Workflow.Acl.Manage";
    public const string WorkflowJobManage = "Workflow.Job.Manage";
    public const string WorkflowAuditRead = "Workflow.Audit.Read";
    public const string WorkflowCmsAuditAppend = "Workflow.CmsAudit.Append";
    public const string WorkflowDirectoryRead = "Workflow.Directory.Read";
    public const string WorkflowReferenceNumberAllocate = "Workflow.ReferenceNumber.Allocate";
    public const string WorkflowCorrespondenceCreate = "Workflow.Correspondence.Create";
    public const string WorkflowCorrespondenceRead = "Workflow.Correspondence.Read";
    public const string WorkflowCorrespondenceSubmit = "Workflow.Correspondence.Submit";
    public const string WorkflowCorrespondenceReadRestricted = "Workflow.Correspondence.ReadRestricted";
    public const string WorkflowCorrespondenceAttach = "Workflow.Correspondence.Attach";
    public const string WorkflowCorrespondenceNote = "Workflow.Correspondence.Note";
    public const string WorkflowCorrespondenceTransfer = "Workflow.Correspondence.Transfer";

    /// <summary>The permission to link two correspondences to each other.</summary>
    public const string WorkflowCorrespondenceLink = "Workflow.Correspondence.Link";

    /// <summary>
    /// The permission to take an item back that nobody has read yet.
    /// </summary>
    public const string WorkflowCorrespondenceRecall = "Workflow.Correspondence.Recall";

    /// <summary>The permission to leave an item the caller was copied on.</summary>
    public const string WorkflowCorrespondenceDismissCc = "Workflow.Correspondence.DismissCc";

    /// <summary>The permission to watch an item.</summary>
    public const string WorkflowCorrespondenceFollowUp = "Workflow.Correspondence.FollowUp";

    /// <summary>The permission to hide an item, and to give it back.</summary>
    public const string WorkflowCorrespondenceHide = "Workflow.Correspondence.Hide";

    /// <summary>The permission to sign an item, and to send it in the same write.</summary>
    public const string WorkflowCorrespondenceSign = "Workflow.Correspondence.Sign";

    /// <summary>The permission to dispatch an item out of the organisation.</summary>
    public const string WorkflowCorrespondenceDispatch = "Workflow.Correspondence.Dispatch";

    /// <summary>The permission to ask for the OCR of an attachment, and to read what it read.</summary>
    public const string WorkflowCorrespondenceOcr = "Workflow.Correspondence.Ocr";

    /// <summary>The permission to close the jobs of the OCR that are stalled.</summary>
    public const string WorkflowCorrespondenceOcrSweep = "Workflow.Correspondence.OcrSweep";

    /// <summary>The permission to schedule, claim and report the export jobs of the CMS.</summary>
    public const string WorkflowCorrespondenceExport = "Workflow.Correspondence.Export";

    /// <summary>The permission to record the runs of the AI, and to read them.</summary>
    public const string WorkflowCorrespondenceAiRun = "Workflow.Correspondence.AiRun";

    /// <summary>The permission to give a delegation, and to revoke one.</summary>
    public const string WorkflowDelegationManage = "Workflow.Delegation.Manage";

    /// <summary>The permission to read the delegations of the caller.</summary>
    public const string WorkflowDelegationRead = "Workflow.Delegation.Read";

    /// <summary>The permission to read the queues of the tasks and of the approvals.</summary>
    public const string WorkflowTaskRead = "Workflow.Task.Read";

    /// <summary>The permission to take a task, to give it back and to complete it.</summary>
    public const string WorkflowTaskClaim = "Workflow.Task.Claim";

    /// <summary>The permission to read the tasks of a level the caller may not see by default.</summary>
    public const string WorkflowTaskReadRestricted = "Workflow.Task.ReadRestricted";

    /// <summary>The permission to read the templates of the documents and their versions.</summary>
    public const string WorkflowDocumentTemplateRead = "Workflow.DocumentTemplate.Read";

    /// <summary>The permission to write a template of a document and to create a version of it.</summary>
    public const string WorkflowDocumentTemplateWrite = "Workflow.DocumentTemplate.Write";

    /// <summary>The permission to approve a version of a template of a document.</summary>
    public const string WorkflowDocumentTemplateApprove = "Workflow.DocumentTemplate.Approve";

    /// <summary>The permission to read a template of a level the caller may not see by default.</summary>
    public const string WorkflowDocumentTemplateReadRestricted = "Workflow.DocumentTemplate.ReadRestricted";

    /// <summary>The permission to write the record of a document that was rendered.</summary>
    public const string WorkflowDocumentTemplateRender = "Workflow.DocumentTemplate.Render";

    /// <summary>The permission to read the GraphSpec templates of the AI and their versions.</summary>
    public const string WorkflowGraphSpecRead = "Workflow.GraphSpec.Read";

    /// <summary>The permission to write a GraphSpec template of the AI.</summary>
    public const string WorkflowGraphSpecWrite = "Workflow.GraphSpec.Write";

    /// <summary>The permission to approve or to refuse a version of a GraphSpec template.</summary>
    public const string WorkflowGraphSpecApprove = "Workflow.GraphSpec.Approve";

    /// <summary>The permission to read the records of the signatures of the documents.</summary>
    public const string WorkflowSignatureRecordRead = "Workflow.SignatureRecord.Read";

    /// <summary>The permission to write the record of a signature.</summary>
    public const string WorkflowSignatureRecordWrite = "Workflow.SignatureRecord.Write";

    /// <summary>The permission to read the records of the signatures of a level the caller may not see by default.</summary>
    public const string WorkflowSignatureRecordReadRestricted = "Workflow.SignatureRecord.ReadRestricted";

    /// <summary>The permission to administer the users and the groups of the tenant.</summary>
    public const string WorkflowAdminManage = "Workflow.Admin.Manage";

    /// <summary>The permission to read and write the settings of the tenant.</summary>
    public const string WorkflowSettingsManage = "Workflow.Settings.Manage";

    /// <summary>
    /// Every permission the platform knows, in the order a surface offers them.
    /// </summary>
    /// <remarks>
    /// The keys are defined twice - once in the domain and once here - and the values must
    /// stay identical. This list is the catalogue of the platform's own permissions, so a
    /// surface that lets a caller choose one cannot offer a subset of it by accident: a
    /// permission that is not offered can never be granted through that surface.
    /// </remarks>
    public static IReadOnlyList<string> All { get; } =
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
        WorkflowCmsAuditAppend,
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
        WorkflowCorrespondenceHide,
        WorkflowCorrespondenceSign,
        WorkflowCorrespondenceDispatch,
        WorkflowCorrespondenceOcr,
        WorkflowCorrespondenceOcrSweep,
        WorkflowCorrespondenceExport,
        WorkflowCorrespondenceAiRun,
        WorkflowDelegationManage,
        WorkflowDelegationRead,
        WorkflowTaskRead,
        WorkflowTaskClaim,
        WorkflowTaskReadRestricted,
        WorkflowDocumentTemplateRead,
        WorkflowDocumentTemplateWrite,
        WorkflowDocumentTemplateApprove,
        WorkflowDocumentTemplateReadRestricted,
        WorkflowDocumentTemplateRender,
        WorkflowGraphSpecRead,
        WorkflowGraphSpecWrite,
        WorkflowGraphSpecApprove,
        WorkflowSignatureRecordRead,
        WorkflowSignatureRecordWrite,
        WorkflowSignatureRecordReadRestricted,
        WorkflowAdminManage,
        WorkflowSettingsManage,
    ];
}

/// <summary>
/// The roles a caller can hold. The operator of the platform sees the dashboard of the
/// scheduler, which shows the jobs of every tenant; the administrator of a tenant does
/// not.
/// </summary>
public static class Roles
{
    /// <summary>
    /// The role of the administrator of a tenant.
    /// </summary>
    /// <remarks>
    /// The name is defined here and once more in the domain, because the contract may not
    /// reference the domain. A test pins the two to each other.
    /// </remarks>
    public const string Administrator = "Workflow.Admin";

    /// <summary>
    /// The role of the operator of the platform. It is a privilege of the deployment and
    /// not of a tenant: the dashboard of the scheduler shows the jobs of every tenant.
    /// </summary>
    public const string PlatformOperator = "Workflow.Platform.Operator";

    /// <summary>
    /// The name of the administrator that the frozen baseline names (D13). It is an
    /// alias of <see cref="Administrator"/>: the identity provider may write either of
    /// them.
    /// </summary>
    public const string BaselineAdministrator = "Administrator";

    /// <summary>
    /// The name of the operator of the platform that the frozen baseline names (D13). It
    /// is an alias of <see cref="PlatformOperator"/>.
    /// </summary>
    public const string BaselinePlatformOperator = "PlatformOperator";
}

/// <summary>
/// The scopes that open the doors of the administration.
/// </summary>
/// <remarks>
/// A scope opens a door and it is not a role: it is not grantable, and a user may not
/// hold one as a role. The scopes live in a class of their own, so a reader of the
/// vocabulary of the roles cannot mistake one for a role.
/// </remarks>
public static class AdminScopes
{
    /// <summary>
    /// The scope that opens the administration of a tenant (D13).
    /// </summary>
    public const string Administration = "workflow.admin";

    /// <summary>
    /// The scope that opens the privilege of the deployment (D13).
    /// </summary>
    public const string Deployment = "workflow.platform.admin";
}
