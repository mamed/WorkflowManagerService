using WorkflowManager.Application.Correspondences;
using WorkflowManager.Application.Requests;
using WorkflowManager.Application.Transfers;
using WorkflowManager.Core.Abstractions;
using WorkflowManager.Core.Correspondences;
using WorkflowManager.Core.Delegations;
using WorkflowManager.Core.Security;
using WorkflowManager.Core.Transfers;
using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Application.Delegations;

/// <summary>
/// Routes an item of a delegating user, by the delegate who acts in his name.
/// </summary>
/// <remarks>
/// The delegation is a <strong>capability</strong> and not an ownership: the item stays
/// with the officer who holds it until the routing moves it, and the delegation never
/// moves an item by itself.
/// <para>
/// The evaluation is <strong>deny-overrides</strong>: one refusal of the delegating user
/// refuses the routing, and the item never leaves the holder. The refusal of the delegate
/// refuses as well: a delegation lends, it does not grant.
/// </para>
/// </remarks>
public sealed record TransferOnBehalfRequest
    : IRequest<TransferOnBehalfResponse>, IValidatableRequest, IAuthorizableRequest
{
    /// <summary>The tenant the item belongs to. It comes from the token.</summary>
    public string TenantId { get; init; } = string.Empty;

    /// <summary>The caller, who is the delegate.</summary>
    public string UserId { get; init; } = string.Empty;

    /// <summary>The delegation the routing goes through.</summary>
    public Guid DelegationId { get; init; }

    /// <summary>The item that is routed.</summary>
    public Guid CorrespondenceId { get; init; }

    /// <summary>The kind of the transfer.</summary>
    public TransferKind Kind { get; init; }

    /// <summary>
    /// The officer the item goes to, for the kinds that name one.
    /// </summary>
    public string? ToUserId { get; init; }

    /// <summary>The reason of the transfer, when the delegate wrote one.</summary>
    public string? Reason { get; init; }

    /// <summary>The key of the write (D11).</summary>
    public string IdempotencyKey { get; init; } = string.Empty;

    public string Action => "correspondence.transferred";

    public string ResourceType => "Correspondence";

    public string ResourceId => CorrespondenceId.ToString();

    public string RequiredPermission => PermissionKey.WorkflowCorrespondenceTransfer.Value;

    public ResourceScope Scope => ResourceScope.Tenant;

    /// <summary>
    /// What the request changed, in a form that is safe to keep.
    /// </summary>
    /// <remarks>
    /// The trail carries the kind of the transfer and the delegation it went through. The
    /// reason of the delegate is his own text, and it stays with the transfer and not in
    /// the trail (Annex E).
    /// </remarks>
    public IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["transfer_kind"] = Kind.ToWire(),
            ["to_user_id"] = ToUserId ?? string.Empty,
            ["delegation_id"] = DelegationId.ToString(),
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

        if (CorrespondenceId == Guid.Empty)
        {
            yield return new ValidationFailure(nameof(CorrespondenceId), "The correspondence is required.");
        }

        if (Kind is TransferKind.Send or TransferKind.AdvancedTransfer or TransferKind.DirectSend &&
            string.IsNullOrWhiteSpace(ToUserId))
        {
            yield return new ValidationFailure(nameof(ToUserId), "The officer the item goes to is required.");
        }
        else if (ToUserId is { Length: > 128 })
        {
            yield return new ValidationFailure(nameof(ToUserId), "The identifier of the officer is at most 128 characters long.");
        }

        if (Reason is { Length: > 500 })
        {
            yield return new ValidationFailure(nameof(Reason), "The reason is at most 500 characters long.");
        }

        if (string.IsNullOrWhiteSpace(IdempotencyKey))
        {
            yield return new ValidationFailure(nameof(IdempotencyKey), "A key of idempotency is required.");
        }
        else if (IdempotencyKey.Length > 128)
        {
            yield return new ValidationFailure(
                nameof(IdempotencyKey),
                "A key of idempotency is at most 128 characters long.");
        }
    }
}

/// <summary>The item, as it is after the delegated routing.</summary>
public sealed record TransferOnBehalfResponse(CorrespondenceView Correspondence, TransferView Transfer);

/// <summary>
/// Routes an item of a delegating user, by the delegate who acts in his name.
/// </summary>
public sealed class TransferOnBehalfHandler(
    IDelegationRepository repository,
    ICorrespondenceRepository correspondences,
    ITransferRepository transfers,
    TransferTargetResolver targets,
    IAclEvaluator aclEvaluator,
    IClock clock)
    : IRequestHandler<TransferOnBehalfRequest, TransferOnBehalfResponse>
{
    public async Task<TransferOnBehalfResponse> HandleAsync(
        TransferOnBehalfRequest request,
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
            // The delegated routing belongs to the delegate: a caller who is not the
            // delegate of the delegation routes nothing in anybody's name.
            throw new AuthorizationDeniedException(
                PermissionKey.WorkflowCorrespondenceTransfer.Value,
                "Delegation",
                request.DelegationId.ToString());
        }

        var correspondence = await correspondences.FindAsync(
            request.CorrespondenceId,
            request.TenantId,
            cancellationToken);

        if (correspondence is null)
        {
            throw new ResourceNotFoundException(
                $"The correspondence '{request.CorrespondenceId}' is not there.");
        }

        if (!string.Equals(correspondence.HolderUserId, delegation.DelegatorUserId, StringComparison.Ordinal))
        {
            // The item is not with the delegating user: a delegation never moves an item,
            // and the delegate may not route an item that is in somebody else's hands.
            throw new DelegationRefusedException(
                nameof(request.CorrespondenceId),
                "The item is not with the delegating user, and a delegation never moves an item.");
        }

        await EnsureTheDelegationLendsAsync(request, delegation, cancellationToken);

        var target = await targets.ResolveAsync(
            request.Kind,
            request.ToUserId,
            correspondence,
            request.TenantId,
            cancellationToken);

        var now = clock.UtcNow;

        Transfer transfer;

        try
        {
            transfer = Transfer.Create(
                Guid.NewGuid(),
                request.TenantId,
                request.CorrespondenceId,
                request.Kind,
                delegation.DelegatorUserId,
                target,
                request.Reason,
                now);
        }
        catch (ArgumentException mismatch)
        {
            throw new ValidationException(
            [
                new ValidationFailure(nameof(request.ToUserId), mismatch.Message),
            ]);
        }

        // The item moves first, and the transfer is written with it: the unit of work
        // commits the two together, so an item that is with an officer and a transfer
        // that says nothing are never seen apart.
        correspondence.TransferTo(target, now);

        await correspondences.SaveAsync(correspondence, cancellationToken);

        await transfers.AddAsync(transfer, cancellationToken);

        return new TransferOnBehalfResponse(
            CorrespondenceView.Of(correspondence),
            TransferView.Of(transfer));
    }

    /// <summary>
    /// Evaluates the delegation with deny-overrides.
    /// </summary>
    /// <remarks>
    /// Two decisions are asked for: the one of the delegating user, who may or may not
    /// route his own item, and the one of the delegate, who may or may not route an item
    /// at all. One refusal refuses the routing, and the item never leaves the holder.
    /// </remarks>
    private async Task EnsureTheDelegationLendsAsync(
        TransferOnBehalfRequest request,
        Delegation delegation,
        CancellationToken cancellationToken)
    {
        var delegatorDecision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = delegation.DelegatorUserId,
                TenantId = request.TenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceTransfer,
                Scope = ResourceScope.Tenant,
                ResourceType = "Correspondence",
                ResourceId = request.CorrespondenceId.ToString(),
            },
            cancellationToken);

        var delegateDecision = await aclEvaluator.EvaluateAsync(
            new PermissionRequest
            {
                UserId = request.UserId,
                TenantId = request.TenantId,
                PermissionKey = PermissionKey.WorkflowCorrespondenceTransfer,
                Scope = ResourceScope.Tenant,
                ResourceType = "Correspondence",
                ResourceId = request.CorrespondenceId.ToString(),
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
}
