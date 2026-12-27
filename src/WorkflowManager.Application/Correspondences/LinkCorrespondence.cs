using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Idempotency;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Links two correspondences: one item points at another one.
/// </summary>
/// <remarks>
/// The link is the work of the platform (D-8): the tables of Annex B belong to the
/// schema of the CMS and the platform stores them and serves them, and the
/// backend-for-frontend relays.
/// <para>
/// The guards are the guards of Annex A: the target must be **visible** to the caller,
/// it must not be the correspondence itself, and a cycle is refused on
/// <c>reply_to</c> and <c>forward_of</c> — a correspondence may not answer itself
/// through a chain of replies.
/// </para>
/// </remarks>
public sealed record CreateCorrespondenceLinkRequest
    : IRequest<CreateCorrespondenceLinkResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the items belong to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who creates the link.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The item the link is read from.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The other end of the link.</summary>
    public Guid LinkedCorrespondenceId { get; init; }

    /// <summary>The kind of the link.</summary>
    public CorrespondenceLinkType LinkType { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.linked";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceLink.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says the kind of the link and the item it points at. The subject and
    /// the body of the items are forbidden in the trail (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["link_type"] = LinkType.ToWire(),
            ["linked_correspondence_id"] = LinkedCorrespondenceId.ToString(),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }

        if (LinkedCorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(LinkedCorrespondenceId), "The other correspondence is required.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > IdempotencyKeyLimits.MaxLength)
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), $"A key of idempotency is at most {IdempotencyKeyLimits.MaxLength} characters long.");
        }
    }
}

/// <summary>The link that was created.</summary>
public sealed record CreateCorrespondenceLinkResponse(CorrespondenceLinkView Link);

/// <summary>
/// Links two correspondences.
/// </summary>
public sealed class CreateCorrespondenceLinkHandler(
    ICorrespondenceRepository correspondences,
    ICorrespondenceLinkRepository links,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<CreateCorrespondenceLinkRequest, CreateCorrespondenceLinkResponse>
{
    public async Task<CreateCorrespondenceLinkResponse> HandleAsync(
        CreateCorrespondenceLinkRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.CorrespondenceId == request.LinkedCorrespondenceId)
        {
            // The item cannot point at itself: the rule of Annex A, and not a payload
            // that cannot be read.
            throw new LinkRefusedException(
                nameof(request.LinkedCorrespondenceId),
                "A correspondence cannot be linked to itself.");
        }

        var source = await correspondences.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (source is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        var target = await correspondences.FindAsync(
            request.LinkedCorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (target is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.LinkedCorrespondenceId}' is not there.");
        }

        await EnsureVisibleAsync(request, target.Id, cancellationToken);

        var existing = await links.FindAsync(
            request.CorrespondenceId,
            request.LinkedCorrespondenceId,
            request.LinkType,
            request.TenantId,
            cancellationToken);

        if (existing is not null)
        {
            throw new DomainConflictException(
                "The correspondence is already linked to the other one in that way.");
        }

        if (request.LinkType is not CorrespondenceLinkType.Related &&
            await CreatesCycleAsync(request, cancellationToken))
        {
            // The item would answer itself through a chain of replies.
            throw new LinkRefusedException(
                nameof(request.LinkedCorrespondenceId),
                "The link would close a chain of answers: a correspondence may not answer itself.");
        }

        var link = CorrespondenceLink.Create(
            Guid.NewGuid(),
            request.TenantId,
            request.CorrespondenceId,
            request.LinkedCorrespondenceId,
            request.LinkType,
            request.UserId,
            clock.UtcNow);

        await links.AddAsync(link, cancellationToken);

        var classification = source.Classification.Effective(target.Classification);

        return new CreateCorrespondenceLinkResponse(
            CorrespondenceLinkView.Of(link, request.CorrespondenceId, classification));
    }

    /// <summary>
    /// Makes sure the caller may see the item the link points at.
    /// </summary>
    /// <remarks>
    /// The refusal does not say whether the item exists: a caller that may not see it
    /// learns nothing about it.
    /// </remarks>
    private async Task EnsureVisibleAsync(
        CreateCorrespondenceLinkRequest request,
        Guid targetId,
        CancellationToken cancellationToken)
    {
        var decision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = request.UserId,
                TenantId = request.TenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceRead,
                Scope = ResourceScope.Tenant,
                ResourceType = "Correspondence",
                ResourceId = targetId.ToString(),
            },
            cancellationToken);

        if (!decision.IsAllowed)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{targetId}' is not there.");
        }
    }

    /// <summary>
    /// Whether the link would close a chain of answers.
    /// </summary>
    /// <remarks>
    /// The chain is walked from the item the link points at: an item that answers the
    /// other one, and the other one answers it in turn, is a cycle. The kinds that are
    /// symmetric - <c>related</c> - are never a cycle.
    /// </remarks>
    private async Task<bool> CreatesCycleAsync(
        CreateCorrespondenceLinkRequest request,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<Guid>();
        var pending = new Queue<Guid>();
        pending.Enqueue(request.LinkedCorrespondenceId);

        while (pending.Count > 0)
        {
            var current = pending.Dequeue();

            if (!seen.Add(current))
            {
                continue;
            }

            var outgoing = await links.OutgoingAsync(current, request.TenantId, cancellationToken);

            foreach (var link in outgoing.Where(link =>
                link.LinkType is CorrespondenceLinkType.ReplyTo or CorrespondenceLinkType.ForwardOf))
            {
                if (link.LinkedCorrespondenceId == request.CorrespondenceId)
                {
                    return true;
                }

                pending.Enqueue(link.LinkedCorrespondenceId);
            }
        }

        return false;
    }
}

/// <summary>
/// Reads the links of a correspondence, from either side.
/// </summary>
public sealed record ListCorrespondenceLinksRequest
    : IRequest<ListCorrespondenceLinksResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the items belong to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who reads the links.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The item whose links are read.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The kind of link the page is restricted to, when the caller asks for one.</summary>
    public CorrespondenceLinkType? LinkType { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "correspondence.links_listed";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["link_type"] = LinkType?.ToWire() ?? string.Empty,
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }
    }
}

/// <summary>A page of the links of an item.</summary>
public sealed record ListCorrespondenceLinksResponse(
    IReadOnlyList<CorrespondenceLinkView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads the links of a correspondence, from either side.
/// </summary>
public sealed class ListCorrespondenceLinksHandler(
    ICorrespondenceRepository correspondences,
    ICorrespondenceLinkRepository links)
    : IRequestHandler<ListCorrespondenceLinksRequest, ListCorrespondenceLinksResponse>
{
    public async Task<ListCorrespondenceLinksResponse> HandleAsync(
        ListCorrespondenceLinksRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var source = await correspondences.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (source is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        var all = await links.ListAsync(
            request.CorrespondenceId,
            request.TenantId,
            request.LinkType,
            cancellationToken);

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var window = all
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToArray();

        // The protection of a link is computed at read time: the higher of the level of
        // the two items, so a link can never be less protected than the item it points
        // at (§4.5).
        var others = window
            .Select(link => OtherEnd(link, request.CorrespondenceId))
            .Distinct()
            .ToArray();

        var classifications = await correspondences.ClassificationsAsync(
            others,
            request.TenantId,
            cancellationToken);

        var items = window
            .Select(link => CorrespondenceLinkView.Of(
                link,
                request.CorrespondenceId,
                source.Classification.Effective(
                    classifications.TryGetValue(OtherEnd(link, request.CorrespondenceId), out var level)
                        ? level
                        : source.Classification)))
            .ToArray();

        return new ListCorrespondenceLinksResponse(
            items,
            page.PageNumber,
            page.PageSize,
            all.Count);
    }

    /// <summary>The other end of a link, read from one of its sides.</summary>
    private static Guid OtherEnd(CorrespondenceLink link, Guid readFrom) =>
        link.CorrespondenceId == readFrom ? link.LinkedCorrespondenceId : link.CorrespondenceId;
}

/// <summary>
/// Removes a link between two correspondences.
/// </summary>
/// <remarks>
/// The link is removed and not flagged: the movement log is the record of what happened,
/// and it carries the removal.
/// </remarks>
public sealed record RemoveCorrespondenceLinkRequest
    : IRequest<RemoveCorrespondenceLinkResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the items belong to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who removes the link.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The item the link is read from.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The other end of the link.</summary>
    public Guid LinkedCorrespondenceId { get; init; }

    /// <summary>The kind of the link.</summary>
    public CorrespondenceLinkType LinkType { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.unlinked";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceLink.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["link_type"] = LinkType.ToWire(),
            ["linked_correspondence_id"] = LinkedCorrespondenceId.ToString(),
        };

    public IEnumerable<ValidationFailure> Validate()
    {
        if (string.IsNullOrWhiteSpace(TenantId))
        {
            yield return new ValidationFailure(nameof(TenantId), "A tenant is required.");
        }

        if (string.IsNullOrWhiteSpace(UserId))
        {
            yield return new ValidationFailure(nameof(UserId), "A caller is required.");
        }

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }

        if (LinkedCorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(LinkedCorrespondenceId), "The other correspondence is required.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > IdempotencyKeyLimits.MaxLength)
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), $"A key of idempotency is at most {IdempotencyKeyLimits.MaxLength} characters long.");
        }
    }
}

/// <summary>The link that was removed.</summary>
public sealed record RemoveCorrespondenceLinkResponse(Guid Id);

/// <summary>
/// Removes a link between two correspondences.
/// </summary>
public sealed class RemoveCorrespondenceLinkHandler(
    ICorrespondenceLinkRepository links)
    : IRequestHandler<RemoveCorrespondenceLinkRequest, RemoveCorrespondenceLinkResponse>
{
    public async Task<RemoveCorrespondenceLinkResponse> HandleAsync(
        RemoveCorrespondenceLinkRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var link = await links.FindAsync(
            request.CorrespondenceId,
            request.LinkedCorrespondenceId,
            request.LinkType,
            request.TenantId,
            cancellationToken);

        if (link is null)
        {
            throw new ResourceNotFoundException(
                "The correspondence is not linked to the other one in that way.");
        }

        if (!await links.RemoveAsync(link.Id, request.TenantId, cancellationToken))
        {
            throw new ResourceNotFoundException(
                "The correspondence is not linked to the other one in that way.");
        }

        return new RemoveCorrespondenceLinkResponse(link.Id);
    }
}

/// <summary>A link of a correspondence, as the contract of the CMS carries it.</summary>
public sealed record CorrespondenceLinkView(
    Guid Id,
    Guid CorrespondenceId,
    Guid LinkedCorrespondenceId,
    string LinkType,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string Classification)
{
    /// <summary>
    /// The link, as it is read from one of its sides.
    /// </summary>
    /// <param name="link">The row of the link.</param>
    /// <param name="readFrom">The item the link is read from.</param>
    /// <param name="classification">
    /// The protection of the link, computed at read time as the higher of the level of
    /// the two items (§4.5).
    /// </param>
    public static CorrespondenceLinkView Of(
        CorrespondenceLink link,
        Guid readFrom,
        CorrespondenceClassification classification) =>
        new(
            link.Id,
            readFrom,
            link.CorrespondenceId == readFrom ? link.LinkedCorrespondenceId : link.CorrespondenceId,
            link.LinkType.ToWire(),
            link.CreatedBy,
            link.CreatedAtUtc,
            classification.ToWire());
}
