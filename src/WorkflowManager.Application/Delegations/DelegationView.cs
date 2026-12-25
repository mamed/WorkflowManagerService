using WorkflowManager.Core.Delegations;

namespace WorkflowManager.Application.Delegations;

/// <summary>
/// The delegation, as the contract of the CMS carries it.
/// </summary>
/// <remarks>
/// The names of the properties are the ones of the CMS (<c>snake_case</c>), because these
/// are the routes of the CMS and their contract is frozen.
/// <para>
/// The two last properties are **computed at read time**: a delegation is active when its
/// window says so and it is not revoked, and the reason of a refusal is the reason the
/// evaluation gives. They are never stored: a delegation that was read yesterday is not
/// the delegation of today.
/// </para>
/// </remarks>
public sealed record DelegationView(
    Guid Id,
    string DelegatorUserId,
    string DelegateUserId,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset EndsAtUtc,
    bool Active,
    string? RefusalReason)
{
    /// <summary>
    /// The delegation as it is read at a moment.
    /// </summary>
    /// <param name="delegation">The delegation that is read.</param>
    /// <param name="now">The moment of the reading.</param>
    /// <returns>The view, with the state of the delegation computed.</returns>
    public static DelegationView Of(Delegation delegation, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(delegation);

        var state = DelegationEvaluator.EvaluateState(delegation, now);

        return new DelegationView(
            delegation.Id,
            delegation.DelegatorUserId,
            delegation.DelegateUserId,
            delegation.StartsAtUtc,
            delegation.EndsAtUtc,
            state.IsAllowed,
            state.IsAllowed ? null : state.Reason);
    }
}
