using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Directory;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Security;

/// <summary>
/// Reads one user or one group of the tenant.
/// </summary>
public sealed record GetAdminSubjectRequest
    : IRequest<GetAdminSubjectResponse>, IValidatableRequest, IAuthorizableRequest
{
    public string TenantId { get; init; } = string.Empty;

    public string SubjectId { get; init; } = string.Empty;

    /// <summary>
    /// The kind of the record, when the caller knows it. A record of the administration
    /// is a user or a group, and the kind is asked for rather than guessed: a record of
    /// one kind never hides a record of the other.
    /// </summary>
    public SubjectType? Kind { get; init; }

    public string Action => "Workflow.Admin.Subject.Read";

    public string ResourceType => "AdminSubject";

    public string ResourceId => SubjectId;

    public string RequiredPermission => PermissionKey.WorkflowAdminManage.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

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
    }
}

public sealed record GetAdminSubjectResponse(AdminSubjectView Subject);

public sealed class GetAdminSubjectHandler(
    IAdminSubjectRepository subjects,
    IAdminGrantRepository grants,
    IDirectoryReader directory)
    : IRequestHandler<GetAdminSubjectRequest, GetAdminSubjectResponse>
{
    public async Task<GetAdminSubjectResponse> HandleAsync(
        GetAdminSubjectRequest request,
        CancellationToken cancellationToken)
    {
        var subject = await AdminSubjects.ReadAsync(
            subjects,
            grants,
            directory,
            request.TenantId,
            request.SubjectId,
            request.Kind,
            cancellationToken);

        return new GetAdminSubjectResponse(subject);
    }
}
