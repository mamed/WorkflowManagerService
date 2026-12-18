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

public sealed class SaveAccessControlListHandler(
    IAclRepository aclRepository,
    PermissionRegistry permissionRegistry)
    : IRequestHandler<SaveAccessControlListRequest, SaveAccessControlListResponse>
{
    public async Task<SaveAccessControlListResponse> HandleAsync(
        SaveAccessControlListRequest request,
        CancellationToken cancellationToken)
    {
        // A resource has one list per scope: a client that publishes the same scope twice
        // publishes the same list, not a second one. The tenant is part of the scope, so
        // the lookup can only find the list of this tenant.
        var acl = await aclRepository.GetByScopeAsync(
            request.ResourceType,
            request.ResourceId,
            request.Scope,
            request.TenantId,
            cancellationToken);

        if (request.Id is { } id)
        {
            var named = await aclRepository.GetAsync(id, cancellationToken);

            if (named is not null && !BelongsToRequest(named, request))
            {
                // The id names a list of another tenant, another scope or another
                // resource. The permission of the caller says nothing about it, and
                // overwriting it would hand the caller the access control of somebody else.
                throw new AuthorizationDeniedException(
                    request.RequiredPermission,
                    named.ResourceType,
                    named.ResourceId);
            }

            acl ??= named;
        }

        acl ??= AccessControlList.Create(
            request.ResourceType,
            request.ResourceId,
            request.TenantId,
            request.Scope,
            request.Inheritance,
            request.ParentAclId);

        // The list is published as a whole: it holds exactly the entries that were sent.
        acl.ReplaceEntries(BuildEntries(request));

        acl.UpdateInheritance(request.Inheritance, request.ParentAclId);

        await aclRepository.SaveAsync(acl, cancellationToken);

        return new SaveAccessControlListResponse(acl.Id, acl.Entries.Count);
    }

    /// <summary>
    /// Whether the list names the scope the request publishes: the same tenant, the same
    /// scope and the same resource.
    /// </summary>
    private static bool BelongsToRequest(AccessControlList acl, SaveAccessControlListRequest request) =>
        string.Equals(acl.TenantId, request.TenantId, StringComparison.Ordinal)
        && acl.Scope == request.Scope
        && string.Equals(acl.ResourceType, request.ResourceType, StringComparison.Ordinal)
        && string.Equals(acl.ResourceId, request.ResourceId, StringComparison.Ordinal);

    /// <summary>
    /// Builds the entries of the list. Only a permission the platform knows can be granted:
    /// a key that is not known would sit in the list and never match anything.
    /// </summary>
    private List<AccessControlEntry> BuildEntries(SaveAccessControlListRequest request)
    {
        var entries = new List<AccessControlEntry>(request.Entries.Count);

        foreach (var entry in request.Entries)
        {
            var key = PermissionKey.Create(entry.PermissionKey);

            if (!permissionRegistry.IsKnown(key))
            {
                throw new ValidationException(
                [
                    new ValidationFailure(
                        nameof(request.Entries),
                        $"The permission '{key.Value}' is not one the platform knows."),
                ]);
            }

            entries.Add(AccessControlEntry.Create(
                entry.SubjectType,
                entry.SubjectId,
                key,
                entry.Effect,
                entry.Precedence));
        }

        return entries;
    }
}
