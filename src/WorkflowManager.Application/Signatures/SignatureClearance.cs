using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Signatures;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Signatures;

/// <summary>
/// The clearance of a caller over the records of the signatures of a level (§4.5).
/// </summary>
/// <remarks>
/// The rule of the total order: a record of a level the caller may not see is excluded
/// from the list and is only read when the caller is cleared. The clearance is the
/// permission <c>Workflow.SignatureRecord.ReadRestricted</c>, and it is granted and
/// revoked like any other one.
/// <para>
/// The rule lives here and in no other place: the list of the signatures of a document
/// and the read of one record ask the same question, and a copy of a rule drifts. The
/// rule of the level itself lives in the domain (<see cref="SignaturePolicy"/>).
/// </para>
/// <para>
/// The clearance is a right of the **caller** and not of the record, so it is asked
/// against one chain — the chain of the tenant — and never against the chain of a
/// record.
/// </para>
/// </remarks>
internal static class SignatureClearance
{
    /// <summary>
    /// The resource the clearance is asked on: the list of the tenant that covers every
    /// record of the tenant.
    /// </summary>
    private const string ClearanceResourceType = "SignatureRecord";

    /// <summary>
    /// The levels of the records the caller may see.
    /// </summary>
    /// <remarks>
    /// The default level is visible to every caller of the tenant, and the other two
    /// need the clearance. The clearance is asked once for the tenant: it is a right of
    /// the caller and not of the record.
    /// </remarks>
    public static async Task<IReadOnlyList<CorrespondenceClassification>> LevelsVisibleToAsync(
        IAclEvaluator aclEvaluator,
        string userId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var cleared = await IsClearedAsync(aclEvaluator, userId, tenantId, cancellationToken);

        return SignaturePolicy.LevelsVisibleTo(cleared);
    }

    /// <summary>
    /// The words of a refusal that does not say whether the thing exists.
    /// </summary>
    /// <remarks>
    /// A caller that may not see a document of a level the caller may not see must not
    /// be able to tell it apart from a document that does not exist: the two refusals
    /// therefore carry the same words (§4.5). The words live here and in no other
    /// place, so a copy of them cannot drift.
    /// </remarks>
    /// <param name="what">The name of what the caller asked for.</param>
    /// <param name="id">The identity of what the caller asked for.</param>
    /// <returns>The message of the refusal.</returns>
    public static string NotThere(string what, string id) => $"The {what} '{id}' is not there.";

    /// <summary>
    /// The record is visible to the caller, or the call is refused.
    /// </summary>
    /// <remarks>
    /// The refusal does not say whether the record exists: a caller that may not see a
    /// record of a level learns nothing about it.
    /// </remarks>
    /// <param name="aclEvaluator">The evaluator of the permissions.</param>
    /// <param name="classification">The level of the record.</param>
    /// <param name="userId">The caller.</param>
    /// <param name="tenantId">The tenant of the caller.</param>
    /// <param name="id">The identity of what the caller asked for.</param>
    /// <param name="what">The name of what the caller asked for.</param>
    /// <param name="cancellationToken">The token of the cancellation.</param>
    public static async Task EnsureVisibleAsync(
        IAclEvaluator aclEvaluator,
        CorrespondenceClassification classification,
        string userId,
        string tenantId,
        string id,
        string what,
        CancellationToken cancellationToken)
    {
        var cleared = await IsClearedAsync(aclEvaluator, userId, tenantId, cancellationToken);

        if (SignaturePolicy.IsVisible(classification, cleared))
        {
            return;
        }

        throw new ResourceNotFoundException(
            NotThere(what, id));
    }

    /// <summary>
    /// Whether the caller is cleared for the records of the levels that are not the
    /// default one.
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
                PermissionKey = PermissionKey.WorkflowSignatureRecordReadRestricted,
                Scope = ResourceScope.Tenant,
                ResourceType = ClearanceResourceType,
                ResourceId = string.Empty,
            },
            cancellationToken);

        return decision.IsAllowed;
    }
}
