using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;

namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// The diagnostic side of the platform: structured logs and traces. Audit records are a
/// different thing entirely — they are written to the audit store by the audit writer and
/// are never mixed with these logs.
/// </summary>
public static class ObservabilitySetup
{
    /// <summary>The schema the diagnostic logs live in.</summary>
    public const string LogSchema = "workflow_mgr";

    /// <summary>The table the diagnostic logs live in.</summary>
    public const string LogTable = "logs";

    public static IServiceCollection AddWorkflowManagerObservability(
        this IServiceCollection services,
        string serviceName,
        string? logConnectionString = null,
        ObservabilityOptions? observability = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        ArgumentNullException.ThrowIfNull(services);

        var loggerConfiguration = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Service", serviceName)
            // A password, a token or a connection string never reaches a log: the policy
            // masks the values of the payloads, and the enricher masks the values that are
            // written in a property of the event on their own.
            .Destructure.With(new SensitiveDataRedactionPolicy())
            .Enrich.With(new SensitivePropertyEnricher())
            .WriteTo.Console();

        if (!string.IsNullOrWhiteSpace(logConnectionString))
        {
            loggerConfiguration.WriteTo.PostgreSQL(
                logConnectionString,
                LogTable,
                restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Information,
                schemaName: LogSchema,
                needAutoCreateTable: true);
        }

        Log.Logger = loggerConfiguration.CreateLogger();
        services.AddSerilog();

        var tracing = services.AddOpenTelemetry()
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSource(serviceName));

        var metrics = services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation());

        // The traces and the metrics leave the process only when a collector is named.
        // Without an exporter they are collected and dropped, which is the same as not
        // collecting them at all.
        if (!string.IsNullOrWhiteSpace(observability?.OtlpEndpoint))
        {
            var collector = new Uri(observability.OtlpEndpoint);
            var protocol = observability.OtlpProtocol;

            // The path of the signal is part of the endpoint: an exporter whose endpoint is
            // set by hand does not add it, and an exporter that posts to the root of the
            // collector is heard by nobody.
            var traceEndpoint = protocol == OtlpExportProtocol.HttpProtobuf
                ? new Uri(collector.AbsoluteUri.TrimEnd('/') + "/v1/traces")
                : collector;

            var metricEndpoint = protocol == OtlpExportProtocol.HttpProtobuf
                ? new Uri(collector.AbsoluteUri.TrimEnd('/') + "/v1/metrics")
                : collector;

            tracing.WithTracing(tracing => tracing.AddOtlpExporter(exporter =>
            {
                exporter.Protocol = protocol;
                exporter.Endpoint = traceEndpoint;
            }));

            metrics.WithMetrics(metrics => metrics.AddOtlpExporter(exporter =>
            {
                exporter.Protocol = protocol;
                exporter.Endpoint = metricEndpoint;
            }));
        }

        return services;
    }
}
