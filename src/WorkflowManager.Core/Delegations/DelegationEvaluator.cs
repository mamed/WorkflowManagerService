using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Delegations;

/// <summary>
/// The outcome of the evaluation of a delegation, and the reason of it.
/// </summary>
/// <remarks>
/// The reason is what the caller is told: a refusal says why the delegation refuses and
/// not what the delegating user may not do — a refusal of a delegation never leaks the
/// rights of another officer.
/// </remarks>
/// <param name="IsAllowed">Whether the delegation lends the capability.</param>
/// <param name="Reason">Why the delegation lends the capability, or why it refuses.</param>
public sealed record DelegationDecision(bool IsAllowed, string Reason)
{
    /// <summary>The delegation lends the capability.</summary>
    public static DelegationDecision Allow(string reason) => new(true, reason);

    /// <summary>The delegation refuses.</summary>
    public static DelegationDecision Deny(string reason) => new(false, reason);
}

/// <summary>
/// The evaluation of a delegation.
/// </summary>
/// <remarks>
/// The evaluation is <strong>deny-overrides</strong>: a single refusal of the delegating
/// user refuses the transfer, and the item never leaves the holder. Two refusals refuse
/// as well — the refusal of the delegate himself and the refusal of the delegating user
/// — and a delegation that is not evaluated (revoked, or outside of its window) refuses
/// everything it could have lent.
/// </remarks>
public static class DelegationEvaluator
{
    /// <summary>
    /// Decides whether a delegation is evaluated at a moment, whatever the action is.
    /// </summary>
    /// <remarks>
    /// The state of a delegation is read without asking anybody: a delegation that is
    /// revoked, or that is outside of its window, is not evaluated any more. The reason
    /// of the refusal is the one the caller is told, and it says nothing about the rights
    /// of the delegating user.
    /// </remarks>
    /// <param name="delegation">The delegation that is evaluated.</param>
    /// <param name="now">The moment of the evaluation.</param>
    /// <returns>The decision, and the reason of it.</returns>
    public static DelegationDecision EvaluateState(Delegation delegation, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(delegation);

        if (delegation.IsRevoked)
        {
            return DelegationDecision.Deny("The delegation is revoked.");
        }

        if (now < delegation.StartsAtUtc)
        {
            return DelegationDecision.Deny("The delegation has not started yet.");
        }

        if (now >= delegation.EndsAtUtc)
        {
            return DelegationDecision.Deny("The window of the delegation is over.");
        }

        return DelegationDecision.Allow("The delegation is active.");
    }

    /// <summary>
    /// Decides whether a delegation lends its capability at a moment.
    /// </summary>
    /// <param name="delegation">The delegation that is evaluated.</param>
    /// <param name="now">The moment of the evaluation.</param>
    /// <param name="delegatorDecision">
    /// The decision of the delegating user on what the delegate wants to do.
    /// </param>
    /// <param name="delegateDecision">
    /// The decision of the delegate on what he wants to do.
    /// </param>
    /// <returns>The decision, and the reason of it.</returns>
    public static DelegationDecision Evaluate(
        Delegation delegation,
        DateTimeOffset now,
        PermissionDecision delegatorDecision,
        PermissionDecision delegateDecision)
    {
        ArgumentNullException.ThrowIfNull(delegation);
        ArgumentNullException.ThrowIfNull(delegatorDecision);
        ArgumentNullException.ThrowIfNull(delegateDecision);

        var state = EvaluateState(delegation, now);

        if (!state.IsAllowed)
        {
            return state;
        }

        if (!delegateDecision.IsAllowed)
        {
            // The delegate may not do it himself, and a delegation does not widen what he
            // may do: it lends, it does not grant.
            return DelegationDecision.Deny(
                "The delegate may not do this himself, and the delegation does not widen it.");
        }

        if (!delegatorDecision.IsAllowed)
        {
            // Deny-overrides: one refusal of the delegating user refuses the transfer.
            return DelegationDecision.Deny(
                "The delegating user refuses, and one refusal refuses the delegation.");
        }

        return DelegationDecision.Allow(
            "The delegation is active, and neither of the two refuses.");
    }

    /// <summary>
    /// Whether a caller who acts as a delegate may give a delegation of his own.
    /// </summary>
    /// <remarks>
    /// The delegation is not transitive: a delegate who delegates again would lend rights
    /// he was lent, and the chain of delegates would be a chain nobody gave.
    /// </remarks>
    /// <param name="isAlreadyADelegate">Whether the caller acts as a delegate at the moment.</param>
    /// <returns>Whether the caller may give a delegation.</returns>
    public static bool MayDelegateAgain(bool isAlreadyADelegate) => !isAlreadyADelegate;

    /// <summary>
    /// Why a caller who acts as a delegate may not give a delegation of his own.
    /// </summary>
    public const string ReDelegationRefusal =
        "The caller acts as a delegate, and a delegation is not transitive.";
}
