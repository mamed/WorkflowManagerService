using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Directory;
using WorkflowManager.Core.Preconditions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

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
    /// What the group is for, in the words of the administration; null leaves it as it
    /// was.
    /// </summary>
    public string? Description { get; init; }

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

        if (Kind is { } kind && !SubjectRecord.IsSubjectKind(kind))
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
    IAdminSubjectRepository subjects,
    IAdminRecordRepository records,
    IAdminGrantRepository grants,
    IDirectoryReader directory,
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
                new ValidationFailure("If-Match", "The version of the record is required."),
            ]);

        // The kind of the record is asked of the one place that knows it: the read, the
        // change and the removal of a record do not each re-derive it.
        var resolved = await AdminSubjects.ResolveAsync(
            subjects,
            request.TenantId,
            request.SubjectId,
            request.Kind,
            cancellationToken);

        if (resolved.Kind == SubjectType.Group)
        {
            var group = await subjects.GetGroupAsync(request.TenantId, request.SubjectId, cancellationToken)
                ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

            return await UpdateGroupAsync(request, group, expectedVersion, now, cancellationToken);
        }

        var user = resolved.User
            ?? await subjects.GetUserAsync(request.TenantId, request.SubjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

        return await UpdateUserAsync(request, user, expectedVersion, now, cancellationToken);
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
                new ValidationFailure("Members", "A user holds no members of its own."),
            ]);
        }

        if (request.Roles is not null)
        {
            AdminGrants.EnsureRolesAreKnown(request.Roles);
        }

        var written = await records.TryUpdateUserAsync(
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
            await records.ReplaceUserRolesAsync(
                request.TenantId,
                request.SubjectId,
                request.Roles,
                now,
                cancellationToken);
        }

        var updated = await subjects.GetUserAsync(request.TenantId, request.SubjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

        var roles = await subjects.ListUserRolesAsync(request.TenantId, [request.SubjectId], cancellationToken);

        var managed = await directory.ListManagedOrgUnitsAsync(
            request.TenantId,
            [request.SubjectId],
            cancellationToken);

        return new UpdateAdminSubjectResponse(AdminSubjectMapper.From(
            updated,
            roles.Select(role => role.RoleId).OrderBy(role => role, StringComparer.Ordinal).ToArray(),
            AdminSubjects.UnitsOf(managed, request.SubjectId)));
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
                    request.Roles is not null ? "Roles" : nameof(request.Enabled),
                    "A group holds no roles of its own and it is never disabled."),
            ]);
        }

        if (request.Members is not null)
        {
            await AdminGrants.EnsureMembersAreUsersAsync(
                subjects,
                request.TenantId,
                request.Members,
                cancellationToken);
        }

        var written = await records.TryUpdateGroupAsync(
            request.TenantId,
            request.SubjectId,
            expectedVersion,
            request.DisplayName ?? group.Name,
            request.Description ?? group.Description,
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
            await records.ReplaceGroupMembersAsync(
                request.TenantId,
                request.SubjectId,
                request.Members,
                now,
                cancellationToken);
        }

        var updated = await subjects.GetGroupAsync(request.TenantId, request.SubjectId, cancellationToken)
            ?? throw new KeyNotFoundException($"The subject '{request.SubjectId}' does not exist.");

        var members = await grants.ListGroupMembersAsync(request.TenantId, [request.SubjectId], cancellationToken);

        return new UpdateAdminSubjectResponse(AdminSubjectMapper.From(
            updated,
            members
                .Select(member => member.UserId)
                .OrderBy(member => member, StringComparer.Ordinal)
                .ToArray()));
    }
}
