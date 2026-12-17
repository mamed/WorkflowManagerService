using OpenTelemetry.Exporter;

namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// Where the traces and the metrics of the platform go.
/// </summary>
/// <remarks>
/// Without a collector the traces and the metrics are collected and dropped, which is the
/// same as not collecting them at all. A deployment that watches the platform names the
/// collector it has.
/// </remarks>
public sealed record ObservabilityOptions
{
    /// <summary>The collector the traces and the metrics are sent to.</summary>
    public string? OtlpEndpoint { get; init; }

    /// <summary>The protocol the collector speaks.</summary>
    public OtlpExportProtocol OtlpProtocol { get; init; } = OtlpExportProtocol.Grpc;
}
