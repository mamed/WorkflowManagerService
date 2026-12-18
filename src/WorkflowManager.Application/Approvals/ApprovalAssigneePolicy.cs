using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Approvals;

/// <summary>
/// Decides who may act on a gate: the user it is assigned to, or a member of the group it
/// is assigned to.
/// </summary>
/// <remarks>
/// The three operations on a gate — approving, rejecting and delegating — share one rule.
/// The permission of the caller is checked by the pipeline; this policy answers the other
/// question: is this gate the caller's to decide? A member of an ancestor group counts,
/// because the membership is expanded to the ancestors of the group.
/// </remarks>
public sealed class ApprovalAssigneePolicy(
    IUserGroupRepository userGroupRepository,
    IActorContext actorContext)
{
    public async Task EnsureMayDecideAsync(
        ApprovalTask task,
        string tenantId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(task);

        var actorId = actorContext.UserId;
        if (string.IsNullOrWhiteSpace(actorId))
        {
            throw Denied(task);
        }

        if (!string.IsNullOrWhiteSpace(task.AssignedUserId) &&
            string.Equals(task.AssignedUserId, actorId, StringComparison.Ordinal))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(task.AssignedGroupId))
        {
            var memberships = await userGroupRepository.GetEffectiveGroupMembershipsAsync(
                tenantId,
                actorId,
                cancellationToken);

            if (memberships.Contains(task.AssignedGroupId))
            {
                return;
            }
        }

        throw Denied(task);
    }

    private static AuthorizationDeniedException Denied(ApprovalTask task) =>
        new(PermissionKey.WorkflowApprovalDecide.Value, "ApprovalTask", task.Id.ToString());
}
