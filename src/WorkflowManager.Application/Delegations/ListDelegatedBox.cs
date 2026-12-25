using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Delegations;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Delegations;

/// <summary>
/// Reads a page of the items of the box of a delegating user, as the delegate sees them.
/// </summary>
/// <remarks>
/// This is the **delegated tab**: the delegate sees the box of the officer who delegated
/// to him, and the answer carries the indicator <c>is_delegated_view</c>. The indicator
/// is a **view indicator only** and not an authorization grant (Annex C): it says that
/// the caller is looking at a delegated tab, and it grants nothing.
/// <para>
/// The evaluation is <strong>deny-overrides</strong>: one refusal of the delegating user
/// refuses the delegated tab, and the items of the box are not listed.
/// </para>
/// </remarks>
public sealed record ListDelegatedBoxRequest
    : IRequest<ListDelegatedBoxResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the caller belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller, who is the delegate.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The delegation the view goes through.</summary>
    public Guid DelegationId { get; init; }

    /// <summary>The box of the delegating user that is read.</summary>
    public CorrespondenceBox Box { get; init; }

    /// <summary>
    /// Whether the caller asks for the items of a level they may not see by default.
    /// </summary>
    public bool IncludeRestricted { get; init; }

    public int PageNumber { get; init; } = PageRequest.FirstPageNumber;

    public int PageSize { get; init; } = PageRequest.DefaultPageSize;

    public string Action => "delegation.box_listed";

    public string ResourceType => "Delegation";

    public string ResourceId => DelegationId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceRead.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request asked for, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The record says which delegation and which box were read, and whether the ask for
    /// the items of a level was made. It says nothing about the items themselves: the
    /// subject and the body are forbidden in the trail (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["delegation_id"] = DelegationId.ToString(),
            ["box"] = Box.ToWire(),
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

        if (DelegationId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(DelegationId), "A delegation is required.");
        }
    }
}

/// <summary>
/// A page of the box of a delegating user, as the delegate sees it.
/// </summary>
/// <param name="DelegationId">The delegation the view goes through.</param>
/// <param name="DelegatorUserId">The officer whose box is read.</param>
/// <param name="IsDelegatedView">
/// Whether the caller is looking at a delegated tab. It is a view indicator and not an
/// authorization grant.
/// </param>
/// <param name="Items">The items of the page.</param>
/// <param name="PageNumber">The number of the page.</param>
/// <param name="PageSize">The size of the page.</param>
/// <param name="TotalCount">How many items the box holds.</param>
public sealed record ListDelegatedBoxResponse(
    Guid DelegationId,
    string DelegatorUserId,
    bool IsDelegatedView,
    IReadOnlyList<CorrespondenceView> Items,
    int PageNumber,
    int PageSize,
    int TotalCount);

/// <summary>
/// Reads a page of the box of a delegating user, as the delegate sees them.
/// </summary>
public sealed class ListDelegatedBoxHandler(
    IDelegationRepository repository,
    ICorrespondenceRepository correspondences,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<ListDelegatedBoxRequest, ListDelegatedBoxResponse>
{
    public async Task<ListDelegatedBoxResponse> HandleAsync(
        ListDelegatedBoxRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var delegation = await repository.FindAsync(
            request.DelegationId,
            request.TenantId,
            cancellationToken);

        if (delegation is null)
        {
            throw new ResourceNotFoundException(
                $"The delegation '{request.DelegationId}' is not there.");
        }

        if (!string.Equals(delegation.DelegateUserId, request.UserId, StringComparison.Ordinal))
        {
            // The delegated tab is the tab of the delegate: a caller who is not the
            // delegate of the delegation has no delegated view of anything.
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowCorrespondenceRead.Value,
                "Delegation",
                request.DelegationId.ToString());
        }

        await EnsureTheDelegationLendsAsync(request, delegation, cancellationToken);

        if (request.IncludeRestricted)
        {
            await EnsureClearedAsync(request, cancellationToken);
        }

        var page = new PageRequest(request.PageNumber, request.PageSize);

        // The box is the box of the delegating user: the items stay with their holder,
        // and the delegate reads them through the delegation.
        var filter = new CorrespondenceBoxFilter(
            request.TenantId,
            delegation.DelegatorUserId,
            request.Box,
            request.IncludeRestricted);

        var result = await correspondences.PageInBoxAsync(filter, page, cancellationToken);

        return new ListDelegatedBoxResponse(
            delegation.Id,
            delegation.DelegatorUserId,
            IsDelegatedView: true,
            result.Items.Select(CorrespondenceView.Of).ToArray(),
            page.PageNumber,
            page.PageSize,
            result.Total);
    }

    /// <summary>
    /// Evaluates the delegation with deny-overrides.
    /// </summary>
    /// <remarks>
    /// Two decisions are asked for: the one of the delegating user, who may or may not
    /// read their own box, and the one of the delegate, who may or may not read the box
    /// of somebody else. One refusal refuses the delegated tab, and the items of the box
    /// are not listed.
    /// </remarks>
    private async Task EnsureTheDelegationLendsAsync(
        ListDelegatedBoxRequest request,
        Delegation delegation,
        CancellationToken cancellationToken)
    {
        var delegatorDecision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = delegation.DelegatorUserId,
                TenantId = request.TenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceRead,
                Scope = ResourceScope.Tenant,
                ResourceType = "Correspondence",
                ResourceId = request.Box.ToWire(),
            },
            cancellationToken);

        var delegateDecision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = request.UserId,
                TenantId = request.TenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceRead,
                Scope = ResourceScope.Tenant,
                ResourceType = "Correspondence",
                ResourceId = request.Box.ToWire(),
            },
            cancellationToken);

        var decision = DelegationEvaluator.Evaluate(
            delegation,
            clock.UtcNow,
            delegatorDecision,
            delegateDecision);

        if (!decision.IsAllowed)
        {
            throw new DelegationRefusedException(nameof(request.DelegationId), decision.Reason);
        }
    }

    /// <summary>
    /// Makes sure the caller is cleared before the items of a level they may not see by
    /// default are read.
    /// </summary>
    private async Task EnsureClearedAsync(
        ListDelegatedBoxRequest request,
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
                ResourceId = request.Box.ToWire(),
            },
            cancellationToken);

        if (!decision.IsAllowed)
        {
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowCorrespondenceReadRestricted.Value,
                "Correspondence",
                request.Box.ToWire());
        }
    }
}
