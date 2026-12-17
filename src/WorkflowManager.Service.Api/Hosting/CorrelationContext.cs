namespace WorkflowManager.Service.Api.Hosting;

/// <summary>
/// The correlation id of the current request. It travels in a header, so a client can set
/// it and the whole chain — logs, audit records, domain events — follows it.
/// </summary>
public sealed class CorrelationContext
{
    public const string HeaderName = "X-Correlation-Id";

    public string CorrelationId { get; set; } = string.Empty;
}
