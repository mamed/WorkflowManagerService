using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Debugging;

namespace WorkflowManager.Infrastructure.Observability;

/// <summary>
/// The diagnostic side of the platform: structured logs and traces. Audit records are a
/// different thing entirely — they are written to the audit store by the audit writer and
/// are never mixed with these logs.
/// </summary>
public static class ObservabilitySetup
{
    /// <summary>The schema the diagnostic logs live in.</summary>
    public const string LogSchema = DiagnosticLogTable.Schema;

    /// <summary>The table the diagnostic logs live in.</summary>
    public const string LogTable = DiagnosticLogTable.Name;

    /// <summary>The path the traces of the OTLP protocol are posted to.</summary>
    public const string TracesPath = "/v1/traces";

    /// <summary>The path the metrics of the OTLP protocol are posted to.</summary>
    public const string MetricsPath = "/v1/metrics";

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
            // The sink reports its own failures through Serilog's own channel, and nobody
            // was listening: a log role that may not write to the table lost every log
            // without a word, and the platform looked healthy while it had no trail at
            // all. The channel is opened on the error stream of the process, so a failure
            // of the sink is a line in the log of the container.
            SelfLog.Enable(message => Console.Error.WriteLine(message));

            loggerConfiguration.WriteTo.PostgreSQL(
                logConnectionString,
                LogTable,
                restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Information,
                schemaName: LogSchema,
                // The table belongs to the platform: the sink does not create it, so a role
                // that may only write to the table can write to it.
                needAutoCreateTable: false);
        }

        Log.Logger = loggerConfiguration.CreateLogger();
        services.AddSerilog();

        // The name of the service is a resource attribute of every trace and every
        // metric: a collector that watches several services tells them apart by it.
        //
        // The scrub processor is registered before the exporter of the traces, so it runs
        // first: the attributes of a span that are not on the allow-list of the telemetry
        // are dropped before the exporter reads them (§5 of the specification of the CMS).
        var tracing = services.AddOpenTelemetry()
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSource(serviceName)
                .AddProcessor(new TelemetryScrubProcessor())
                .ConfigureResource(resource => resource.AddService(serviceName)));

        var metrics = services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .ConfigureResource(resource => resource.AddService(serviceName)));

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
                ? WithSignalPath(collector, TracesPath)
                : collector;

            var metricEndpoint = protocol == OtlpExportProtocol.HttpProtobuf
                ? WithSignalPath(collector, MetricsPath)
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

    /// <summary>
    /// The endpoint of a signal: the path of the signal is part of the endpoint.
    /// </summary>
    /// <remarks>
    /// An endpoint that already carries the path is left alone: a collector that is named
    /// with the path of the signal is a collector that is named with the path of the
    /// signal, and it must not receive it twice.
    /// </remarks>
    public static Uri WithSignalPath(Uri collector, string path)
    {
        ArgumentNullException.ThrowIfNull(collector);

        if (collector.AbsolutePath.TrimEnd('/').EndsWith(path, StringComparison.OrdinalIgnoreCase))
        {
            return collector;
        }

        var builder = new UriBuilder(collector)
        {
            Path = collector.AbsolutePath.TrimEnd('/') + path,
        };

        return builder.Uri;
    }
}
