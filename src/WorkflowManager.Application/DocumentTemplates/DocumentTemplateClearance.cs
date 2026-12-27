using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.DocumentTemplates;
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
/// the same question, and a copy of a rule drifts. The rule of the level itself lives in
/// the domain (<see cref="DocumentTemplatePolicy"/>).
/// </para>
/// <para>
/// The clearance is a right of the **caller** and not of the template, so it is asked
/// against one chain — the chain of the tenant — and never against the chain of a
/// template. A template that a tenant protects more tightly than its other templates
/// does not take the clearance away from its officers: the clearance is granted once
/// for the tenant, and the level of the template decides what it covers.
/// </para>
/// </remarks>
internal static class DocumentTemplateClearance
{
    /// <summary>
    /// The resource the clearance is asked on: the list of the tenant that covers every
    /// template of the tenant.
    /// </summary>
    private const string ClearanceResourceType = "DocumentTemplate";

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
        var cleared = await IsClearedAsync(aclEvaluator, userId, tenantId, cancellationToken);

        return DocumentTemplatePolicy.LevelsVisibleTo(cleared);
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
        var cleared = await IsClearedAsync(aclEvaluator, userId, tenantId, cancellationToken);

        if (DocumentTemplatePolicy.IsVisible(classification, cleared))
        {
            return;
        }

        throw new AuthorizationDeniedException(
            PermissionKey.WorkflowDocumentTemplateReadRestricted.Value,
            ClearanceResourceType,
            templateId);
    }

    /// <summary>
    /// Whether the caller is cleared for the templates of the levels that are not the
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
                PermissionKey = PermissionKey.WorkflowDocumentTemplateReadRestricted,
                Scope = ResourceScope.Tenant,
                ResourceType = ClearanceResourceType,
                ResourceId = string.Empty,
            },
            cancellationToken);

        return decision.IsAllowed;
    }
}
