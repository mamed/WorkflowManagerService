using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Directory;
using WorkflowManager.Core.Preconditions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// Lists the users and the groups of the tenant, one page at a time.
/// </summary>
/// <remarks>
/// The list is the administration's: it is a page of the tenant, and a caller may ask for
/// the users only or for the groups only. The tenant is the tenant of the caller, so the
/// list never crosses the boundary of a tenant.
/// </remarks>
public sealed record ListAdminSubjectsRequest
    : IRequest<ListAdminSubjectsResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    /// <summary>
    /// The kind the caller asks for; null asks for both, and the two are paged together.
    /// </summary>
    public SubjectType? Kind { get; init; }

    public string Action => "Workflow.Admin.Subjects.List";

    public string ResourceType => "AdminSubject";

    public string ResourceId => "subjects";

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (Kind is { } kind && !SubjectRecord.IsSubjectKind(kind))
        {
            yield return new ValidationFailure(nameof(Kind), "A record of the administration is a user or a group.");
        }
    }
}

public sealed record ListAdminSubjectsResponse(
    IReadOnlyList<AdminSubjectView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

public sealed class ListAdminSubjectsHandler(
    IAdminSubjectRepository subjects,
    IAdminGrantRepository grants,
    IDirectoryReader directory)
    : IRequestHandler<ListAdminSubjectsRequest, ListAdminSubjectsResponse>
{
    public async Task<ListAdminSubjectsResponse> HandleAsync(
        ListAdminSubjectsRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var window = request.Kind switch
        {
            SubjectType.User => await UsersAsync(request.TenantId, page, cancellationToken),
            SubjectType.Group => await GroupsAsync(request.TenantId, page, cancellationToken),
            _ => await BothAsync(request.TenantId, page, cancellationToken),
        };

        // The count is the count of the list that was asked for: the users only are
        // counted as users, and the groups only as groups.
        var total = request.Kind switch
        {
            SubjectType.User => await subjects.CountUsersAsync(request.TenantId, cancellationToken),
            SubjectType.Group => await subjects.CountGroupsAsync(request.TenantId, cancellationToken),
            _ => await subjects.CountSubjectsAsync(request.TenantId, cancellationToken),
        };

        return new ListAdminSubjectsResponse(
            window,
            page.PageNumber,
            page.PageSize,
            total);
    }

    /// <summary>
    /// The page of the users only. The store cuts the page, and the roles of the users of
    /// the page are read in one read.
    /// </summary>
    private async Task<IReadOnlyList<AdminSubjectView>> UsersAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var users = await subjects.ListUsersPageAsync(tenantId, page, cancellationToken);

        var roles = users.Count == 0
            ? []
            : await subjects.ListUserRolesAsync(
                tenantId,
                users.Select(user => user.UserId).ToArray(),
                cancellationToken);

        var managed = users.Count == 0
            ? new Dictionary<string, IReadOnlyList<Guid>>()
            : await directory.ListManagedOrgUnitsAsync(
                tenantId,
                users.Select(user => user.UserId).ToArray(),
                cancellationToken);

        return users
            .Select(user => AdminSubjectMapper.From(
                user,
                roles
                    .Where(role => role.UserId == user.UserId)
                    .Select(role => role.RoleId)
                    .OrderBy(role => role, StringComparer.Ordinal)
                    .ToArray(),
                AdminSubjects.UnitsOf(managed, user.UserId)))
            .ToArray();
    }

    /// <summary>The page of the groups only.</summary>
    private async Task<IReadOnlyList<AdminSubjectView>> GroupsAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var groups = await subjects.ListGroupsPageAsync(tenantId, page, cancellationToken);

        var members = groups.Count == 0
            ? []
            : await grants.ListGroupMembersAsync(
                tenantId,
                groups.Select(group => group.GroupId).ToArray(),
                cancellationToken);

        return groups
            .Select(group => AdminSubjectMapper.From(
                group,
                members
                    .Where(member => member.GroupId == group.GroupId)
                    .Select(member => member.UserId)
                    .OrderBy(member => member, StringComparer.Ordinal)
                    .ToArray()))
            .ToArray();
    }

    /// <summary>
    /// The page of the users and of the groups together.
    /// </summary>
    /// <remarks>
    /// The list is **one** list: the users first, then the groups, and inside each of
    /// them by name and by id. The page is cut by the store — two lists with two offsets
    /// would be a page that is neither the third page of the users nor the third page of
    /// the groups, and the count of the total would say something else than the list
    /// holds.
    /// </remarks>
    private async Task<IReadOnlyList<AdminSubjectView>> BothAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var records = await subjects.ListSubjectsPageAsync(tenantId, page, cancellationToken);

        var userIds = records
            .Where(subject => subject.Kind == SubjectType.User)
            .Select(subject => subject.Id)
            .ToArray();

        var groupIds = records
            .Where(subject => subject.Kind == SubjectType.Group)
            .Select(subject => subject.Id)
            .ToArray();

        var roles = userIds.Length == 0
            ? []
            : await subjects.ListUserRolesAsync(tenantId, userIds, cancellationToken);

        var members = groupIds.Length == 0
            ? []
            : await grants.ListGroupMembersAsync(tenantId, groupIds, cancellationToken);

        var managed = userIds.Length == 0
            ? new Dictionary<string, IReadOnlyList<Guid>>()
            : await directory.ListManagedOrgUnitsAsync(tenantId, userIds, cancellationToken);

        return records
            .Select<SubjectRecord, AdminSubjectView>(subject => subject switch
            {
                UserRecord user => AdminSubjectMapper.From(
                    user,
                    roles
                        .Where(role => role.UserId == user.Id)
                        .Select(role => role.RoleId)
                        .OrderBy(role => role, StringComparer.Ordinal)
                        .ToArray(),
                    AdminSubjects.UnitsOf(managed, user.Id)),
                GroupRecord group => AdminSubjectMapper.From(
                    group,
                    members
                        .Where(member => member.GroupId == group.Id)
                        .Select(member => member.UserId)
                        .OrderBy(member => member, StringComparer.Ordinal)
                        .ToArray()),
                _ => throw new InvalidOperationException(
                    $"The kind '{subject.Kind}' is not one of the administration."),
            })
            .ToArray();
    }
}
