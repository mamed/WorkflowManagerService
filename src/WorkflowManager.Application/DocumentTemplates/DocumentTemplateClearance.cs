using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.DocumentTemplates;

/// <summary>
/// The clearance of a caller over the templates of a level (D17).
/// </summary>
/// <remarks>
/// The rule of the total order (§4.5): a template of a level the caller may not see is
/// excluded from the studio, and it is only read when the caller is cleared. The
/// clearance is the permission <c>Workflow.DocumentTemplate.ReadRestricted</c>, and it
/// is granted and revoked like any other one.
/// <para>
/// The rule lives here and in no other place: the list and the read of a template ask
/// the same question, and a copy of a rule drifts.
/// </para>
/// </remarks>
internal static class DocumentTemplateClearance
{
    /// <summary>
    /// The levels of the templates the caller may see.
    /// </summary>
    /// <remarks>
    /// The default level is visible to every caller of the tenant, and the other two
    /// need the clearance. The clearance is asked once for the tenant: it is a right of
    /// the caller and not of the template.
    /// </remarks>
    public static async Task<IReadOnlyList<CorrespondenceClassification>> LevelsVisibleToAsync(
        IAclEvaluator aclEvaluator,
        string userId,
        string tenantId,
        CancellationToken cancellationToken)
    {
        var levels = new List<CorrespondenceClassification> { CorrespondenceClassification.Normal };

        if (await IsClearedAsync(aclEvaluator, userId, tenantId, "DocumentTemplate", string.Empty, cancellationToken))
        {
            levels.Add(CorrespondenceClassification.Secret);
            levels.Add(CorrespondenceClassification.Restricted);
        }

        return levels;
    }

    /// <summary>
    /// The template is visible to the caller, or the call is refused.
    /// </summary>
    /// <remarks>
    /// The refusal does not say whether the template exists: a caller that may not see a
    /// template of a level learns nothing about it.
    /// </remarks>
    public static async Task EnsureVisibleAsync(
        IAclEvaluator aclEvaluator,
        CorrespondenceClassification classification,
        string userId,
        string tenantId,
        string templateId,
        CancellationToken cancellationToken)
    {
        if (classification == CorrespondenceClassification.Normal)
        {
            // The default level: every caller of the tenant may see it.
            return;
        }

        if (!await IsClearedAsync(aclEvaluator, userId, tenantId, "DocumentTemplate", templateId, cancellationToken))
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowDocumentTemplateReadRestricted.Value,
                "DocumentTemplate",
                templateId);
        }
    }

    /// <summary>
    /// Whether the caller is cleared for the templates of the levels that are not the
    /// default one.
    /// </summary>
    private static async Task<bool> IsClearedAsync(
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
                PermissionKey = PermissionKey.WorkflowDocumentTemplateReadRestricted,
                Scope = ResourceScope.Tenant,
                ResourceType = resourceType,
                ResourceId = resourceId,
            },
            cancellationToken);

        return decision.IsAllowed;
    }
}
