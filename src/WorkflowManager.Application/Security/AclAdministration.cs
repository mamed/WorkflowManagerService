using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// One entry of the permissions of the deny-overrides, as the administration sees it.
/// </summary>
public sealed record AdminAclEntryView(
    string Id,
    string Key,
    AclEffect Effect,
    SubjectType SubjectType,
    string SubjectId);

/// <summary>
/// Lists the permissions of the tenant, one page at a time.
/// </summary>
/// <remarks>
/// The evaluation is deny-overrides: one refusal refuses. The list is the editor of the
/// rules, not a decision: a rule that is in the list is not a permission the caller has.
/// </remarks>
public sealed record ListAdminAclEntriesRequest
    : IRequest<ListAdminAclEntriesResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "Workflow.Admin.Acl.List";

    public string ResourceType => "AccessControlEntry";

    public string ResourceId => "entries";

    public string RequiredPermission => PermissionKey.WorkflowAclManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record ListAdminAclEntriesResponse(
    IReadOnlyList<AdminAclEntryView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListAdminAclEntriesHandler(IAclRepository aclRepository)
    : IRequestHandler<ListAdminAclEntriesRequest, ListAdminAclEntriesResponse>
{
    public async Task<ListAdminAclEntriesResponse> HandleAsync(
        ListAdminAclEntriesRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var entries = await aclRepository.ListEntriesAsync(request.TenantId, page, cancellationToken);
        var total = await aclRepository.CountEntriesAsync(request.TenantId, cancellationToken);

        return new ListAdminAclEntriesResponse(
            entries
                .Select(entry => new AdminAclEntryView(
                    entry.Id.ToString(),
                    entry.PermissionKey.Value,
                    entry.Effect,
                    entry.SubjectType,
                    entry.SubjectId))
                .ToArray(),
            page.PageNumber,
            page.PageSize,
            total);
    }
}

/// <summary>
/// Adds one permission to the deny-overrides of the tenant.
/// </summary>
/// <remarks>
/// The entry goes into the list of the tenant, and that list is created when the tenant
/// has none: the administration of a tenant that has never had a permission is not an
/// administration that may not add one.
/// </remarks>
public sealed record AddAdminAclEntryRequest
    : IRequest<AddAdminAclEntryResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string Key { get; init; } = string.Empty;

    public AclEffect Effect { get; init; } = AclEffect.Allow;

    public SubjectType SubjectType { get; init; } = SubjectType.User;

    public string SubjectId { get; init; } = string.Empty;

    public string Action => "Workflow.Admin.Acl.Add";

    public string ResourceType => "AccessControlEntry";

    public string ResourceId => "entry";

    public string RequiredPermission => PermissionKey.WorkflowAclManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["key"] = Key,
            ["effect"] = Effect.ToString(),
            ["subjectType"] = SubjectType.ToString(),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(Key))
        {
            yield return new ValidationFailure(nameof(Key), "A permission key is required.");
        }

        if (string.IsNullOrWhiteSpace(SubjectId))
        {
            yield return new ValidationFailure(nameof(SubjectId), "A subject is required.");
        }
    }
}

public sealed record AddAdminAclEntryResponse(AdminAclEntryView Entry);

public sealed class AddAdminAclEntryHandler(
    IAclRepository aclRepository,
    PermissionRegistry permissionRegistry)
    : IRequestHandler<AddAdminAclEntryRequest, AddAdminAclEntryResponse>
{
    public async Task<AddAdminAclEntryResponse> HandleAsync(
        AddAdminAclEntryRequest request,
        CancellationToken cancellationToken)
    {
        var key = PermissionKey.Create(request.Key);

        // A permission that the platform does not know is refused: an entry that names a
        // key nothing evaluates would be a rule that never fires, and a rule that never
        // fires is a rule the administration believes in and the platform ignores.
        if (!permissionRegistry.IsKnown(key))
        {
            throw new ValidationException(
            [
                new ValidationFailure(nameof(request.Key), $"The permission '{request.Key}' is not one the platform knows."),
            ]);
        }

        var entry = AccessControlEntry.Create(
            request.SubjectType,
            request.SubjectId,
            key,
            request.Effect);

        var written = await aclRepository.AddTenantEntryAsync(request.TenantId, entry, cancellationToken);

        return new AddAdminAclEntryResponse(new AdminAclEntryView(
            written.Id.ToString(),
            written.PermissionKey.Value,
            written.Effect,
            written.SubjectType,
            written.SubjectId));
    }
}

/// <summary>
/// Removes one permission of the deny-overrides of the tenant.
/// </summary>
/// <remarks>
/// The contract names the id of the entry <c>acl_id</c>; it is the id of the entry, and
/// the entries are what the list of the permissions returns. A list is removed as a
/// whole by the list that publishes it.
/// </remarks>
public sealed record DeleteAdminAclEntryRequest
    : IRequest<DeleteAdminAclEntryResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public Guid EntryId { get; init; }

    public string Action => "Workflow.Admin.Acl.Remove";

    public string ResourceType => "AccessControlEntry";

    public string ResourceId => EntryId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowAclManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["entryId"] = EntryId.ToString(),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (EntryId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(EntryId), "An entry is required.");
        }
    }
}

public sealed record DeleteAdminAclEntryResponse(Guid EntryId);

public sealed class DeleteAdminAclEntryHandler(IAclRepository aclRepository)
    : IRequestHandler<DeleteAdminAclEntryRequest, DeleteAdminAclEntryResponse>
{
    public async Task<DeleteAdminAclEntryResponse> HandleAsync(
        DeleteAdminAclEntryRequest request,
        CancellationToken cancellationToken)
    {
        var removed = await aclRepository.RemoveEntryAsync(request.EntryId, request.TenantId, cancellationToken);

        if (!removed)
        {
            throw new KeyNotFoundException($"The entry '{request.EntryId}' does not exist.");
        }

        return new DeleteAdminAclEntryResponse(request.EntryId);
    }
}
