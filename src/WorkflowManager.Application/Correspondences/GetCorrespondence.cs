using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Reads one correspondence of the tenant.
/// </summary>
public sealed record GetCorrespondenceRequest
    : IRequest<GetCorrespondenceResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the correspondence belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The correspondence being read.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who reads the item.</summary>
    public string UserId { get; init; } = string.Empty;

    public string Action => "correspondence.read";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }
    }
}

/// <summary>The correspondence that was read.</summary>
public sealed record GetCorrespondenceResponse(CorrespondenceView Correspondence);

/// <summary>
/// Reads one correspondence of the tenant.
/// </summary>
public sealed class GetCorrespondenceHandler(
    ICorrespondenceRepository repository,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<GetCorrespondenceRequest, GetCorrespondenceResponse>
{
    public async Task<GetCorrespondenceResponse> HandleAsync(
        GetCorrespondenceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var correspondence = await repository.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (correspondence is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        // The level of the item is a default-deny (§4.5): an item of a level the caller
        // may not see is not read, and the refusal says the same thing as an item that
        // is not there.
        await CorrespondenceClearance.EnsureVisibleAsync(
            aclEvaluator,
            correspondence.Classification,
            request.UserId,
            request.TenantId,
            request.CorrespondenceId,
            cancellationToken);

        // The opening of the item is recorded here: the item that the officer holds is
        // opened for the first time, and the recall of an item nobody has read yet
        // depends on it. The write is conditional, so the opening of an item and the
        // recall of the same item cannot both happen.
        if (correspondence.CanBeFirstViewedBy(request.UserId))
        {
            var opened = await repository.TryMarkFirstViewAsync(
                correspondence.Id,
                request.TenantId,
                request.UserId,
                clock.UtcNow,
                cancellationToken);

            if (opened)
            {
                correspondence.MarkFirstView(clock.UtcNow);
            }
        }

        return new GetCorrespondenceResponse(CorrespondenceView.Of(correspondence));
    }
}
