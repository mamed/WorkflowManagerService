using AppWorkflows = WorkflowManager.Application.Workflows;
using CoreSecurity = WorkflowManager.Core.Security;
using CoreWorkflows = WorkflowManager.Core.Workflows;
using ContractMobile = WorkflowManager.Client.Contracts.Mobile;
using ContractSecurity = WorkflowManager.Client.Contracts.Security;
using ContractWorkflows = WorkflowManager.Client.Contracts.Workflows;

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
