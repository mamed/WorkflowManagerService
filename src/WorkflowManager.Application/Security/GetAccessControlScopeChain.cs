using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Reads the access control lists that apply to a resource, most specific first.
/// </summary>
public sealed record GetAccessControlScopeChainRequest
    : IRequest<GetAccessControlScopeChainResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string ResourceType { get; init; } = string.Empty;

    public string ResourceId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public ResourceScope Scope { get; init; }

    public string Action => "Workflow.Acl.Read";

    public string RequiredPermission => PermissionKey.WorkflowAclManage.Value;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(ResourceType))
        {
            yield return new ValidationFailure(nameof(ResourceType), "A resource type is required.");
        }

        if (string.IsNullOrWhiteSpace(ResourceId))
        {
            yield return new ValidationFailure(nameof(ResourceId), "A resource id is required.");
        }
    }
}

public sealed record AccessControlListView(
    Guid Id,
    string ResourceType,
    string ResourceId,
    string TenantId,
    ResourceScope Scope,
    bool InheritFromParent,
    IReadOnlyList<AccessControlEntryView> Entries);

public sealed record AccessControlEntryView(
    Guid Id,
    SubjectType SubjectType,
    string SubjectId,
    string PermissionKey,
    AclEffect Effect,
    int Precedence);

public sealed record GetAccessControlScopeChainResponse(IReadOnlyList<AccessControlListView> Lists);

public sealed class GetAccessControlScopeChainHandler(IAclRepository aclRepository)
    : IRequestHandler<GetAccessControlScopeChainRequest, GetAccessControlScopeChainResponse>
{
    public async Task<GetAccessControlScopeChainResponse> HandleAsync(
        GetAccessControlScopeChainRequest request,
        CancellationToken cancellationToken)
    {
        var chain = await aclRepository.GetScopeChainAsync(
            request.Scope,
            request.ResourceType,
            request.ResourceId,
            request.TenantId,
            cancellationToken);

        var lists = chain
            .Select(acl => new AccessControlListView(
                acl.Id,
                acl.ResourceType,
                acl.ResourceId,
                acl.TenantId,
                acl.Scope,
                acl.InheritFromParent,
                acl.Entries
                    .Select(entry => new AccessControlEntryView(
                        entry.Id,
                        entry.SubjectType,
                        entry.SubjectId,
                        entry.PermissionKey.Value,
                        entry.Effect,
                        entry.Precedence))
                    .ToArray()))
            .ToArray();

        return new GetAccessControlScopeChainResponse(lists);
    }
}
