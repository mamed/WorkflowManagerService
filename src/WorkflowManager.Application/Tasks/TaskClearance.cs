using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Tasks;

namespace WorkflowManager.Application.Tasks;

/// <summary>
/// The clearance of a caller over the tasks of a level they may not see by default.
/// </summary>
/// <remarks>
/// The rule is the one of the total order (§4.5): a task of a level the caller may not
/// see is neither listed nor counted, and the caller is refused without being told
/// whether such a task exists.
/// <para>
/// The **question** is asked here and in no other place: the queues, the read of one
/// task and the read of one stage all ask it, and a copy of the question is a copy that
/// drifts. The rule of the level itself lives in the domain (`TaskLevelFilter`), and
/// the permission that answers it is the one of the clearance.
/// </para>
/// </remarks>
internal static class TaskClearance
{
    /// <summary>
    /// Makes sure the caller may see a record of the level it carries.
    /// </summary>
    /// <param name="aclEvaluator">The evaluator of the permissions.</param>
    /// <param name="classification">The level of the record.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="tenantId">The tenant of the caller.</param>
    /// <param name="resourceType">The kind of the record.</param>
    /// <param name="resourceId">The identity of the record.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    public static async Task EnsureVisibleAsync(
        IAclEvaluator aclEvaluator,
        CorrespondenceClassification classification,
        string userId,
        string tenantId,
        string resourceType,
        string resourceId,
        CancellationToken cancellationToken)
    {
        if (new TaskLevelFilter(IncludeRestricted: false).Allows(classification))
        {
            // The record is of the default level, and every caller may see it.
            return;
        }

        await EnsureClearedAsync(
            aclEvaluator,
            userId,
            tenantId,
            resourceType,
            resourceId,
            cancellationToken);
    }

    /// <summary>
    /// Refuses a caller that is not cleared to ask for the records of a level they may
    /// not see.
    /// </summary>
    /// <remarks>
    /// The refusal says that the permission was denied and nothing else: the caller must
    /// not learn whether such a record exists.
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
                PermissionKey = PermissionKey.WorkflowTaskReadRestricted,
                Scope = ResourceScope.Tenant,
                ResourceType = resourceType,
                ResourceId = resourceId,
            },
            cancellationToken);

        if (!decision.IsAllowed)
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowTaskReadRestricted.Value,
                resourceType,
                resourceId);
        }
    }
}
