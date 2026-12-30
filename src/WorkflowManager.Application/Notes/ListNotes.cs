using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Notes;

/// <summary>
/// Reads the notes of a correspondence.
/// </summary>
/// <remarks>
/// The list is the one of the item the caller may see: the notes of an item of another
/// tenant are not here, and the item itself has to be there.
/// </remarks>
public sealed record ListNotesRequest
    : IRequest<ListNotesResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The item the notes are about.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The caller who reads the notes.</summary>
    public string UserId { get; init; } = string.Empty;

    public string Action => "correspondence.notes_read";

    public string ResourceType => "Note";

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

/// <summary>The notes of the item.</summary>
public sealed record ListNotesResponse(IReadOnlyList<NoteView> Notes);

/// <summary>
/// Reads the notes of a correspondence.
/// </summary>
public sealed class ListNotesHandler(
    INoteRepository repository,
    ICorrespondenceRepository correspondences,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<ListNotesRequest, ListNotesResponse>
{
    public async Task<ListNotesResponse> HandleAsync(
        ListNotesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var correspondence = await correspondences.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (correspondence is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        // The item is behind the clearance of its level, and so are the notes it holds:
        // a note of a level the caller may not see is not read (§4.5).
        await CorrespondenceClearance.EnsureVisibleAsync(
            aclEvaluator,
            correspondence.Classification,
            request.UserId,
            request.TenantId,
            request.CorrespondenceId,
            cancellationToken);

        var visible = await CorrespondenceClearance.LevelsVisibleToAsync(
            aclEvaluator,
            request.UserId,
            request.TenantId,
            cancellationToken);

        var notes = await repository.ListAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        return new ListNotesResponse(
            notes
                .Where(note => visible.Contains(note.Classification))
                .Select(NoteView.Of)
                .ToArray());
    }
}
