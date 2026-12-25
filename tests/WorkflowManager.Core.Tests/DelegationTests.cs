using WorkflowManager.Core.Delegations;
using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Tests;

/// <summary>
/// The delegation: a capability and not an ownership, a window that says when it is
/// evaluated, and an evaluation that is deny-overrides.
/// </summary>
public class DelegationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_user_may_not_delegate_to_himself()
    {
        // A user who delegates to himself delegates to nobody.
        Assert.Throws<ArgumentException>(() => Delegation.Create(
            Guid.NewGuid(),
            "tenant-1",
            "user-1",
            "user-1",
            Now,
            Now.AddHours(1),
            Now));
    }

    [Fact]
    public void The_window_of_a_delegation_ends_after_it_starts()
    {
        Assert.Throws<ArgumentException>(() => Delegation.Create(
            Guid.NewGuid(),
            "tenant-1",
            "user-1",
            "user-2",
            Now.AddHours(1),
            Now,
            Now));
    }

    [Fact]
    public void The_delegation_is_evaluated_inside_its_window_and_outside_of_it()
    {
        var delegation = Given();

        Assert.True(delegation.IsActiveAt(Now.AddMinutes(1)));
        Assert.False(delegation.IsActiveAt(Now.AddMinutes(-1)));
        Assert.False(delegation.IsActiveAt(Now.AddHours(2)));
    }

    [Fact]
    public void The_revocation_stops_the_delegation_at_once()
    {
        var delegation = Given();

        delegation.Revoke(Now);

        // The revocation is immediate: the delegation is not evaluated any more.
        Assert.True(delegation.IsRevoked);
        Assert.False(delegation.IsActiveAt(Now.AddMinutes(1)));
    }

    [Fact]
    public void A_delegation_that_is_revoked_already_cannot_be_revoked_again()
    {
        var delegation = Given();

        delegation.Revoke(Now);

        Assert.Throws<InvalidOperationException>(() => delegation.Revoke(Now.AddMinutes(1)));
    }

    [Fact]
    public void The_evaluation_is_deny_overrides()
    {
        var delegation = Given();

        // Neither of the two refuses: the delegation lends its capability.
        var allowed = DelegationEvaluator.Evaluate(
            delegation,
            Now.AddMinutes(1),
            PermissionDecision.Allow("the delegating user may"),
            PermissionDecision.Allow("the delegate may"));

        Assert.True(allowed.IsAllowed);

        // One refusal of the delegating user refuses the delegation.
        var refused = DelegationEvaluator.Evaluate(
            delegation,
            Now.AddMinutes(1),
            PermissionDecision.Deny("the delegating user may not"),
            PermissionDecision.Allow("the delegate may"));

        Assert.False(refused.IsAllowed);
        Assert.Contains("refuses", refused.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_refusal_of_the_delegate_refuses_the_delegation_too()
    {
        var delegation = Given();

        // A delegation lends, it does not grant: the delegate may not do it himself.
        var refused = DelegationEvaluator.Evaluate(
            delegation,
            Now.AddMinutes(1),
            PermissionDecision.Allow("the delegating user may"),
            PermissionDecision.Deny("the delegate may not"));

        Assert.False(refused.IsAllowed);
    }

    [Fact]
    public void A_delegation_outside_of_its_window_refuses_everything()
    {
        var delegation = Given();

        var refused = DelegationEvaluator.Evaluate(
            delegation,
            Now.AddHours(2),
            PermissionDecision.Allow("the delegating user may"),
            PermissionDecision.Allow("the delegate may"));

        Assert.False(refused.IsAllowed);
    }

    [Fact]
    public void The_state_of_a_delegation_is_read_without_asking_anybody()
    {
        var delegation = Given();

        var active = DelegationEvaluator.EvaluateState(delegation, Now.AddMinutes(1));

        Assert.True(active.IsAllowed);

        var revoked = DelegationEvaluator.EvaluateState(delegation, Now.AddMinutes(-1));

        Assert.False(revoked.IsAllowed);
    }

    [Fact]
    public void A_delegate_may_not_delegate_again()
    {
        // The delegation is not transitive: a chain of delegates would be a chain nobody
        // gave.
        Assert.True(DelegationEvaluator.MayDelegateAgain(isAlreadyADelegate: false));
        Assert.False(DelegationEvaluator.MayDelegateAgain(isAlreadyADelegate: true));
    }

    /// <summary>A delegation of the caller to another officer, over a window of an hour.</summary>
    private static Delegation Given() =>
        Delegation.Create(
            Guid.NewGuid(),
            "tenant-1",
            "user-1",
            "user-2",
            Now,
            Now.AddHours(1),
            Now);
}
