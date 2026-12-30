using WorkflowManager.Core.Security;

namespace WorkflowManager.Application.Requests;

/// <summary>
/// Who is making the current request. The API host fills it from the validated token;
/// nothing in the Application layer reads the token itself.
/// </summary>
public interface IActorContext
{
    string? UserId { get; set; }

    string? TenantId { get; set; }

    /// <summary>Groups every record produced by one logical business operation.</summary>
    string CorrelationId { get; set; }
}

/// <summary>
/// A request that produces an audit record.
/// </summary>
public interface IAuditableRequest
{
    string Action { get; }

    string ResourceType { get; }

    string ResourceId { get; }

    /// <summary>
    /// What the request changed, in a form that is safe to keep: a summary of the payload,
    /// not the payload itself.
    /// </summary>
    /// <remarks>
    /// The audit record says who did what and with what. A request that reads something
    /// says nothing; a request that changes something says what it changed. A secret never
    /// belongs in the record, and neither does a payload that is long enough to fill the
    /// table.
    /// </remarks>
    IReadOnlyDictionary<string, string> AuditDetails() =>
        new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>
/// A response that carries records of its own, besides the record of the request.
/// </summary>
/// <remarks>
/// One write can change more than one thing, and the trail of the platform says each of
/// them: the signing and the sending of an item are two records, and so is a change that
/// touches two resources. The records of the response are written **after** the commit
/// of the request, like the record of the request itself — a record that says something
/// that was rolled back is a record that lies.
/// </remarks>
public interface ICarriesAuditRecords
{
    /// <summary>
    /// The records the write wrote besides its own, in the order they happened.
    /// </summary>
    IReadOnlyList<AuditRecord> AdditionalAuditRecords { get; }
}

/// <summary>
/// One record of the trail that a write wrote besides the record of the request.
/// </summary>
/// <param name="Action">The name of the action, as the trail carries it.</param>
/// <param name="Details">What the record says about the change, in a form that is safe to keep.</param>
public sealed record AuditRecord(
    string Action,
    IReadOnlyDictionary<string, string> Details);

/// <summary>
/// A request that requires a permission before it may run.
/// </summary>
public interface IAuthorizableRequest : IAuditableRequest
{
    /// <summary>The tenant the resource belongs to. The actor must be in the same tenant.</summary>
    string TenantId { get; }

    /// <summary>The permission key value that must be granted.</summary>
    string RequiredPermission { get; }

    /// <summary>The scope the permission is evaluated in.</summary>
    ResourceScope Scope { get; }
}

/// <summary>
/// A request that validates its own input.
/// </summary>
public interface IValidatableRequest
{
    IEnumerable<ValidationFailure> Validate();
}

/// <summary>
/// One problem with the request input.
/// </summary>
public sealed record ValidationFailure(string Field, string Message);

public sealed class ValidationException : Exception
{
    public ValidationException(IEnumerable<ValidationFailure> failures)
        : base("The request failed validation.")
    {
        Failures = failures.ToArray();
    }

    public IReadOnlyList<ValidationFailure> Failures { get; }
}

/// <summary>
/// The routing of an item was refused by a rule of the routing.
/// </summary>
/// <remarks>
/// The answer is a <c>422</c> and not the <c>400</c> of a payload that cannot be read:
/// the payload of the request was fine, and it is the state of the item — or the
/// directory, or the table of the transfers — that forbids the routing. The plan of
/// M2-T1 names the <c>422</c> for the send back that has no transfer to send back, and
/// the matrix of the errors allows the code of the validation with that status.
/// </remarks>
public sealed class RoutingRefusedException(string field, string message) : RuleRefusedException(field, message)
{
}

/// <summary>
/// A link between two items was refused by a rule of the links.
/// </summary>
/// <remarks>
/// The answer is a <c>422</c> and not the <c>400</c> of a payload that cannot be read:
/// the payload was fine, and it is the rule of the links of Annex A - the item may not
/// point at itself, and it may not answer itself through a chain of replies - that
/// forbids the link.
/// </remarks>
public sealed class LinkRefusedException(string field, string message) : RuleRefusedException(field, message)
{
}

/// <summary>
/// A recall of an item was refused by a rule of the recall.
/// </summary>
/// <remarks>
/// The answer is a <c>422</c> and not the <c>400</c> of a payload that cannot be read:
/// the payload was fine, and it is the state of the item — it has been read, or it is
/// not active — or the identity of the caller that forbids the recall.
/// </remarks>
public sealed class RecallRefusedException(string field, string message) : RuleRefusedException(field, message)
{
}

/// <summary>
/// A membership of a caller in a box of his own was refused by a rule of the domain.
/// </summary>
/// <remarks>
/// The refusal names the field of the request that the rule names: the caller was never
/// copied on the item, or he is not the holder of it.
/// </remarks>
public sealed class MembershipRefusedException(string field, string message) : RuleRefusedException(field, message)
{
}

/// <summary>
/// The hidden box was refused by a rule of the domain.
/// </summary>
/// <remarks>
/// The answer is a <c>422</c> and not the <c>400</c> of a payload that cannot be read:
/// the payload of the request was fine, and it is the moment of the return of the item —
/// which has passed — that forbids it.
/// </remarks>
public sealed class HiddenRefusedException(string field, string message) : RuleRefusedException(field, message)
{
}

/// <summary>
/// A request was refused by a rule of the domain and not by a payload that cannot be read.
/// </summary>
/// <remarks>
/// The field of the request is named by the refusal, so the caller learns what to change
/// and nothing about the internals of the platform.
/// </remarks>
public abstract class RuleRefusedException(string field, string message) : Exception(message)
{
    /// <summary>The field of the request that the refusal names.</summary>
    public string Field { get; } = field;
}

public sealed class AuthorizationDeniedException : Exception
{
    public AuthorizationDeniedException(string permission, string resourceType, string resourceId)
        : base($"Permission '{permission}' was denied on {resourceType} '{resourceId}'.")
    {
        Permission = permission;
        ResourceType = resourceType;
        ResourceId = resourceId;
    }

    public string Permission { get; }

    public string ResourceType { get; }

    public string ResourceId { get; }
}
