using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The clearance of a caller over the tasks of a level they may not see by default.
/// </summary>
/// <remarks>
/// The rule is the one of the total order (§4.5): a task of a level the caller may not
/// see is neither listed nor counted, and the caller is refused without being told
/// whether such a task exists.
/// </remarks>
internal static class TaskClearance
{
    /// <summary>
    /// Refuses a caller that is not cleared to ask for the tasks of a level they may not
    /// see.
    /// </summary>
    /// <remarks>
    /// The refusal says that the permission was denied and nothing else: the caller must
    /// not learn whether such a task exists.
    /// </remarks>
    public static async Task EnsureClearedAsync(
        IAclEvaluator aclEvaluator,
        string userId,
        string tenantId,
        string resourceType,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var decision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = userId,
                TenantId = tenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceReadRestricted,
                Scope = ResourceScope.Tenant,
                ResourceType = resourceType,
                ResourceId = resourceId,
            },
            cancellationToken);

        if (!decision.IsAllowed)
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowCorrespondenceReadRestricted.Value,
                resourceType,
                resourceId);
        }
    }
}
