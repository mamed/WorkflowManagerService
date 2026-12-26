using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Security;

/// <summary>
/// One entry of the permissions of the deny-overrides, as the administration sees it.
/// </summary>
/// <param name="Id">The id of the rule.</param>
/// <param name="Key">The permission the rule hands out or takes away.</param>
/// <param name="Effect">Whether the rule allows or denies.</param>
/// <param name="SubjectType">Whether the rule is about a user, a group or a role.</param>
/// <param name="SubjectId">The subject the rule is about.</param>
/// <param name="AclId">The id of the list the rule belongs to.</param>
/// <param name="Scope">The scope of the list the rule belongs to.</param>
/// <param name="Inheritance">Whether the list the rule belongs to inherits from its parent.</param>
/// <remarks>
/// The list the rule belongs to is part of the answer: a rule of the list of the tenant
/// applies to every resource of the tenant, and a rule of the list of a resource applies
/// to that resource alone. An operator that cannot tell the two apart cannot tell where
/// a rule fires.
/// </remarks>
public sealed record AdminAclEntryView(
    string Id,
    string Key,
    AclEffect Effect,
    SubjectType SubjectType,
    string SubjectId,
    string AclId,
    ResourceScope Scope,
    InheritanceMode Inheritance);

/// <summary>
/// Lists the permissions of the tenant, one page at a time.
/// </summary>
/// <remarks>
/// The evaluation is deny-overrides: one refusal refuses. The list is the editor of the
/// rules, not a decision: a rule that is in the list is not a permission the caller has.
/// <para>
/// The list is the list of the tenant: the rules of the lists of the resources are
/// edited by the editor of those lists, and they are not in this list.
/// </para>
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

public sealed class ListAdminAclEntriesHandler(IAdminAclRepository aclRepository)
    : IRequestHandler<ListAdminAclEntriesRequest, ListAdminAclEntriesResponse>
{
    public async Task<ListAdminAclEntriesResponse> HandleAsync(
        ListAdminAclEntriesRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var entries = await aclRepository.ListTenantEntriesAsync(request.TenantId, page, cancellationToken);

        return new ListAdminAclEntriesResponse(
            entries.Select(AdminAclEntries.ToView).ToArray(),
            page.PageNumber,
            page.PageSize,
            await aclRepository.CountTenantEntriesAsync(request.TenantId, cancellationToken));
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
    IAdminAclRepository aclRepository,
    IAdminUserGroupRepository userGroupRepository,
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

        // The rule names a subject, and the subject has to be there: a rule that names a
        // user or a group that is not in the tenant, or a role the platform does not
        // know, never fires — and the administration would believe in it for ever. Both
        // effects are refused: a rule that names nothing is a rule that never fires,
        // whatever it allows or denies.
        await AdminAclEntries.EnsureSubjectIsKnownAsync(
            userGroupRepository,
            request.TenantId,
            request.SubjectType,
            request.SubjectId,
            cancellationToken);

        var entry = AccessControlEntry.Create(
            request.SubjectType,
            request.SubjectId,
            key,
            request.Effect);

        var written = await aclRepository.AddTenantEntryAsync(request.TenantId, entry, cancellationToken);

        return new AddAdminAclEntryResponse(AdminAclEntries.ToView(written));
    }
}

/// <summary>
/// Removes one permission of the deny-overrides of the tenant.
/// </summary>
/// <remarks>
/// The contract names the id of the entry <c>acl_id</c>; it is the id of the entry, and
/// the entries are what the list of the permissions returns. A rule of another list is
/// not the caller's to take away: the editor of that list owns it, and the removal is
/// refused.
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

public sealed class DeleteAdminAclEntryHandler(IAdminAclRepository aclRepository)
    : IRequestHandler<DeleteAdminAclEntryRequest, DeleteAdminAclEntryResponse>
{
    public async Task<DeleteAdminAclEntryResponse> HandleAsync(
        DeleteAdminAclEntryRequest request,
        CancellationToken cancellationToken)
    {
        var outcome = await aclRepository.RemoveTenantEntryAsync(
            request.TenantId,
            request.EntryId,
            cancellationToken);

        switch (outcome)
        {
            case AclEntryRemoval.Removed:
                return new DeleteAdminAclEntryResponse(request.EntryId);

            case AclEntryRemoval.ForeignList:
                // The rule is there, and it belongs to the list of a resource: that list
                // is published and edited as a whole by the editor of that resource, and
                // the administration of the tenant does not reach it.
                throw new DomainConflictException(
                    $"The entry '{request.EntryId}' belongs to another list, and that list is not the one of the tenant.");

            default:
                throw new KeyNotFoundException($"The entry '{request.EntryId}' does not exist.");
        }
    }
}

/// <summary>
/// The one place a rule of the administration is assembled, and the one place the subject
/// of a rule is checked.
/// </summary>
internal static class AdminAclEntries
{
    /// <summary>
    /// Refuses a subject that is not there: a user or a group of the tenant, or a role
    /// the platform knows.
    /// </summary>
    public static async Task EnsureSubjectIsKnownAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        SubjectType subjectType,
        string subjectId,
        CancellationToken cancellationToken)
    {
        var known = subjectType switch
        {
            SubjectType.User =>
                await repository.GetUserAsync(tenantId, subjectId, cancellationToken) is not null,
            SubjectType.Group =>
                await repository.GetGroupAsync(tenantId, subjectId, cancellationToken) is not null,
            SubjectType.SystemRole => RoleName.IsKnown(subjectId),
            _ => false,
        };

        if (known)
        {
            return;
        }

        throw new ValidationException(
        [
            new ValidationFailure(
                nameof(subjectId),
                $"The subject '{subjectId}' is not one the tenant knows."),
        ]);
    }

    /// <summary>The rule, with the identity of the list it belongs to.</summary>
    public static AdminAclEntryView ToView(TenantAclEntry entry) =>
        new(
            entry.Entry.Id.ToString(),
            entry.Entry.PermissionKey.Value,
            entry.Entry.Effect,
            entry.Entry.SubjectType,
            entry.Entry.SubjectId,
            entry.AclId.ToString(),
            entry.Scope,
            entry.Inheritance);
}
