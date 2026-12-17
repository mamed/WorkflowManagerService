namespace WorkflowManager.Application.Requests;

/// <summary>
/// The request-scoped actor. One instance per request, populated by the host.
/// </summary>
public sealed class ActorContext : IActorContext
{
    public string? UserId { get; set; }

    public string? TenantId { get; set; }

    public string CorrelationId { get; set; } = string.Empty;
}
