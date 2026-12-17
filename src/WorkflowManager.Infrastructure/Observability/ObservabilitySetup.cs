using Microsoft.Extensions.DependencyInjection;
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
        string? logConnectionString = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        ArgumentNullException.ThrowIfNull(services);

        var loggerConfiguration = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Service", serviceName)
            // A password, a token or a connection string never reaches a log.
            .Destructure.ByTransforming<object>(LogRedaction.Transform)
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

        services.AddOpenTelemetry()
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSource(serviceName))
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation());

        return services;
    }
}
