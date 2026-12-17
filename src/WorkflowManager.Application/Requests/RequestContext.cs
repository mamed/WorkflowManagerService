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
