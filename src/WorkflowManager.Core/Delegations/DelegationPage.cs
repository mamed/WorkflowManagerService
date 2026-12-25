namespace WorkflowManager.Core.Delegations;

/// <summary>
/// A page of delegations, and the number of delegations there are.
/// </summary>
/// <param name="Items">The delegations of the page.</param>
/// <param name="Total">How many delegations the whole list holds.</param>
public sealed record DelegationPage(IReadOnlyList<Delegation> Items, int Total);
