namespace WorkflowManager.Core.Auditing;

/// <summary>
/// The result of the operation an audit record describes.
/// </summary>
public enum AuditOutcome
{
    Succeeded = 0,
    Denied = 1,
    Failed = 2,
}
