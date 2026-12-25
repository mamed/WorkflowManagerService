using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.ReferenceNumbers;

/// <summary>
/// The reference number cannot be allocated: the placeholder is spent by another
/// correspondence, or the correspondence already carries a reference number.
/// </summary>
/// <remarks>
/// The conflict is a fact about the request and not a failure of the platform, so the
/// caller is told that the number is not there instead of receiving an opaque failure.
/// </remarks>
public sealed class ReferenceNumberConflictException : DomainConflictException
{
    public ReferenceNumberConflictException(string message)
        : base(message)
    {
    }

    public ReferenceNumberConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
