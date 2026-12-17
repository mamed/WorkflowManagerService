using WorkflowManager.Core.Security;

namespace WorkflowManager.Core.Abstractions;

/// <summary>
/// Answers permission questions by loading the applicable access control lists and the
/// subject's memberships, then delegating to the pure evaluation rules.
/// </summary>
public interface IAclEvaluator
{
    Task<PermissionDecision> EvaluateAsync(PermissionRequest request, CancellationToken cancellationToken);
}
