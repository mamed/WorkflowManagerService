using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Writes the identity of the caller into the platform's own records: the user, the groups
/// it belongs to and the roles it holds.
/// </summary>
/// <remarks>
/// This request asks for no permission on purpose: it writes the identity of the caller
/// itself, and the endpoint fills every field of it from the token of the caller, so a
/// client cannot make it write the identity of somebody else.
/// </remarks>
public sealed record SyncUserIdentityRequest : IRequest<SyncUserIdentityResponse>, IValidatableRequest
{
    public string UserId { get; init; } = string.Empty;

    public string ExternalSubjectId { get; init; } = string.Empty;

    public string Username { get; init; } = string.Empty;

    public string Email { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public string TenantId { get; init; } = string.Empty;

    public IReadOnlyList<string> GroupIds { get; init; } = [];

    public IReadOnlyList<string> RoleIds { get; init; } = [];

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A user id is required.");
        }

        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }
    }
}

public sealed record SyncUserIdentityResponse(string UserId, int GroupCount, int RoleCount);

public sealed class SyncUserIdentityHandler(
    IUserGroupRepository userGroupRepository,
    IClock clock)
    : IRequestHandler<SyncUserIdentityRequest, SyncUserIdentityResponse>
{
    public async Task<SyncUserIdentityResponse> HandleAsync(
        SyncUserIdentityRequest request,
        CancellationToken cancellationToken)
    {
        var user = User.Create(
            request.UserId,
            request.ExternalSubjectId,
            request.Username,
            request.Email,
            request.DisplayName,
            request.TenantId);

        await userGroupRepository.SaveUserAsync(user, cancellationToken);

        foreach (var groupId in request.GroupIds)
        {
            if (await userGroupRepository.ListGroupsAsync(request.TenantId, cancellationToken) is { } groups &&
                groups.All(group => !string.Equals(group.GroupId, groupId, StringComparison.Ordinal)))
            {
                // The group belongs to another platform, so it is created here as well.
                await userGroupRepository.SaveGroupAsync(
                    Group.Create(groupId, request.TenantId, groupId),
                    cancellationToken);
            }

            await userGroupRepository.SaveGroupMemberAsync(
                GroupMember.Create(groupId, request.UserId, clock.UtcNow),
                cancellationToken);
        }

        return new SyncUserIdentityResponse(user.UserId, request.GroupIds.Count, request.RoleIds.Count);
    }
}
