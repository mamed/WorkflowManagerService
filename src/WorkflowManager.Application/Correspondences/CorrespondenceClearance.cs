using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// The clearance of a caller over the items of a level they may not see by default
/// (§4.5).
/// </summary>
/// <remarks>
/// The rule of the total order: a <c>Secret</c> or a <c>Restricted</c> item is not read
/// by a caller that has no clearance over it, and the refusal does not say whether the
/// item exists — the answer of the platform is the same for an item that is not there
/// and for an item the caller may not see.
/// <para>
/// The clearance is the permission <c>Workflow.Correspondence.ReadRestricted</c>, and it
/// is granted and revoked like any other one. The **question** is asked here and in no
/// other place: the read of an item, the read of its attachments, the read of its notes
/// and the read of its history ask the same question, and a copy of the question is a
/// copy that drifts.
/// </para>
/// <para>
/// The lists of the **boxes** and the **search** are the two surfaces that carry an
/// <c>include_restricted</c> of their own: there the caller asks for the levels on that
/// call, and the clearance is needed beside the ask. The rule of the levels lives in the
/// domain (<see cref="CorrespondenceLevelRules"/>).
/// </para>
/// </remarks>
internal static class CorrespondenceClearance
{
    /// <summary>
    /// The resource the clearance is asked on: the chain of the tenant covers every item
    /// of the tenant.
    /// </summary>
    private const string ClearanceResourceType = "Correspondence";

    /// <summary>
    /// Makes sure the caller may read an item of the level it carries.
    /// </summary>
    /// <param name="aclEvaluator">The evaluator of the permissions.</param>
    /// <param name="classification">The level of the item.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="tenantId">The tenant of the caller.</param>
    /// <param name="correspondenceId">The identity of the item.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    /// <exception cref="ResourceNotFoundException">
    /// The item is of a level the caller may not see. The refusal says the same thing as
    /// an item that is not there.
    /// </exception>
    public static async Task EnsureVisibleAsync(
        IAclEvaluator aclEvaluator,
        CorrespondenceClassification classification,
        string userId,
        string tenantId,
        Guid correspondenceId,
        CancellationToken cancellationToken)
    {
        if (classification == CorrespondenceClassification.Normal)
        {
            // The item is of the default level, and every caller of the tenant may see
            // it.
            return;
        }

        if (await IsClearedAsync(aclEvaluator, userId, tenantId, cancellationToken))
        {
            return;
        }

        throw new ResourceNotFoundException(
            $"The correspondence '{correspondenceId}' is not there.");
    }

    /// <summary>
    /// The levels of the rows the caller may read.
    /// </summary>
    /// <remarks>
    /// The rows of the attachments and of the notes carry a level of their own, and the
    /// rows of a level the caller may not see are left out of the list.
    /// </remarks>
    /// <param name="aclEvaluator">The evaluator of the permissions.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="tenantId">The tenant of the caller.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    public static async Task<IReadOnlyList<CorrespondenceClassification>> LevelsVisibleToAsync(
        IAclEvaluator aclEvaluator,
        string userId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var cleared = await IsClearedAsync(aclEvaluator, userId, tenantId, cancellationToken);

        return CorrespondenceLevelRules.AllowedLevels(cleared);
    }

    /// <summary>
    /// Whether the caller is cleared for the levels that are not the default one.
    /// </summary>
    /// <remarks>
    /// The question is asked here and in no other place, and it is asked against the
    /// chain of the tenant: the clearance is a right of the caller, and the two ways of
    /// asking it may not drift apart.
    /// </remarks>
    private static async Task<bool> IsClearedAsync(
        IAclEvaluator aclEvaluator,
        string userId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var decision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = userId,
                TenantId = tenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceReadRestricted,
                Scope = ResourceScope.Tenant,
                ResourceType = ClearanceResourceType,
                ResourceId = string.Empty,
            },
            cancellationToken);

        return decision.IsAllowed;
    }
}
