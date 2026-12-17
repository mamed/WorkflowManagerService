using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Publishes an access control list. The entries are replaced, so the list always holds
/// exactly what was sent.
/// </summary>
public sealed record SaveAccessControlListRequest
    : IRequest<SaveAccessControlListResponse>, IValidatableRequest, IAuthorizableRequest
{
    public Guid? Id { get; init; }

    public string ResourceType { get; init; } = string.Empty;

    public string ResourceId { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public ResourceScope Scope { get; init; }

    /// <summary>
    /// The record says which list was published and how many entries it holds. The entries
    /// themselves are the access control of the tenant and do not belong in the record.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["resourceType"] = ResourceType,
            ["resourceId"] = ResourceId,
            ["scope"] = Scope.ToString(),
            ["entryCount"] = Entries.Count.ToString(CultureInfo.InvariantCulture),
        };

    public InheritanceMode Inheritance { get; init; } = InheritanceMode.Explicit;

    public Guid? ParentAclId { get; init; }

    public IReadOnlyList<AccessControlEntryRequest> Entries { get; init; } = [];

    public string Action => "Workflow.Acl.Save";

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

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        foreach (var entry in Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.SubjectId))
            {
                yield return new ValidationFailure(nameof(Entries), "Every entry needs a subject.");
            }

            if (string.IsNullOrWhiteSpace(entry.PermissionKey))
            {
                yield return new ValidationFailure(nameof(Entries), "Every entry needs a permission key.");
            }
        }
    }
}

/// <summary>
/// One entry of an access control list.
/// </summary>
public sealed record AccessControlEntryRequest
{
    public SubjectType SubjectType { get; init; }

    public string SubjectId { get; init; } = string.Empty;

    public string PermissionKey { get; init; } = string.Empty;

    public AclEffect Effect { get; init; } = AclEffect.Allow;

    public int Precedence { get; init; }
}

public sealed record SaveAccessControlListResponse(Guid AclId, int EntryCount);

public sealed class SaveAccessControlListHandler(IAclRepository aclRepository)
    : IRequestHandler<SaveAccessControlListRequest, SaveAccessControlListResponse>
{
    public async Task<SaveAccessControlListResponse> HandleAsync(
        SaveAccessControlListRequest request,
        CancellationToken cancellationToken)
    {
        // A resource has one list per scope: a client that publishes the same scope twice
        // publishes the same list, not a second one.
        var acl = request.Id is { } id
            ? await aclRepository.GetAsync(id, cancellationToken)
            : await aclRepository.GetByScopeAsync(
                request.ResourceType,
                request.ResourceId,
                request.Scope,
                request.TenantId,
                cancellationToken);

        acl ??= AccessControlList.Create(
            request.ResourceType,
            request.ResourceId,
            request.TenantId,
            request.Scope,
            request.Inheritance,
            request.ParentAclId);

        // The list is published as a whole: it holds exactly the entries that were sent.
        acl.ReplaceEntries(request.Entries.Select(entry => AccessControlEntry.Create(
            entry.SubjectType,
            entry.SubjectId,
            PermissionKey.Create(entry.PermissionKey),
            entry.Effect,
            entry.Precedence)));

        await aclRepository.SaveAsync(acl, cancellationToken);

        return new SaveAccessControlListResponse(acl.Id, acl.Entries.Count);
    }
}
