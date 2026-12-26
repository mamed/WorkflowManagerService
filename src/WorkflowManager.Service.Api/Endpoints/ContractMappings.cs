using AppWorkflows = WorkflowManager.Application.Workflows;
using ContractMobile = WorkflowManager.Client.Contracts.Mobile;
using ContractSecurity = WorkflowManager.Client.Contracts.Security;
using ContractWorkflows = WorkflowManager.Client.Contracts.Workflows;
using CoreSecurity = WorkflowManager.Core.Security;
using CoreWorkflows = WorkflowManager.Core.Workflows;

namespace WorkflowManager.Service.Api.Endpoints;

/// <summary>
/// The mapping between the domain's enums and the contract's enums. The values are the
/// same by design — the contract and the domain define the same states — so the mapping is
/// a cast, and the tests of the contracts pin the values that matter.
/// </summary>
public static class ContractMappings
{
    public static ContractWorkflows.WorkflowStatus ToContract(this CoreWorkflows.WorkflowStatus status) =>
        (ContractWorkflows.WorkflowStatus)(int)status;

    /// <summary>
    /// The state of a workflow, as the contract of the boundary spells it.
    /// </summary>
    /// <remarks>
    /// The contract knows three states and the domain knows seven: a state that has not
    /// ended is <c>running</c> — an instance that waits for an approval and an instance
    /// that is suspended are both running — and a state that ended badly is
    /// <c>faulted</c>. The rule is a rule of the boundary, because the three words are
    /// the words of the contract.
    /// </remarks>
    /// <param name="status">The state of the workflow.</param>
    public static ContractWorkflows.WorkflowStatus ToContractState(this CoreWorkflows.WorkflowStatus status) =>
        status switch
        {
            CoreWorkflows.WorkflowStatus.Completed => ContractWorkflows.WorkflowStatus.Completed,
            CoreWorkflows.WorkflowStatus.Failed => ContractWorkflows.WorkflowStatus.Failed,
            CoreWorkflows.WorkflowStatus.Cancelled => ContractWorkflows.WorkflowStatus.Failed,
            _ => ContractWorkflows.WorkflowStatus.Running,
        };

    public static ContractWorkflows.ApprovalStatus ToContract(this CoreWorkflows.ApprovalStatus status) =>
        (ContractWorkflows.ApprovalStatus)(int)status;

    public static CoreSecurity.ResourceScope ToCore(this ContractSecurity.ResourceScope scope) =>
        (CoreSecurity.ResourceScope)(int)scope;

    public static CoreSecurity.SubjectType ToCore(this ContractSecurity.SubjectType subjectType) =>
        (CoreSecurity.SubjectType)(int)subjectType;

    public static CoreSecurity.AclEffect ToCore(this ContractSecurity.AclEffect effect) =>
        (CoreSecurity.AclEffect)(int)effect;

    public static CoreSecurity.InheritanceMode ToCore(this ContractSecurity.InheritanceMode mode) =>
        (CoreSecurity.InheritanceMode)(int)mode;

    public static CoreWorkflows.WorkflowStatus ToCore(this ContractWorkflows.WorkflowStatus status) =>
        (CoreWorkflows.WorkflowStatus)(int)status;

    public static ContractMobile.SlaState ToContract(this AppWorkflows.SlaState state) =>
        (ContractMobile.SlaState)(int)state;
}
