using WorkflowManager.Core.Workflows;

namespace WorkflowManager.Core.Exports;

/// <summary>
/// The export job cannot be moved: it is not in the state the operation needs, or a write
/// arrived under a fencing token the fence has moved past.
/// </summary>
/// <remarks>
/// The conflict is a fact about the request and not a failure of the platform, so the
/// caller is told that the job is not where it expected it to be instead of receiving an
/// opaque failure. A report under a stale fencing token is a conflict: a newer lease was
/// taken, and the worker that reports is stale.
/// </remarks>
public sealed class ExportJobConflictException : DomainConflictException
{
    public ExportJobConflictException(string message)
        : base(message)
    {
    }

    public ExportJobConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
