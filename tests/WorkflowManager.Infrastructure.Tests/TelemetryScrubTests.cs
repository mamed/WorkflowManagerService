using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;
using WorkflowManager.Infrastructure.Observability;

namespace WorkflowManager.Infrastructure.Tests;

/// <summary>
/// The scrub of the telemetry of the platform (§5 of the specification of the CMS): the
/// collector of a deployment exports only the eleven allow-listed fields, and every other
/// attribute is dropped before the export.
/// </summary>
/// <remarks>
/// The platform drops the attributes that are not on the allow-list before they leave the
/// process: the scrub processor runs on the end of every span, before the exporter reads
/// it. A payload — a prompt, a body, a subject, a recipient, an email, a file name, the
/// text of an OCR, a PIN — is never on the allow-list, so it never reaches the collector.
/// </remarks>
public class TelemetryScrubTests
{
    [Fact]
    public void The_allow_list_holds_the_eleven_fields_of_the_specification()
    {
        // The list is the single source of truth of the rule, and it is pinned to the
        // specification: the eleven fields, in the order the specification names them.
        Assert.Equal(
            new[]
            {
                "correlation_id",
                "trace_id",
                "span_id",
                "http.method",
                "http.route",
                "http.status_code",
                "service.name",
                "tenant_id",
                "reservation_id",
                "error.code",
                "duration_ms",
            },
            TelemetryFieldAllowList.Fields);

        foreach (var field in TelemetryFieldAllowList.Fields)
        {
            Assert.True(TelemetryFieldAllowList.IsAllowed(field), $"{field} is not on the allow-list.");
        }
    }

    [Fact]
    public void A_field_that_is_not_on_the_allow_list_is_not_allowed()
    {
        Assert.False(TelemetryFieldAllowList.IsAllowed("forbidden_field"));
        Assert.False(TelemetryFieldAllowList.IsAllowed("url.path"));
        Assert.False(TelemetryFieldAllowList.IsAllowed("prompt"));
        Assert.False(TelemetryFieldAllowList.IsAllowed("body"));
        Assert.False(TelemetryFieldAllowList.IsAllowed("subject"));
    }

    [Fact]
    public async Task The_scrub_drops_the_attributes_that_are_not_on_the_allow_list()
    {
        using var collector = new ObservabilityTests.Collector();

        var services = new ServiceCollection();
        services.AddLogging();

        services.AddWorkflowManagerObservability(
            "WorkflowManager",
            logConnectionString: null,
            observability: new ObservabilityOptions
            {
                OtlpEndpoint = collector.Endpoint,
                OtlpProtocol = OtlpExportProtocol.HttpProtobuf,
            });

        await using var provider = services.BuildServiceProvider();

        // The provider has to be resolved, or the pipeline is never built.
        var tracerProvider = provider.GetRequiredService<TracerProvider>();

        using var source = new ActivitySource("WorkflowManager");

        using (var activity = source.StartActivity("the.platform.worked"))
        {
            // The fields that are on the allow-list.
            activity?.SetTag("correlation_id", "corr-1");
            activity?.SetTag("tenant_id", "tenant-1");

            // The fields that are not: a payload and the shape of a request that the
            // allow-list does not name. A number is among them: the instrumentation of the
            // platform sets its attributes as numbers, and the scrub has to drop them too.
            activity?.SetTag("forbidden_field", "secret-value");
            activity?.SetTag("url.path", "/api/v1/secrets");
            activity?.SetTag("prompt", "the prompt of the caller");
            activity?.SetTag("forbidden_count", 99L);
        }

        // The exporter batches: the traces leave the process a moment later.
        await collector.WaitForAsync(path => path.Contains("traces", StringComparison.Ordinal));

        var traces = collector.BodyOf(path => path.Contains("traces", StringComparison.Ordinal));

        // The fields that are on the allow-list reach the collector.
        Assert.Contains("correlation_id", traces, StringComparison.Ordinal);
        Assert.Contains("tenant_id", traces, StringComparison.Ordinal);

        // The fields that are not on the allow-list are dropped before the export: neither
        // their name nor their value reaches the collector.
        Assert.DoesNotContain("forbidden_field", traces, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-value", traces, StringComparison.Ordinal);
        Assert.DoesNotContain("url.path", traces, StringComparison.Ordinal);
        Assert.DoesNotContain("prompt", traces, StringComparison.Ordinal);
        Assert.DoesNotContain("the prompt of the caller", traces, StringComparison.Ordinal);

        tracerProvider.Dispose();
    }

    [Fact]
    public async Task A_span_that_carries_only_allowed_fields_is_left_alone()
    {
        using var collector = new ObservabilityTests.Collector();

        var services = new ServiceCollection();
        services.AddLogging();

        services.AddWorkflowManagerObservability(
            "WorkflowManager",
            logConnectionString: null,
            observability: new ObservabilityOptions
            {
                OtlpEndpoint = collector.Endpoint,
                OtlpProtocol = OtlpExportProtocol.HttpProtobuf,
            });

        await using var provider = services.BuildServiceProvider();
        var tracerProvider = provider.GetRequiredService<TracerProvider>();

        using var source = new ActivitySource("WorkflowManager");

        using (var activity = source.StartActivity("the.platform.worked"))
        {
            activity?.SetTag("correlation_id", "corr-2");
            activity?.SetTag("error.code", "E-1");
            activity?.SetTag("duration_ms", 42L);
        }

        await collector.WaitForAsync(path => path.Contains("traces", StringComparison.Ordinal));

        var traces = collector.BodyOf(path => path.Contains("traces", StringComparison.Ordinal));

        // Every field of the span is on the allow-list, so the span is exported as it is.
        Assert.Contains("correlation_id", traces, StringComparison.Ordinal);
        Assert.Contains("error.code", traces, StringComparison.Ordinal);
        Assert.Contains("duration_ms", traces, StringComparison.Ordinal);

        tracerProvider.Dispose();
    }
}
