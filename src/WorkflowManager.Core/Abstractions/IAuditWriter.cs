using WorkflowManager.Core.Auditing;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Appends audit records to the audit store. Implementations must not swallow failures:
/// an audit write that is silently dropped is a lost security record.
/// </summary>
public interface IAuditWriter
{
    Task WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken);
}
