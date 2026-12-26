using System.Globalization;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Preconditions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// One record of the administration: a user or a group of the tenant.
/// </summary>
/// <remarks>
/// The kind is part of the record and not a field that may be empty: a group has no
/// enabled state and a user has no members of its own, so the two do not carry the
/// fields of each other.
/// </remarks>
public abstract record AdminSubjectView(string Id, SubjectType Kind, string DisplayName, int Version);

/// <summary>A user of the tenant, as the administration sees it.</summary>
public sealed record AdminUserView(
    string Id,
    string DisplayName,
    IReadOnlyList<string> Roles,
    bool Enabled,
    int Version)
    : AdminSubjectView(Id, SubjectType.User, DisplayName, Version);

/// <summary>A group of the tenant, as the administration sees it.</summary>
public sealed record AdminGroupView(
    string Id,
    string DisplayName,
    IReadOnlyList<string> Members,
    int Version)
    : AdminSubjectView(Id, SubjectType.Group, DisplayName, Version);

/// <summary>
/// The one place a record of the administration is assembled.
/// </summary>
/// <remarks>
/// The read, the list, the creation and the change each answer a record of the
/// administration, and they must answer the same one: four places that build it
/// disagree, and the administration shows a record that says one thing on one route and
/// another thing on the next.
/// </remarks>
internal static class AdminSubjectMapper
{
    /// <summary>The record of a user, with the roles it holds.</summary>
    public static AdminUserView From(User user, IReadOnlyList<string> roles) =>
        new(user.UserId, user.DisplayName, roles, user.IsActive, user.Version);

    /// <summary>The record of a group, with the members it holds.</summary>
    public static AdminGroupView From(Group group, IReadOnlyList<string> members) =>
        new(group.GroupId, group.Name, members, group.Version);

    /// <summary>The record of a user of a page, with the roles it holds.</summary>
    public static AdminUserView From(UserRecord user, IReadOnlyList<string> roles) =>
        new(user.Id, user.DisplayName, roles, user.IsActive, user.Version);

    /// <summary>The record of a group of a page, with the members it holds.</summary>
    public static AdminGroupView From(GroupRecord group, IReadOnlyList<string> members) =>
        new(group.Id, group.DisplayName, members, group.Version);
}

/// <summary>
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

        if (Kind is { } kind && !AdminSubjects.IsSubjectKind(kind))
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

public sealed class ListAdminSubjectsHandler(IAdminUserGroupRepository repository)
    : IRequestHandler<ListAdminSubjectsRequest, ListAdminSubjectsResponse>
{
    public async Task<ListAdminSubjectsResponse> HandleAsync(
        ListAdminSubjectsRequest request,
        CancellationToken cancellationToken)
    {
        var page = new PageRequest(request.PageNumber, request.PageSize);

        var subjects = request.Kind switch
        {
            SubjectType.User => await UsersAsync(request.TenantId, page, cancellationToken),
            SubjectType.Group => await GroupsAsync(request.TenantId, page, cancellationToken),
            _ => await BothAsync(request.TenantId, page, cancellationToken),
        };

        // The count is the count of the list that was asked for: the users only are
        // counted as users, and the groups only as groups.
        var total = request.Kind switch
        {
            SubjectType.User => await repository.CountUsersAsync(request.TenantId, cancellationToken),
            SubjectType.Group => await repository.CountGroupsAsync(request.TenantId, cancellationToken),
            _ => await repository.CountSubjectsAsync(request.TenantId, cancellationToken),
        };

        return new ListAdminSubjectsResponse(
            subjects,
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
        var users = await repository.ListUsersPageAsync(tenantId, page, cancellationToken);

        var roles = users.Count == 0
            ? []
            : await repository.ListUserRolesAsync(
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
                    .ToArray()))
            .ToArray();
    }

    /// <summary>The page of the groups only.</summary>
    private async Task<IReadOnlyList<AdminSubjectView>> GroupsAsync(
        string tenantId,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var groups = await repository.ListGroupsPageAsync(tenantId, page, cancellationToken);

        var members = groups.Count == 0
            ? []
            : await repository.ListGroupMembersAsync(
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
        var subjects = await repository.ListSubjectsPageAsync(tenantId, page, cancellationToken);

        var userIds = subjects
            .Where(subject => subject.Kind == SubjectType.User)
            .Select(subject => subject.Id)
            .ToArray();

        var groupIds = subjects
            .Where(subject => subject.Kind == SubjectType.Group)
            .Select(subject => subject.Id)
            .ToArray();

        var roles = userIds.Length == 0
            ? []
            : await repository.ListUserRolesAsync(tenantId, userIds, cancellationToken);

        var members = groupIds.Length == 0
            ? []
            : await repository.ListGroupMembersAsync(tenantId, groupIds, cancellationToken);

        return subjects
            .Select<SubjectRecord, AdminSubjectView>(subject => subject switch
            {
                UserRecord user => AdminSubjectMapper.From(
                    user,
                    roles
                        .Where(role => role.UserId == user.Id)
                        .Select(role => role.RoleId)
                        .OrderBy(role => role, StringComparer.Ordinal)
                        .ToArray()),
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

/// <summary>
/// Creates a user or a group of the tenant.
/// </summary>
public sealed record CreateAdminSubjectRequest
    : IRequest<CreateAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public SubjectType Kind { get; init; }

    public string DisplayName { get; init; } = string.Empty;

    /// <summary>
    /// The mail of the person, when the administration knows it. A user of the
    /// administration carries it, so the record of the person is not empty.
    /// </summary>
    public string Email { get; init; } = string.Empty;

    public IReadOnlyList<string> Roles { get; init; } = [];

    public IReadOnlyList<string> Members { get; init; } = [];

    public string Action => "Workflow.Admin.Subject.Create";

    public string ResourceType => "AdminSubject";

    public string ResourceId => "subject";

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// The record says what was created and how many roles and members it was given. The
    /// name of the record is not in it: the name is what the caller of the administration
    /// typed, and the trail of the tenant is not a place for the text of a caller.
    /// </summary>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["kind"] = Kind.ToString(),
            ["roleCount"] = Roles.Count.ToString(CultureInfo.InvariantCulture),
            ["memberCount"] = Members.Count.ToString(CultureInfo.InvariantCulture),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (!AdminSubjects.IsSubjectKind(Kind))
        {
            yield return new ValidationFailure(nameof(Kind), "A record of the administration is a user or a group.");
        }

        if (string.IsNullOrWhiteSpace(DisplayName))
        {
            yield return new ValidationFailure(nameof(DisplayName), "A name is required.");
        }

        if (Kind == SubjectType.Group && Roles.Count > 0)
        {
            yield return new ValidationFailure(nameof(Roles), "A group holds no roles of its own.");
        }

        if (Kind == SubjectType.User && Members.Count > 0)
        {
            yield return new ValidationFailure(nameof(Members), "A user holds no members of its own.");
        }
    }
}

public sealed record CreateAdminSubjectResponse(AdminSubjectView Subject);

public sealed class CreateAdminSubjectHandler(
    IAdminUserGroupRepository repository,
    IClock clock)
    : IRequestHandler<CreateAdminSubjectRequest, CreateAdminSubjectResponse>
{
    public async Task<CreateAdminSubjectResponse> HandleAsync(
        CreateAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;

        if (request.Kind == SubjectType.Group)
        {
            await AdminGrants.EnsureMembersAreUsersAsync(
                repository,
                request.TenantId,
                request.Members,
                cancellationToken);

            var groupId = Guid.NewGuid().ToString("D");
            var group = Group.Create(groupId, request.TenantId, request.DisplayName);

            await repository.SaveGroupAsync(group, cancellationToken);
            await repository.ReplaceGroupMembersAsync(
                request.TenantId,
                groupId,
                request.Members,
                now,
                cancellationToken);

            var members = await repository.ListGroupMembersAsync(request.TenantId, groupId, cancellationToken);

            return new CreateAdminSubjectResponse(AdminSubjectMapper.From(
                group,
                members.OrderBy(member => member, StringComparer.Ordinal).ToArray()));
        }

        await AdminGrants.EnsureRolesAreKnownAsync(request.Roles);

        var userId = Guid.NewGuid().ToString("D");

        // The record of a person the administration creates carries no identity of the
        // provider: the person signs in through the provider, and the provider writes the
        // identity of its own. Until then, this row is the placeholder the administration
        // manages — the roles and the state of the person live here, and the person
        // itself is known by the mail the administration gave.
        var user = User.Create(
            userId,
            externalSubjectId: string.Empty,
            username: User.DeriveUsername(request.Email, request.DisplayName),
            email: request.Email,
            displayName: request.DisplayName,
            tenantId: request.TenantId);

        await repository.SaveUserAsync(user, cancellationToken);
        await repository.ReplaceUserRolesAsync(
            request.TenantId,
            userId,
            request.Roles,
            now,
            cancellationToken);

        var roles = await repository.ListUserRolesAsync(request.TenantId, userId, cancellationToken);

        return new CreateAdminSubjectResponse(AdminSubjectMapper.From(
            user,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray()));
    }
}

/// <summary>
/// Reads one user or one group of the tenant.
/// </summary>
public sealed record GetAdminSubjectRequest
    : IRequest<GetAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string SubjectId { get; init; } = string.Empty;

    /// <summary>
    /// The kind of the record, when the caller knows it. A record of the administration
    /// is a user or a group, and the kind is asked for rather than guessed: a record of
    /// one kind never hides a record of the other.
    /// </summary>
    public SubjectType? Kind { get; init; }

    public string Action => "Workflow.Admin.Subject.Read";

    public string ResourceType => "AdminSubject";

    public string ResourceId => SubjectId;

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(SubjectId))
        {
            yield return new ValidationFailure(nameof(SubjectId), "A subject is required.");
        }

        if (Kind is { } kind && !AdminSubjects.IsSubjectKind(kind))
        {
            yield return new ValidationFailure(nameof(Kind), "A record of the administration is a user or a group.");
        }
    }
}

public sealed record GetAdminSubjectResponse(AdminSubjectView Subject);

public sealed class GetAdminSubjectHandler(IAdminUserGroupRepository repository)
    : IRequestHandler<GetAdminSubjectRequest, GetAdminSubjectResponse>
{
    public async Task<GetAdminSubjectResponse> HandleAsync(
        GetAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var subject = await AdminSubjects.ReadAsync(
            repository,
            request.TenantId,
            request.SubjectId,
            request.Kind,
            cancellationToken);

        return new GetAdminSubjectResponse(subject);
    }
}

/// <summary>
/// The records of the administration: a user or a group, and the rules that read and
/// write them.
/// </summary>
internal static class AdminSubjects
{
    /// <summary>
    /// Whether the kind names a record of the administration. The access control names a
    /// third kind — the role — and a role is not a record of the administration.
    /// </summary>
    public static bool IsSubjectKind(SubjectType kind) =>
        kind is SubjectType.User or SubjectType.Group;

    /// <summary>
    /// The record the id names, and the kind it is.
    /// </summary>
    /// <remarks>
    /// The id of a record is a bare uuid, and the kind travels with the request: the
    /// caller names it in <c>?kind=user|group</c>, and the platform reads the kind it was
    /// given and no other. A caller that names no kind gets the user that carries the id,
    /// and the group is the one that is left — the two namespaces are apart by
    /// construction, so a record of one kind never hides a record of the other.
    /// </remarks>
    public static async Task<AdminSubjectView> ReadAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        string subjectId,
        SubjectType? kind,
        CancellationToken cancellationToken)
    {
        if (kind == SubjectType.Group)
        {
            return await ReadGroupAsync(repository, tenantId, subjectId, cancellationToken);
        }

        if (kind == SubjectType.User)
        {
            return await ReadUserAsync(repository, tenantId, subjectId, cancellationToken);
        }

        var user = await repository.GetUserAsync(tenantId, subjectId, cancellationToken);

        if (user is not null)
        {
            var roles = await repository.ListUserRolesAsync(tenantId, subjectId, cancellationToken);

            return AdminSubjectMapper.From(
                user,
                roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray());
        }

        return await ReadGroupAsync(repository, tenantId, subjectId, cancellationToken);
    }

    /// <summary>The user the id names, with its roles.</summary>
    public static async Task<AdminUserView> ReadUserAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        string userId,
        CancellationToken cancellationToken)
    {
        var user = await repository.GetUserAsync(tenantId, userId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{userId}' does not exist.");

        var roles = await repository.ListUserRolesAsync(tenantId, userId, cancellationToken);

        return AdminSubjectMapper.From(
            user,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray());
    }

    /// <summary>The group the id names, with its members.</summary>
    public static async Task<AdminGroupView> ReadGroupAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        string groupId,
        CancellationToken cancellationToken)
    {
        var group = await repository.GetGroupAsync(tenantId, groupId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{groupId}' does not exist.");

        var members = await repository.ListGroupMembersAsync(tenantId, groupId, cancellationToken);

        return AdminSubjectMapper.From(
            group,
            members.OrderBy(member => member, StringComparer.Ordinal).ToArray());
    }
}

/// <summary>
/// Changes the roles, the members, the name or the state of a user or a group of the
/// tenant.
/// </summary>
/// <remarks>
/// The change is the whole truth of the record: the roles that are not sent are taken
/// away, and the ones that are sent are written. A field that is not sent at all leaves
/// the record as it was.
/// <para>
/// The change carries the version of the record it changes: a change that carries a
/// version that is not the one of the row changes no row, and the caller is told that
/// the record moved on under its hand.
/// </para>
/// </remarks>
public sealed record UpdateAdminSubjectRequest
    : IRequest<UpdateAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string SubjectId { get; init; } = string.Empty;

    /// <summary>
    /// The kind of the record, when the caller knows it. A record of the administration
    /// is a user or a group, and the kind is asked for rather than guessed: a record of
    /// one kind never hides a record of the other.
    /// </summary>
    public SubjectType? Kind { get; init; }

    /// <summary>The name of the record; null leaves it as it was.</summary>
    public string? DisplayName { get; init; }

    /// <summary>The roles of a user; null leaves them as they are.</summary>
    public IReadOnlyList<string>? Roles { get; init; }

    /// <summary>The members of a group; null leaves them as they are.</summary>
    public IReadOnlyList<string>? Members { get; init; }

    /// <summary>Whether a user is enabled; null leaves it as it was.</summary>
    public bool? Enabled { get; init; }

    /// <summary>
    /// The version of the record the caller saw. A change that carries no version is
    /// refused: the caller has to say which version it changes.
    /// </summary>
    public int? ExpectedVersion { get; init; }

    public string Action => "Workflow.Admin.Subject.Update";

    public string ResourceType => "AdminSubject";

    public string ResourceId => SubjectId;

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rolesChanged"] = (Roles is null ? "no" : "yes"),
            ["membersChanged"] = (Members is null ? "no" : "yes"),
            ["enabledChanged"] = (Enabled is null ? "no" : "yes"),
            ["nameChanged"] = (DisplayName is null ? "no" : "yes"),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(SubjectId))
        {
            yield return new ValidationFailure(nameof(SubjectId), "A subject is required.");
        }

        if (Kind is { } kind && !AdminSubjects.IsSubjectKind(kind))
        {
            yield return new ValidationFailure(nameof(Kind), "A record of the administration is a user or a group.");
        }

        if (ExpectedVersion is null)
        {
            yield return new ValidationFailure(nameof(ExpectedVersion), "The version of the record is required.");
        }
    }
}

public sealed record UpdateAdminSubjectResponse(AdminSubjectView Subject);

public sealed class UpdateAdminSubjectHandler(
    IAdminUserGroupRepository repository,
    IClock clock)
    : IRequestHandler<UpdateAdminSubjectRequest, UpdateAdminSubjectResponse>
{
    public async Task<UpdateAdminSubjectResponse> HandleAsync(
        UpdateAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var expectedVersion = request.ExpectedVersion
            ?? throw new ValidationException(
            [
                new ValidationFailure(nameof(request.ExpectedVersion), "The version of the record is required."),
            ]);

        if (request.Kind == SubjectType.Group)
        {
            var group = await repository.GetGroupAsync(request.TenantId, request.SubjectId, cancellationToken)
                ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

            return await UpdateGroupAsync(request, group, expectedVersion, now, cancellationToken);
        }

        if (request.Kind == SubjectType.User)
        {
            var user = await repository.GetUserAsync(request.TenantId, request.SubjectId, cancellationToken)
                ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

            return await UpdateUserAsync(request, user, expectedVersion, now, cancellationToken);
        }

        // The caller named no kind: the user is looked for first, and the group is the
        // one that is left.
        var named = await repository.GetUserAsync(request.TenantId, request.SubjectId, cancellationToken);

        if (named is not null)
        {
            return await UpdateUserAsync(request, named, expectedVersion, now, cancellationToken);
        }

        var other = await repository.GetGroupAsync(request.TenantId, request.SubjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

        return await UpdateGroupAsync(request, other, expectedVersion, now, cancellationToken);
    }

    /// <summary>The change of a user: its roles, its name and its state.</summary>
    private async Task<UpdateAdminSubjectResponse> UpdateUserAsync(
        UpdateAdminSubjectRequest request,
        User user,
        int expectedVersion,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (request.Members is not null)
        {
            // A user holds no members of its own: the members are the ones of a
            // group. The write is refused, and the record of the refusal says why —
            // a record that says a change that did not happen is a record that lies.
            throw new ValidationException(
            [
                new ValidationFailure(nameof(request.Members), "A user holds no members of its own."),
            ]);
        }

        if (request.Roles is not null)
        {
            await AdminGrants.EnsureRolesAreKnownAsync(request.Roles);
        }

        var written = await repository.TryUpdateUserAsync(
            request.TenantId,
            request.SubjectId,
            expectedVersion,
            request.DisplayName ?? user.DisplayName,
            request.Enabled ?? user.IsActive,
            cancellationToken);

        if (!written)
        {
            throw new PreconditionFailedException(
                "AdminSubject",
                request.SubjectId,
                expectedVersion);
        }

        if (request.Roles is not null)
        {
            await repository.ReplaceUserRolesAsync(
                request.TenantId,
                request.SubjectId,
                request.Roles,
                now,
                cancellationToken);
        }

        var updated = await repository.GetUserAsync(request.TenantId, request.SubjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

        var roles = await repository.ListUserRolesAsync(request.TenantId, request.SubjectId, cancellationToken);

        return new UpdateAdminSubjectResponse(AdminSubjectMapper.From(
            updated,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray()));
    }

    /// <summary>The change of a group: its members and its name.</summary>
    private async Task<UpdateAdminSubjectResponse> UpdateGroupAsync(
        UpdateAdminSubjectRequest request,
        Group group,
        int expectedVersion,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (request.Roles is not null || request.Enabled is not null)
        {
            // A group holds no roles of its own and it is never disabled: it is removed
            // instead. The write is refused, and the record of the refusal says why.
            throw new ValidationException(
            [
                new ValidationFailure(
                    request.Roles is not null ? nameof(request.Roles) : nameof(request.Enabled),
                    "A group holds no roles of its own and it is never disabled."),
            ]);
        }

        if (request.Members is not null)
        {
            await AdminGrants.EnsureMembersAreUsersAsync(
                repository,
                request.TenantId,
                request.Members,
                cancellationToken);
        }

        var written = await repository.TryUpdateGroupAsync(
            request.TenantId,
            request.SubjectId,
            expectedVersion,
            request.DisplayName ?? group.Name,
            cancellationToken);

        if (!written)
        {
            throw new PreconditionFailedException(
                "AdminSubject",
                request.SubjectId,
                expectedVersion);
        }

        if (request.Members is not null)
        {
            await repository.ReplaceGroupMembersAsync(
                request.TenantId,
                request.SubjectId,
                request.Members,
                now,
                cancellationToken);
        }

        var updated = await repository.GetGroupAsync(request.TenantId, request.SubjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

        var members = await repository.ListGroupMembersAsync(request.TenantId, request.SubjectId, cancellationToken);

        return new UpdateAdminSubjectResponse(AdminSubjectMapper.From(
            updated,
            members.OrderBy(member => member, StringComparer.Ordinal).ToArray()));
    }
}

/// <summary>
/// What the removal of a record of the administration did.
/// </summary>
/// <remarks>
/// The two outcomes are not the same act: a user is disabled and a group is removed.
/// One flag that means both is a flag that says the wrong thing half of the time.
/// </remarks>
public enum AdminSubjectRemoval
{
    /// <summary>The user was disabled and stays in the records of the tenant.</summary>
    Disabled = 0,

    /// <summary>The group was removed with its memberships.</summary>
    Removed = 1,
}

/// <summary>
/// Disables a user or removes a group of the tenant.
/// </summary>
/// <remarks>
/// A user is disabled and not deleted: the trail of the tenant names the user, and a
/// deleted user would leave a hole in it. A group is removed, because a group of nobody
/// is not a group.
/// </remarks>
public sealed record DeleteAdminSubjectRequest
    : IRequest<DeleteAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string SubjectId { get; init; } = string.Empty;

    /// <summary>
    /// The kind of the record, when the caller knows it. A record of the administration
    /// is a user or a group, and the kind is asked for rather than guessed: a record of
    /// one kind never hides a record of the other.
    /// </summary>
    public SubjectType? Kind { get; init; }

    public string Action => "Workflow.Admin.Subject.Delete";

    public string ResourceType => "AdminSubject";

    public string ResourceId => SubjectId;

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["subjectId"] = SubjectId,
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(SubjectId))
        {
            yield return new ValidationFailure(nameof(SubjectId), "A subject is required.");
        }
    }
}

public sealed record DeleteAdminSubjectResponse(string SubjectId, AdminSubjectRemoval Outcome);

public sealed class DeleteAdminSubjectHandler(IAdminUserGroupRepository repository)
    : IRequestHandler<DeleteAdminSubjectRequest, DeleteAdminSubjectResponse>
{
    public async Task<DeleteAdminSubjectResponse> HandleAsync(
        DeleteAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var subject = await AdminSubjects.ReadAsync(
            repository,
            request.TenantId,
            request.SubjectId,
            request.Kind,
            cancellationToken);

        if (subject.Kind == SubjectType.User)
        {
            await repository.DisableUserAsync(request.TenantId, request.SubjectId, cancellationToken);

            return new DeleteAdminSubjectResponse(request.SubjectId, AdminSubjectRemoval.Disabled);
        }

        await repository.RemoveGroupAsync(request.TenantId, request.SubjectId, cancellationToken);

        return new DeleteAdminSubjectResponse(request.SubjectId, AdminSubjectRemoval.Removed);
    }
}

/// <summary>
/// The grants the administration writes: the roles of a user and the members of a group.
/// </summary>
/// <remarks>
/// A grant names a subject that has to be there: a role that the tenant does not know, or
/// a member that is not a user of the tenant, is a grant that never fires and that the
/// administration believes in. The access control refuses an unknown permission key the
/// same way.
/// </remarks>
internal static class AdminGrants
{
    /// <summary>Whether the role is one the tenant knows.</summary>
    public static bool IsKnownRole(string roleId) => RoleName.IsKnown(roleId);

    /// <summary>Refuses a role the tenant does not know.</summary>
    public static Task EnsureRolesAreKnownAsync(IReadOnlyCollection<string> roleIds)
    {
        foreach (var roleId in roleIds)
        {
            if (IsKnownRole(roleId))
            {
                continue;
            }

            throw new ValidationException(
            [
                new ValidationFailure(nameof(roleIds), $"The role '{roleId}' is not one the tenant knows."),
            ]);
        }

        return Task.CompletedTask;
    }

    /// <summary>Refuses a member that is not a user of the tenant.</summary>
    public static async Task EnsureMembersAreUsersAsync(
        IAdminUserGroupRepository repository,
        string tenantId,
        IReadOnlyCollection<string> userIds,
        CancellationToken cancellationToken)
    {
        foreach (var userId in userIds)
        {
            var user = await repository.GetUserAsync(tenantId, userId, cancellationToken);

            if (user is not null)
            {
                continue;
            }

            throw new ValidationException(
            [
                new ValidationFailure(nameof(userIds), $"The user '{userId}' is not one the tenant knows."),
            ]);
        }
    }
}
