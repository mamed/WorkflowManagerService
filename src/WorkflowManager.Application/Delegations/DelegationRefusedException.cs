using WorkflowManager.Application.Requests;

namespace WorkflowManager.Application.Delegations;

/// <summary>
/// The refusal of a rule of the delegation: a delegation to oneself, a delegation given
/// again by a delegate, a delegation that is revoked twice.
/// </summary>
/// <remarks>
/// The refusal is a rule of the domain and not a payload that cannot be read, so the
/// answer is a <c>422</c>.
/// </remarks>
/// <param name="field">The field of the request that the refusal names.</param>
/// <param name="message">Why the request was refused.</param>
public sealed class DelegationRefusedException(string field, string message)
    : RuleRefusedException(field, message);
