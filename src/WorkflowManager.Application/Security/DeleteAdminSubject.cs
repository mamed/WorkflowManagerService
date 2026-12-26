using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Preconditions;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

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
/// <para>
/// The removal is **not** guarded by the version of the record: the contract of the CMS
/// declares the <c>If-Match</c> on the three routes that change a record, and the
/// removal is not one of them. A removal that asked for a version would be refused by a
/// caller that has no reason to carry one, and the record that the removal leaves behind
/// is a record that the administration decided to remove.
/// </para>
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

/// <summary>
/// The answer of the removal: what it did.
/// </summary>
/// <remarks>
/// The two outcomes are not the same act: a user is disabled and a group is removed. The
/// answer of the route is a <c>204</c> — the contract of the CMS declares the route of the
/// removal without a body, and the platform does not edit it — and the outcome travels in
/// the record of the trail, so the operator sees what the removal did.
/// </remarks>
public sealed record DeleteAdminSubjectResponse(string SubjectId, AdminSubjectRemoval Outcome)
    : ICarriesAuditRecords
{
    /// <summary>
    /// The record of the trail that says what the removal did.
    /// </summary>
    public IReadOnlyList<AuditRecord> AdditionalAuditRecords =>
    [
        new AuditRecord(
            Outcome == AdminSubjectRemoval.Disabled
                ? "Workflow.Admin.Subject.Disabled"
                : "Workflow.Admin.Subject.Removed",
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["subjectId"] = SubjectId,
            }),
    ];
}

public sealed class DeleteAdminSubjectHandler(
    IAdminSubjectRepository subjects,
    IAdminRecordRepository records)
    : IRequestHandler<DeleteAdminSubjectRequest, DeleteAdminSubjectResponse>
{
    public async Task<DeleteAdminSubjectResponse> HandleAsync(
        DeleteAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        // The removal asks the kind of the record and nothing else: the roles and the
        // members of the record are of no use to it.
        var resolved = await AdminSubjects.ResolveAsync(
            subjects,
            request.TenantId,
            request.SubjectId,
            request.Kind,
            cancellationToken);

        if (resolved.Kind == SubjectType.User)
        {
            await records.DisableUserAsync(request.TenantId, request.SubjectId, cancellationToken);

            return new DeleteAdminSubjectResponse(request.SubjectId, AdminSubjectRemoval.Disabled);
        }

        await records.RemoveGroupAsync(request.TenantId, request.SubjectId, cancellationToken);

        return new DeleteAdminSubjectResponse(request.SubjectId, AdminSubjectRemoval.Removed);
    }
}
