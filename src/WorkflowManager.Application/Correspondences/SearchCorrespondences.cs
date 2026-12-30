using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Correspondences;

/// <summary>
/// Searches the clean text of the OCR of the documents of the caller.
/// </summary>
/// <remarks>
/// The search runs over the **OCR** of the documents, so a word that was only written on a
/// scanned page is found. The search covers the boxes of the caller: the items he holds
/// and the items he was copied on or watches. Every list of the platform is the list of
/// the caller, and the search is a list too.
/// <para>
/// The rule of the total order (§4.5) is a default-deny: a <c>Secret</c> or a
/// <c>Restricted</c> item is not in the answer, unless the caller is cleared and asks
/// for it on this call. A caller that is not cleared is refused, and the refusal does not
/// say whether such an item exists.
/// </para>
/// </remarks>
public sealed record SearchCorrespondencesRequest
    : IRequest<SearchCorrespondencesResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller who searches.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The words to look for.</summary>
    public string Words { get; init; } = string.Empty;

    /// <summary>The box the search is restricted to, when the caller names one.</summary>
    public CorrespondenceBox? Box { get; init; }

    /// <summary>The state the search is restricted to, when the caller names one.</summary>
    public CorrespondenceState? State { get; init; }

    /// <summary>
    /// Whether the caller asks for the items of a level they may not see by default.
    /// </summary>
    /// <remarks>
    /// The ask is only answered when the caller is cleared: the clearance is a permission
    /// of the platform, and the request is audited either way.
    /// </remarks>
    public bool IncludeRestricted { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "correspondence.searched";

    public string ResourceType => "Correspondence";

    /// <summary>The search is not a resource of its own: it reads the items of the caller.</summary>
    public string ResourceId => "search";

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request asked for, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The request for the items of a level the caller may not see is audited (§4.5), so
    /// the record says which box and which state were asked for and whether the ask was
    /// made. It says nothing about the words that were looked for and nothing about the
    /// items themselves: the subject and the body are forbidden in the trail.
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["box"] = Box?.ToWire() ?? "all",
            ["state"] = State?.ToWire() ?? "all",
            ["include_restricted"] = IncludeRestricted ? "true" : "false",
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

        if (string.IsNullOrWhiteSpace(Words))
        {
            yield return new ValidationFailure(nameof(Words), "The words to look for are required.");
        }
        else if (Words.Length > MaxWordsLength)
        {
            yield return new ValidationFailure(
                nameof(Words),
                $"The words to look for are at most {MaxWordsLength} characters long.");
        }

        if (Box is CorrespondenceBox.Hidden)
        {
            // The hidden box is the box of the items the caller hid: a search that found
            // them would bring them back to a box he never asked for.
            yield return new ValidationFailure(nameof(Box), "The hidden box is not searched.");
        }
    }

    /// <summary>The largest number of characters the words of a search may hold.</summary>
    public const int MaxWordsLength = 500;
}

/// <summary>A page of the hits of the search.</summary>
public sealed record SearchCorrespondencesResponse(
    IReadOnlyList<CorrespondenceSearchHitView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Searches the clean text of the OCR of the documents of the caller.
/// </summary>
public sealed class SearchCorrespondencesHandler(
    ICorrespondenceSearchRepository repository,
    IAclEvaluator aclEvaluator)
    : IRequestHandler<SearchCorrespondencesRequest, SearchCorrespondencesResponse>
{
    public async Task<SearchCorrespondencesResponse> HandleAsync(
        SearchCorrespondencesRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.IncludeRestricted)
        {
            await EnsureClearedAsync(request, cancellationToken);
        }

        var page = new PageRequest(request.PageNumber, request.PageSize);

        var query = new CorrespondenceSearchQuery
        {
            TenantId = request.TenantId,
            UserId = request.UserId,
            Words = request.Words,
            Box = request.Box,
            State = request.State,
            AllowedLevels = CorrespondenceLevelRules.AllowedLevels(request.IncludeRestricted),
        };

        var result = await repository.SearchAsync(query, page, cancellationToken);

        var items = result.Items
            .Select(CorrespondenceSearchHitView.Of)
            .ToArray();

        return new SearchCorrespondencesResponse(
            items,
            page.PageNumber,
            page.PageSize,
            result.Total);
    }

    /// <summary>
    /// Makes sure the caller is cleared before the items of a level they may not see by
    /// default are searched.
    /// </summary>
    /// <remarks>
    /// The refusal says that the permission was denied and nothing else: the caller must
    /// not learn whether such an item exists.
    /// </remarks>
    private async Task EnsureClearedAsync(
        SearchCorrespondencesRequest request,
        CancellationToken cancellationToken)
    {
        var decision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = request.UserId,
                TenantId = request.TenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceReadRestricted,
                Scope = ResourceScope.Tenant,
                ResourceType = "Correspondence",
                ResourceId = "search",
            },
            cancellationToken);

        if (!decision.IsAllowed)
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowCorrespondenceReadRestricted.Value,
                "Correspondence",
                "search");
        }
    }
}
