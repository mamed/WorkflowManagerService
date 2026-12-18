namespace WorkflowManager.Core.Workflows;

/// <summary>
/// The resource the request names is not there.
/// </summary>
/// <remarks>
/// The platform says so explicitly instead of throwing an
/// <see cref="InvalidOperationException"/>: a request that names a resource that does not
/// exist is answered with a <c>404</c>, and a request that fails for any other reason is
/// answered with a <c>500</c> that says nothing about the internals of the platform.
/// </remarks>
public sealed class ResourceNotFoundException : Exception
{
    public ResourceNotFoundException(string message)
        : base(message)
    {
    }

    public ResourceNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The resource is there, but the state of it forbids what the request asks.
/// </summary>
/// <remarks>
/// The platform says so explicitly: a workflow that has ended cannot be resumed, and a
/// gate that was decided cannot be decided again. Both are conflicts and not failures,
/// and the caller is told which of the two it is.
/// </remarks>
public class DomainConflictException : Exception
{
    public DomainConflictException(string message)
        : base(message)
    {
    }

    public DomainConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
